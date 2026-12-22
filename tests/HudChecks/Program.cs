using Microsoft.Extensions.DependencyInjection;
using SwiftlyS2.Shared.Players;
using Sws2Cs2Menus.Configuration;
using Sws2Cs2Menus.Contracts;
using Sws2Cs2Menus.Services;
using Sws2Cs2Menus.Menus;

var checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new InvalidOperationException(message);
}

var defaults = new MenuBuilder(" ", 99, true, false, true);
var unnamed = defaults.AddOption(o => o.Text(" ")).Build();
Check(unnamed.Title == "Menu" && unnamed.PageSize == MenuServiceConstants.DefaultPageSize
    && unnamed.ShowBack && !unnamed.ShowClose && unnamed.CloseOnSelect, "Builder preserves default settings and clamps page size");
Check(unnamed.Id.StartsWith("menu-") && unnamed.Id.Length == 13 && unnamed.Id == defaults.Build().Id
    && unnamed.Options[0].Id.StartsWith("option-") && unnamed.Options[0].Id.Length == 15
    && unnamed.Options[0].Text == unnamed.Options[0].Id, "Generated menu and option IDs are stable and retain their format");
var explicitIds = defaults.Id("search").PageSize(0).AddOption(o => o.Id("map-1")).Build();
Check(explicitIds.Id == "search" && explicitIds.PageSize == 1 && explicitIds.Options[1].Text == "map-1"
    && unnamed.Options.Count == 1, "Explicit IDs and page size overrides leave previous builds unchanged");

var legacy = new LegacyBackend();
Check(typeof(IMenuService).Assembly.GetName().Version == new Version(1, 0, 0, 0), "Shared ABI version stays stable across plugin preview/release versions");
Check(typeof(IMenuService).GetProperty("IsCustomHudAvailable") is null, "HUD capability must not extend the shared base menu interface");
Check(Enum.TryParse<MenuLayout>("MapVote", out var voteLayout) && voteLayout == (MenuLayout)5, "MapVote layout is appended without changing existing layout values");
var voteAppearance = new MapMenuOptionAppearance(2, 3, 4, 5, "workshop:1") { VoteCount = 3, VotePercent = 67 };
Check(voteAppearance.VoteCount == 3 && voteAppearance.VotePercent == 67 && voteAppearance.CkzNubTier == 2 && voteAppearance.VnlNubTier == 4, "Vote tallies extend map option metadata without changing existing ratings");
Check(voteAppearance.ThumbnailClass == "map-thumb-6a7820da9fec66a0"
    && ReferenceEquals(voteAppearance.ThumbnailClass, (voteAppearance with { VoteCount = 4 }).ThumbnailClass),
    "Vote refresh reuses the packaged thumbnail class");
Check((voteAppearance with { ThumbnailKey = "WORKSHOP:1" }).ThumbnailClass == voteAppearance.ThumbnailClass
    && (voteAppearance with { ThumbnailKey = "workshop:2" }).ThumbnailClass != voteAppearance.ThumbnailClass
    && (voteAppearance with { ThumbnailKey = null }).ThumbnailClass is null,
    "Changing a copied appearance's map key cannot reuse a stale thumbnail");
var keep = new MenuOptionDefinition { Id = MenuServiceConstants.KeepCurrentMapOptionId, Text = "Keep" };
var maps = Enumerable.Range(0, 6).Select(i => new MenuOptionDefinition { Id = $"m{i}", Text = $"Map {i}" }).ToArray();
var menu = new MenuDefinition { Id = "ballot", Title = "Vote", Layout = voteLayout, PageSize = 5 };
var frame = new HudMenuFrame(menu);
frame.Populate([keep, .. maps]);
Check(!frame.WantsInput && frame.ResolveButton("sw_item0") is null && frame.ResolveButton("sw_keep") is null, "Ballot is passive until E");
frame.UseKeyDown = true;
Check(frame.WantsInput && frame.PageCount == 2 && frame.ResolveButton("sw_item4") == maps[4]
    && frame.ResolveButton("sw_keep") == keep, "Five maps plus a pinned keep option");
frame.Page = 1;
var refreshed = new HudMenuFrame(menu);
Check(refreshed.RestoreFrom(frame) && refreshed.WantsInput, "Ticker preserves held E");
refreshed.Populate([keep, .. maps]);
Check(refreshed.Page == 1 && refreshed.ResolveButton("sw_item0") == maps[5]
    && refreshed.ResolveButton("sw_item1") is null && refreshed.ResolveButton("sw_keep") == keep, "Partial page has no stale items");
