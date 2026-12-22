using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Sws2Cs2Menus.Services;

var logger = NullLogger.Instance;
if (args is ["--steam", var mapId, var output])
{
    using var live = new WorkshopPreviewCache(logger);
    var id = WorkshopPreviewCache.WorkshopId($"workshop:{mapId}") ?? throw new ArgumentException("Expected Workshop ID");
    var result = await live.GetAsync(id, null) ?? throw new InvalidOperationException("Steam preview unavailable");
    File.WriteAllText(output, JsonSerializer.Serialize(result));
    Console.WriteLine($"Decoded live Workshop item {id} into {result.Rows.Length} HUD layers.");
    return;
}

var count = 0;
void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
    count++;
    Console.WriteLine("PASS " + message);
}

const string image = "https://images.steamusercontent.com/ugc/123/456/";
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../workshop/panorama"));
var layout = XDocument.Load(Path.Combine(root, "layout/custom_game/sws2cs2menus/menu.xml"));
var css = File.ReadAllText(Path.Combine(root, "styles/custom_game/sws2cs2menus/workshop_previews_v3.css"));
var ids = layout.Descendants().Attributes("id").Select(x => x.Value).ToArray();
Check(ids.Length < 1024 && ids.Distinct().Count() == ids.Length, "Unique HUD panel ids within budget");
Check(layout.Descendants("include").Any(e => e.Attribute("src")!.Value.EndsWith("workshop_previews_v3.css")), "CSS included");
for (var slot = 0; slot < 5; slot++)
{
    var prefix = $"sw_item{slot}";
    Check(ids.Contains(prefix + "_source"), $"Search source badge in slot {slot}");
    var row = layout.Descendants().Single(e => e.Attribute("id")?.Value == prefix + "_thumbnail");
    Check(row.Elements().Attributes("id").Select(a => a.Value).SequenceEqual(
        new[] { prefix + "_no_image", prefix + "_preview", prefix + "_artwork" }), $"Packaged image takes visual priority in slot {slot}");
    var layers = row.Descendants("Panel").Where(p => p.Attribute("class")?.Value.StartsWith("sw-mask") == true).ToArray();
    Check(layers.Length == WorkshopThumbnail.Layers && layers.Select((e, i) =>
        e.Attribute("id")?.Value == $"{prefix}_p{i}" && e.Elements("Label").Count() == WorkshopThumbnail.RowsPerBand
        && e.Attribute("class")?.Value == new[] { "sw-mask", "sw-mask", "sw-mask sw-half", "sw-mask sw-third" }[i % 4]
        && e.Elements("Label").Select((label, y) => label.Attribute("text")?.Value == $"{{s:{prefix}_p{i}_{y}}}").All(v => v))
        .All(v => v), "Layer bindings match encoder");
}

foreach (var suffix in new[] { "_jpg.vtex_c", "_png.vtex_c", ".vtex_c", ".jpg", ".png" })
    Check(WorkshopPreviewCache.IsPackaged("map-thumb-test", path => path == $"panorama/images/custom_game/sws2cs2menus/maps/map-thumb-test{suffix}"),
        "Mounted artwork " + suffix);
Check(!WorkshopPreviewCache.IsPackaged("map-thumb-test", _ => false), "Missing artwork");
Check(WorkshopPreviewCache.WorkshopId("workshop:00123") == "123" && WorkshopPreviewCache.WorkshopId("map:de_dust2") == null
    && WorkshopPreviewCache.WorkshopId("workshop:0") == null && WorkshopPreviewCache.WorkshopId("workshop:a") == null, "Only numeric Workshop map IDs");

Check(css.Contains(".sw-half { opacity: 0.5; }") && css.Contains(".sw-third { opacity: 0.333333; }"), "HUD blend weights match encoder");
using var pixels = new Image<Rgb24>(128, 72);
var random = new Random(54);
for (var y = 0; y < pixels.Height; y++)
    for (var x = 0; x < pixels.Width; x++)
    {
        var key = x < 32 ? (((x / 2) >> (y % 2 * 2 + x % 2)) & 1) : random.Next(3);
        pixels[x, y] = new Rgb24((byte)(key == 0 ? 255 : 0), (byte)(key == 1 ? 255 : 0), (byte)(key == 2 ? 255 : 0));
    }
