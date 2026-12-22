using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;

namespace Sws2Cs2Menus.Services;

/// <summary>One cache for the visible map rows of every menu, including admin, reservations and votes.</summary>
internal sealed class WorkshopPreviewCache : IDisposable
{
    private const string Endpoint = "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";
    private const int Capacity = 256;
    private const int QueueLimit = 24;
    private readonly HttpClient _client;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _slots = new(2);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<string, Entry> _cache = [];
    private readonly TimeProvider _time;
    private DateTimeOffset _retrySteam;
    private bool _disposed;
    private sealed class Entry
    {
        public DateTimeOffset Expires = DateTimeOffset.MaxValue;
        public Task<WorkshopThumbnail?> Work = null!;
    }

    public WorkshopPreviewCache(ILogger logger, HttpMessageHandler? handler = null, TimeProvider? time = null)
    {
        _logger = logger;
        _time = time ?? TimeProvider.System;
        _client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("sws2-cs2menus/1.0");
    }

    public static bool HasPreviewLayout(Func<string, bool> exists)
    {
        const string style = "panorama/styles/custom_game/sws2cs2menus/workshop_previews_v3";
        return exists(style + ".vcss_c") || exists(style + ".css");
    }

    public Task<WorkshopThumbnail?> GetMissingAsync(string id, string thumbnailClass, string? imageUrl, Func<string, bool> exists)
    {
        // Run both VPK checks on the server thread before even considering the network cache.
        if (!HasPreviewLayout(exists) || IsPackaged(thumbnailClass, exists)) return Task.FromResult<WorkshopThumbnail?>(null);
        return GetAsync(id, imageUrl);
    }

    public static bool IsPackaged(string thumbnailClass, Func<string, bool> exists)
    {
        var stem = "panorama/images/custom_game/sws2cs2menus/maps/" + thumbnailClass;
        return exists(stem + "_jpg.vtex_c") || exists(stem + "_png.vtex_c")
            || exists(stem + ".vtex_c") || exists(stem + ".jpg") || exists(stem + ".png");
    }

    public static string? WorkshopId(string? key)
    {
        const string prefix = "workshop:";
        return key is not null && key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && ulong.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id != 0
            ? id.ToString(CultureInfo.InvariantCulture) : null;
    }