refreshed.UseKeyDown = false;
Check(!refreshed.WantsInput && refreshed.ResolveButton("sw_keep") is null, "Release rejects late clicks");
var next = new HudMenuFrame(new MenuDefinition { Id = "next", Title = "Vote", Layout = voteLayout, PageSize = 5 });
Check(!next.RestoreFrom(frame) && !next.WantsInput && next.Page == 0, "New ballots do not inherit input or page");
next.Populate([keep, .. maps.Take(5)]);
Check(next.PageCount == 1, "Keep does not create an extra page");
var sharedRows = Array.AsReadOnly<IMenuOptionDefinition>([maps[0], maps[1], keep, .. maps.Skip(2)]);
next.Populate(sharedRows);
Check(sharedRows[2] == keep && next.KeepOption == keep && next.PageItems.SequenceEqual(maps.Take(5)),
    "Pinning keep in the middle preserves shared row order");
next.Populate([keep]);
Check(next.KeepOption == keep && next.PageCount == 1 && next.PageItems.Length == 0, "Keep-only ballot clears old rows");
var picker = new HudMenuFrame(new MenuDefinition { Id = "picker", Title = "Reserve", Layout = MenuLayout.MapPicker, PageSize = 5 });
picker.Populate([.. maps]);
Check(picker.WantsInput && picker.PageItems.Length == 4 && picker.ResolveButton("sw_keep") is null, "Map picker still captures immediately with four slots");
var many = Enumerable.Range(0, 23).Select(i => new MenuOptionDefinition { Id = $"workshop:{i}", Text = "kz_test" }).ToArray();
var paged = new HudMenuFrame(new MenuDefinition { Id = "same", Title = "Match", Layout = MenuLayout.MapChangePicker, PageSize = 5 })
    { UseKeyDown = true };
for (var page = 0; page < 5; page++)
{
    paged.Page = page;
    paged.Populate(many);
    Check(paged.PageCount == 5 && paged.PageItems.SequenceEqual(many.Skip(page * 5).Take(5))
        && paged.ResolveButton("sw_item0") == many[page * 5], "Same-title results select the ID on the current page");
}
Check(paged.ResolveButton("sw_item3") is null, "Partial final page rejects stale clicks");
var search = new HudMenuFrame(new MenuDefinition { Id = "search", Title = "kz_a", Layout = MenuLayout.MapPrefixPicker, PageSize = 5 });
search.Populate([.. maps]);
Check(search.IsCompactMapMenu && !search.WantsInput && search.PageCount == 2 && search.PageItems.Length == 5,
    "Prefix picker starts passive with five matches per page");
search.UseKeyDown = true;
Check(search.ResolveButton("sw_keep") is null && search.ResolveButton("sw_item4") == maps[4],
    "Prefix picker only selects maps while E is held");
search.Page = 1;
search.Populate([.. maps]);
Check(search.ResolveButton("sw_item0") == maps[5] && search.ResolveButton("sw_item1") is null,
    "The last prefix match is selectable on page two without stale rows");
search.UseKeyDown = false;
Check(search.ResolveButton("sw_item0") is null, "Releasing E prevents an accidental reservation");
var change = new HudMenuFrame(new MenuDefinition { Id = "force", Title = "kz_a", Layout = MenuLayout.MapChangePicker, PageSize = 5 });
change.Populate([.. maps]);
Check(change.IsCompactMapMenu && !change.WantsInput && change.ResolveButton("sw_item0") is null
    && change.PageCount == 2 && change.PageItems.Length == 5, "Admin search is passive and shows five maps per page");
change.UseKeyDown = true;
Check(change.ResolveButton("sw_keep") is null && change.ResolveButton("sw_item4") == maps[4], "Admin can only choose a map");
change.Page = 1;
change.Populate([.. maps]);
Check(change.ResolveButton("sw_item0") == maps[5] && change.ResolveButton("sw_item1") is null, "Page two selects the sixth map");
change.UseKeyDown = false;
Check(change.ResolveButton("sw_item0") is null, "Releasing E prevents a forced change");
using var proxy = new MenuServiceProxy(legacy);
Check(proxy.IsAvailable && !proxy.IsCustomHudAvailable && !proxy.UsesHud, "Classic fallback cannot satisfy a HUD-only consumer");
var services = new ServiceCollection();
services.AddKeyedSingleton<IMenuService>(MenuServiceConstants.InterfaceKey, proxy);
using (var oldProvider = services.BuildServiceProvider())
    Check(oldProvider.GetKeyedService<Func<bool>>(MenuServiceConstants.CustomHudInterfaceKey) is null, "Older providers have no optional HUD capability");