using var png = new MemoryStream();
pixels.SaveAsPng(png);
var bytes = png.ToArray();
var handler = new FakeSteam(bytes);
var time = new Clock();
using var cache = new WorkshopPreviewCache(logger, handler, time);
bool NewLayout(string path) => path.EndsWith("/workshop_previews_v3.vcss_c");
bool Packaged(string path) => NewLayout(path) || path.EndsWith("/map-thumb-test_jpg.vtex_c");
Check(await cache.GetMissingAsync("123", "map-thumb-test", image, _ => false) is null && handler.Urls.Count == 0,
    "Old HUD skips all preview requests");
Check(await cache.GetMissingAsync("123", "map-thumb-test", image, path => path.EndsWith("/workshop_previews.vcss_c")) is null
    && handler.Urls.Count == 0, "Never send quadrant rows to the earlier 32x18 HUD");
Check(await cache.GetMissingAsync("123", "map-thumb-test", image, path => path.EndsWith("/workshop_previews_v2.vcss_c")) is null
    && handler.Urls.Count == 0, "Never send 128x72 rows to an 80x44 HUD");
Check(await cache.GetMissingAsync("123", "map-thumb-test", image, Packaged) is null && handler.Urls.Count == 0,
    "Mounted picture prevents network requests even with a supplied URL");
var batch = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => cache.GetMissingAsync("123", "map-thumb-test", null, NewLayout)));
var picture = batch[0] ?? throw new Exception("Missing PNG result");
Check(handler.Urls.Count == 2 && batch.All(p => ReferenceEquals(p, picture)), "One request pair shared by ten players");
Check(await cache.GetMissingAsync("123", "map-thumb-test", image, Packaged) is null, "Mounted picture wins over cached preview");
Check(picture.Colors.All(color => css.Contains("." + color + " Label")), "Generated palette contains encoder colors");
Check(picture.Backgrounds.All(color => css.Contains("." + color + " { background-color:")), "All backdrop colors exist");
Check(picture.Rows.Sum(rows => rows.Length) == 144 && picture.Rows.SelectMany(rows => rows).All(text =>
    System.Text.Encoding.UTF8.GetByteCount("\u2060" + text) <= 195), "Bounded row count and encoded string size");
var shapes = new[] { "▘▀▌▛▚▜▙█", "▝▀▞▛▐▜▟█", "▖▌▞▛▄▙▟█", "▗▚▐▜▄▙▟█" };
Rgb24 ReadPixel(WorkshopThumbnail thumbnail, int x, int y)
{
    var band = y / 12;
    var quadrant = shapes[y % 2 * 2 + x % 2];
    var color = Color.ParseHex(thumbnail.Backgrounds[band][6..]).ToPixel<Rgb24>().ToVector4();
    for (var i = 0; i < 4; i++)
    {
        var layer = band * 4 + i;
        if (!quadrant.Contains(thumbnail.Rows[layer][y / 2 % 6].ElementAtOrDefault(x / 2))) continue;
        var top = Color.ParseHex(thumbnail.Colors[layer][7..]).ToPixel<Rgb24>().ToVector4();
        color = System.Numerics.Vector4.Lerp(color, top, i switch { 2 => 0.5f, 3 => 1f / 3, _ => 1f });
    }
    var result = new Rgb24();
    result.FromVector4(color);
    return result;
}
for (var y = 0; y < pixels.Height; y++)
    for (var x = 0; x < pixels.Width; x++)
        if (ReadPixel(picture, x, y) != pixels[x, y]) throw new Exception($"Incorrect pixel at {x}, {y}");
Check(true, "Reconstruct all 9216 primary-color pixels across six bands and all quadrant shapes");
for (var y = 0; y < pixels.Height; y++)
    for (var x = 0; x < pixels.Width; x++)
    {
        var v = (byte)(x * 2);
        pixels[x, y] = new Rgb24(v, v, v);
    }
using var ramp = new MemoryStream();
pixels.SaveAsPng(ramp);
var gradient = WorkshopThumbnail.Decode(ramp.ToArray());
var levels = Enumerable.Range(0, pixels.Width).Select(x => ReadPixel(gradient, x, 0).R).ToArray();
Check(levels.Distinct().Count() > 8 && levels.Select((v, x) => Math.Abs(v - 2 * x)).Average() < 12,
    "Blended layers preserve smooth brightness changes with more than eight levels per band");