    // .Image(url) may come from another plugin. Only request genuine Steam preview hosts.
    private static Uri? SteamImage(string? url)
    {
        if (url is null || url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;
        return uri.IdnHost is "images.steamusercontent.com" or "steamuserimages-a.akamaihd.net"
            ? uri : null;
    }

    public Task<WorkshopThumbnail?> GetAsync(string id, string? imageUrl)
    {
        lock (_cache)
        {
            if (_disposed) return Task.FromResult<WorkshopThumbnail?>(null);
            var now = _time.GetUtcNow();
            if (_cache.TryGetValue(id, out var hit) && now < hit.Expires) return hit.Work;
            if (_cache.Values.Count(e => !e.Work.IsCompleted) >= QueueLimit) return Task.FromResult<WorkshopThumbnail?>(null);
            if (_cache.Count >= Capacity) _cache.Remove(_cache.MinBy(pair => pair.Value.Expires).Key);
            var entry = new Entry();
            var token = _shutdown.Token;
            entry.Work = Task.Run(() => FetchAsync(id, imageUrl, entry, token));
            _cache[id] = entry;
            return entry.Work;
        }
    }

    private async Task<WorkshopThumbnail?> FetchAsync(string id, string? imageUrl, Entry entry, CancellationToken stop)
    {
        WorkshopThumbnail? thumbnail = null;
        try
        {
            await _slots.WaitAsync(stop);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                var token = timeout.Token;
                lock (_cache) if (_time.GetUtcNow() < _retrySteam) return null;
                var supplied = SteamImage(imageUrl);
                if (supplied is not null)
                {
                    try
                    {
                        return thumbnail = await DownloadAsync(supplied, token);
                    }
                    catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Gone)
                    {
                        // The author may have replaced the preview since the menu was built.
                    }
                }
                var uri = await LookupAsync(id, token);
                if (uri is null || uri == supplied) return null;
                return thumbnail = await DownloadAsync(uri, token);
            }
            finally { _slots.Release(); }
        }
        catch (Exception ex)
        {
            if (stop.IsCancellationRequested) return null;
            if (ex is OperationCanceledException or HttpRequestException { StatusCode: null or HttpStatusCode.TooManyRequests })
            {
                lock (_cache) _retrySteam = _time.GetUtcNow().AddMinutes(1);
            }
            _logger.LogWarning("[sws2-cs2menus] Workshop preview {Id} unavailable ({Reason})", id, ex.GetType().Name);
            return null;
        }
        finally
        {
            lock (_cache)
            {
                entry.Expires = _time.GetUtcNow() + (thumbnail is null ? TimeSpan.FromMinutes(2) : TimeSpan.FromHours(6));
            }
        }
    }

    private async Task<WorkshopThumbnail> DownloadAsync(Uri uri, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        var bytes = await ReadAsync(request, 6 * 1024 * 1024, token);
        token.ThrowIfCancellationRequested();
        return WorkshopThumbnail.Decode(bytes);
    }

    private async Task<Uri?> LookupAsync(string id, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["itemcount"] = "1", ["publishedfileids[0]"] = id })
        };
        using var doc = JsonDocument.Parse(await ReadAsync(request, 512 * 1024, token));
        var details = doc.RootElement.GetProperty("response").GetProperty("publishedfiledetails");
        foreach (var item in details.EnumerateArray())
        {
            if (item.GetProperty("publishedfileid").ToString() == id && item.GetProperty("result").GetInt32() == 1
                && item.TryGetProperty("preview_url", out var url)) return SteamImage(url.GetString());
        }
        return null;
    }

    private async Task<byte[]> ReadAsync(HttpRequestMessage request, int limit, CancellationToken token)
    {
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(limit, token);
        return await response.Content.ReadAsByteArrayAsync(token);
    }

    private readonly Dictionary<ulong, (DateTimeOffset Until, Task<string?> Work)> _authors = [];
    private readonly SemaphoreSlim _authorSlots = new(3);

    public Task<string?> AuthorAsync(ulong id)
    {
        lock (_cache)
        {
            if (_disposed || id == 0) return Task.FromResult<string?>(null);
            var now = _time.GetUtcNow();
            if (_authors.TryGetValue(id, out var entry) && entry.Until > now) return entry.Work;
            if (_authors.Values.Count(a => !a.Work.IsCompleted) >= QueueLimit) return Task.FromResult<string?>(null);
            if (_authors.Count >= Capacity) _authors.Remove(_authors.MinBy(a => a.Value.Until).Key);
            var token = _shutdown.Token;
            var task = Task.Run(() => FetchAuthorAsync(id, token));
            _authors[id] = (now.AddHours(6), task);
            return task;
        }
    }

    private async Task<string?> FetchAuthorAsync(ulong id, CancellationToken stop)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            await _authorSlots.WaitAsync(timeout.Token);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"https://steamcommunity.com/profiles/{id}/?xml=1");
                using var stream = new MemoryStream(await ReadAsync(request, 512 * 1024, timeout.Token));
                var name = XDocument.Load(stream).Root?.Element("steamID")?.Value;
                if (!string.IsNullOrWhiteSpace(name))
                    return new string(name.Where(c => !char.IsControl(c) && c is not '<' and not '>').Take(48).ToArray());
            }
            finally { _authorSlots.Release(); }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Steam author {Id} unavailable", id);
        }
        lock (_cache)
        {
            if (_authors.TryGetValue(id, out var entry)) _authors[id] = (_time.GetUtcNow().AddMinutes(2), entry.Work);
        }
        return null;
    }

    public void Dispose()
    {
        lock (_cache)
        {
            if (_disposed) return;
            _disposed = true;
            _cache.Clear();
            _authors.Clear();
        }
        _shutdown.Cancel();
        _client.Dispose();
        _shutdown.Dispose();
    }
}