services.AddKeyedSingleton<Func<bool>>(MenuServiceConstants.CustomHudInterfaceKey, () => proxy.IsCustomHudAvailable);
using var provider = services.BuildServiceProvider();
var sharedMenus = provider.GetRequiredKeyedService<IMenuService>(MenuServiceConstants.InterfaceKey);
var hudReady = provider.GetRequiredKeyedService<Func<bool>>(MenuServiceConstants.CustomHudInterfaceKey);
Check(sharedMenus.IsAvailable && !hudReady(), "Keyed BCL callback rejects classic rendering even with an older exported menu DLL");
var hud = new HudBackend();
proxy.ReplaceBackend(hud);
Check(legacy.Closed && legacy.Disposed, "Backend switch closes old sessions before advertising HUD");
Check(proxy.IsCustomHudAvailable && proxy.UsesHud && hudReady(), "Mounted HUD is advertised through the proxy and callback");
hud.Ready = false;
Check(!proxy.IsCustomHudAvailable && !hudReady(), "Lost/unmounted layout immediately withdraws capability");
hud.Ready = true;
hud.Available = false;
Check(!proxy.IsCustomHudAvailable && !hudReady(), "Stopped HUD cannot be used even if its resources remain mounted");
hud.Available = true;
Check(proxy.IsCustomHudAvailable, "Readiness recovers without replacing the shared interface");
var fallback = new LegacyBackend();
proxy.ReplaceBackend(fallback);
Check(hud.Closed && hud.Disposed && !proxy.IsCustomHudAvailable && !hudReady(), "Switching back to classic closes HUD sessions and withdraws capability");
proxy.ReplaceBackend(new HudBackend());
Check(hudReady(), "Previously resolved callback follows subsequent backend replacements");
proxy.Dispose();
Check(!hudReady(), "Disposed backend withdraws readiness from existing consumers");
Console.WriteLine($"{checks} HUD capability regression checks passed.");

// Classic backend uses the internal capability default without extending IMenuService.
class LegacyBackend : IMenuBackend
{
    public bool Available { get; set; } = true;
    public bool Closed { get; private set; }
    public bool Disposed { get; private set; }
    public bool IsAvailable => Available;
    public event EventHandler<MenuSessionEventArgs>? MenuOpened { add { } remove { } }
    public event EventHandler<MenuSessionEventArgs>? MenuClosed { add { } remove { } }
    public IMenuBuilder CreateMenu(string title) => throw new NotSupportedException();
    public MenuOpenResult Open(IPlayer player, IMenuDefinition menu) => MenuOpenResult.Opened;
    public MenuOpenResult OpenSubMenu(IPlayer player, IMenuDefinition menu) => MenuOpenResult.Opened;
    public MenuOpenResult ReplaceCurrent(IPlayer player, IMenuDefinition menu) => MenuOpenResult.Opened;
    public bool Back(IPlayer player) => false;
    public bool Close(IPlayer player) => true;
    public bool IsOpen(IPlayer player) => false;
    public IMenuDefinition? GetCurrentMenu(IPlayer player) => null;
    public IReadOnlyList<IMenuDefinition> GetNavigationStack(IPlayer player) => [];
    public void CloseAll() => Closed = true;
    public void ApplyConfig(MenuConfig config) { }
    public void Shutdown(MenuCloseReason reason) => Available = false;
    public void ClearSessions(MenuCloseReason reason) { }
    public void CleanupPlayer(int playerId, MenuCloseReason reason = MenuCloseReason.Disconnected) { }
    public void OnPlayerJoined(IPlayer player) { }
    public void Dispose() { Disposed = true; Available = false; }
}

sealed class HudBackend : LegacyBackend, IMenuBackend
{
    public bool Ready { get; set; } = true;
    public bool IsCustomHudAvailable => Ready;
}
