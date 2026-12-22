using Microsoft.Extensions.Logging;
using SwiftlyS2.Shared;
using Sws2Cs2Menus.Contracts;

namespace Sws2Cs2Menus.Services;

internal sealed partial class HudLayoutMenuService
{
    private readonly WorkshopPreviewCache _previews;

    private sealed class PreviewSlot(string? workshopId = null)
    {
        public string? WorkshopId { get; } = workshopId;
        public WorkshopThumbnail? Pending;
        public WorkshopThumbnail? Visible;
    }

    private static bool Mounted(ISwiftlyCore core, string path) =>
        core.GameFileSystem.FileExists(path, "GAME") || core.GameFileSystem.FileExists(path, "MOD");

    internal static bool HasPreviewLayout(ISwiftlyCore core)
    {
        try { return WorkshopPreviewCache.HasPreviewLayout(path => Mounted(core, path)); }
        catch { return false; }
    }

    private string ResolveAuthor(PlayerSession session, HudMenuFrame frame, int index,
        IMenuOptionDefinition option, string comment, ulong author)
    {
        // The Steam ID is also a readable fallback when the profile is unavailable.
        var suffix = author.ToString();
        if (!comment.EndsWith(suffix, StringComparison.Ordinal)) return comment;
        var prefix = comment[..^suffix.Length];
        var lookup = _previews.AuthorAsync(author);
        if (lookup.IsCompletedSuccessfully)
            return lookup.Result is { Length: > 0 } name ? prefix + name : comment;

        _ = ShowAuthorAsync();
        return comment;

        async Task ShowAuthorAsync()
        {
            if (await lookup.ConfigureAwait(false) is not { Length: > 0 } name || !_available) return;
            _core.Scheduler.NextTick(() =>
            {
                lock (_sync)
                {
                    if (!_available || !IsCurrentSession(session) || session.Stack.LastOrDefault() != frame ||
                        frame.PageItems.ElementAtOrDefault(index) != option || session.Entity is not { IsValidEntity: true }) return;
                    SetTextLocked(session, $"sw_item{index}_comment", prefix + name);
                }
            });
        }
    }

    private void UpdatePreviewLocked(PlayerSession session, int index, MapMenuOptionAppearance? map, string? imageUrl)
    {
        var slot = session.Previews[index];
        var id = _config.Menu.WorkshopPreviewFallback ? WorkshopPreviewCache.WorkshopId(map?.ThumbnailKey) : null;
        if (slot.WorkshopId == id) return; // Includes the one-second live vote refresh.
        if (slot.Visible is not null)
        {
            SetClassLocked(session, $"sw_item{index}_preview", "sw-preview-ready", false);
            for (var band = 0; band < WorkshopThumbnail.Bands; band++)
                SetClassLocked(session, $"sw_item{index}_p{band * WorkshopThumbnail.Masks}", slot.Visible.Backgrounds[band], false);
            for (var i = 0; i < WorkshopThumbnail.Layers; i++)
                SetClassLocked(session, $"sw_item{index}_p{i}", slot.Visible.Colors[i], false);
        }
        // Replacing the slot invalidates all earlier callbacks, even after paging away and back.
        session.Previews[index] = slot = new PreviewSlot(id);
        if (id is null || session.ThumbnailClasses[index] is not { } thumbnailClass) return;

        try
        {
            var task = _previews.GetMissingAsync(id, thumbnailClass, imageUrl, path => Mounted(_core, path));
            if (task.IsCompletedSuccessfully)
            {
                if (task.Result is { } cached) QueuePreviewLocked(session, slot, cached);
            }
            else
            {
                _ = ShowWhenReadyAsync(session, index, slot, task);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[sws2-cs2menus] Cannot check thumbnail for Workshop map {Id}", id);
        }
    }

    private async Task ShowWhenReadyAsync(PlayerSession session, int index, PreviewSlot slot,
        Task<WorkshopThumbnail?> task)
    {
        try
        {
            var thumbnail = await task.ConfigureAwait(false);
            if (thumbnail is null || !_available) return;
            _core.Scheduler.NextTick(() =>
            {
                lock (_sync)
                {
                    if (!_available || !_config.Menu.WorkshopPreviewFallback || !IsCurrentSession(session)
                        || session.Previews[index] != slot
                        || session.Entity is not { IsValidEntity: true }) return;
                    QueuePreviewLocked(session, slot, thumbnail);
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "[sws2-cs2menus] Preview for Workshop map {Id} could not be displayed", slot.WorkshopId);
        }
    }

    // A full cached page carries five images. Spread the variable writes over successive ticks.
    // Pending images belong to their slots, so a page change drops all obsolete work.
    private void QueuePreviewLocked(PlayerSession session, PreviewSlot slot, WorkshopThumbnail thumbnail)
    {
        slot.Pending = thumbnail;
        if (session.PreviewScheduled) return;
        _core.Scheduler.NextTick(() => PaintNextPreview(session));
        session.PreviewScheduled = true;
    }

    private void PaintNextPreview(PlayerSession session)
    {
        lock (_sync)
        {
            session.PreviewScheduled = false;
            if (!_available || !_config.Menu.WorkshopPreviewFallback || !IsCurrentSession(session)
                || session.Entity is not { IsValidEntity: true }) return;

            var index = Array.FindIndex(session.Previews, slot => slot.Pending is not null);
            if (index < 0) return;
            var current = session.Previews[index];
            DrawPreviewLocked(session, index, current.Pending!);
            current.Pending = null;
            if (Array.Exists(session.Previews, slot => slot.Pending is not null))
            {
                _core.Scheduler.NextTick(() => PaintNextPreview(session));
                session.PreviewScheduled = true;
            }
        }
    }

    private void DrawPreviewLocked(PlayerSession session, int index, WorkshopThumbnail preview)
    {
        // Only repaint this slot. Never reopen a closed menu, change page, or reset hold-E input.
        for (var band = 0; band < WorkshopThumbnail.Bands; band++)
            SetClassLocked(session, $"sw_item{index}_p{band * WorkshopThumbnail.Masks}", preview.Backgrounds[band], true);
        for (var i = 0; i < WorkshopThumbnail.Layers; i++)
        {
            var layer = $"sw_item{index}_p{i}";
            SetClassLocked(session, layer, preview.Colors[i], true);
            for (var row = 0; row < preview.Rows[i].Length; row++)
            {
                var text = preview.Rows[i][row];
                var label = $"{layer}_{row}";
                SetTextLocked(session, label, text);
            }
        }
        session.Previews[index].Visible = preview;
        SetClassLocked(session, $"sw_item{index}_preview", "sw-preview-ready", true);
    }
}