time.Now = time.Now.AddHours(7);
Check(await cache.GetAsync("123", image) != null && handler.Urls.Count == 3 && handler.Urls.Last() == image,
    "Use .Image URL without another metadata request after expiry");
handler.Url = "https://images.steamusercontent.com.invalid/preview";
Check(await cache.GetAsync("234", "https://example.com/x") == null && handler.Urls.Count == 4, "Reject unrelated hosts");
handler.Url = image;
Check(await cache.GetAsync("234", null) == null && handler.Urls.Count == 4, "Backoff on failed preview");
time.Now = time.Now.AddMinutes(3);
Check(await cache.GetAsync("234", null) != null && handler.Urls.Count == 6, "Retry after cooldown");
handler.WrongId = true;
Check(await cache.GetAsync("999", null) == null && handler.Urls.Count == 7, "No picture from unrelated Steam item");
handler.WrongId = false;
Check(await cache.GetAsync("901", image + "expired") != null && handler.Urls.Count == 10 && handler.Urls.Last() == image,
    "Expired .Image URL falls back to a fresh Steam URL");
using var webp = new MemoryStream();
pixels.SaveAsWebp(webp);
handler.Bytes = webp.ToArray();
Check(await cache.GetAsync("902", image) != null, "WebP preview");
using var wide = new Image<Rgb24>(8193, 10);
using var oversized = new MemoryStream();
wide.SaveAsPng(oversized);
handler.Bytes = oversized.ToArray();
Check(await cache.GetAsync("903", image) == null, "Oversized decoded dimensions are rejected");
handler.Bytes = [0, 1, 2];
Check(await cache.GetAsync("124", image) == null, "Bad image falls back to placeholder");
handler.Bytes = new byte[6 * 1024 * 1024 + 1];
Check(await cache.GetAsync("125", image) == null, "Oversize response is rejected");
using var limited = new WorkshopPreviewCache(logger, handler, time);
var authorTask = limited.AuthorAsync(76561198000000001);
Check(ReferenceEquals(authorTask, limited.AuthorAsync(76561198000000001)) && await authorTask == "Test Author",
    "Visible rows share sanitized Steam author names");
var beforeLimit = handler.Urls.Count;
Check(await limited.GetAsync("1000", image + "limited") == null && await limited.GetAsync("1001", null) == null
    && handler.Urls.Count == beforeLimit + 1, "Steam rate limit pauses new requests");
using var pending = new WorkshopPreviewCache(logger, new FakeSteam(bytes) { Wait = true });
var queued = pending.GetAsync("126", null);
pending.Dispose();
Check(await queued.WaitAsync(TimeSpan.FromSeconds(2)) == null, "Unload cancels pending requests");
pending.Dispose();
Check(await pending.GetAsync("127", image) == null, "Repeated cleanup and requests after unload are safe");
Console.WriteLine($"Passed {count} Workshop preview checks.");

sealed class Clock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class FakeSteam(byte[] bytes) : HttpMessageHandler
{
    public List<string> Urls { get; } = [];
    public string Url = "https://images.steamusercontent.com/ugc/123/456/";
    public byte[] Bytes = bytes;
    public bool WrongId;
    public bool Wait;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Urls.Add(request.RequestUri!.AbsoluteUri);
        if (Wait) await Task.Delay(Timeout.Infinite, token);
        if (request.RequestUri.Host == "steamcommunity.com")
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<profile><steamID>Test Author</steamID></profile>") };
        if (request.Method == HttpMethod.Post)
        {
            var id = WrongId ? "0" : (await request.Content!.ReadAsStringAsync(token)).Split('=').Last();
            var item = new { publishedfileid = id, result = 1, preview_url = Url };
            var body = JsonSerializer.Serialize(new { response = new { publishedfiledetails = new[] { item } } });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        }
        if (request.RequestUri.AbsolutePath.EndsWith("/expired")) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (request.RequestUri.AbsolutePath.EndsWith("/limited")) return new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) };
    }
}
