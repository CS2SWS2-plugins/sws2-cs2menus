using Microsoft.Extensions.Logging;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Players;
using Sws2Cs2Menus.Configuration;
using Sws2Cs2Menus.Contracts;
using Sws2Cs2Menus.Menus;

namespace Sws2Cs2Menus.Services;

/// <summary>Common menu creation, access checks and lifecycle notifications for both renderers.</summary>
internal abstract class MenuBackend(ISwiftlyCore core, MenuConfig config) : IMenuBackend
{
    protected readonly ISwiftlyCore _core = core;
    protected readonly ILogger _logger = core.Logger;
    protected MenuConfig _config = config;
    protected volatile bool _available = true;

    public bool IsAvailable => _available;
    public virtual bool IsCustomHudAvailable => false;
    public event EventHandler<MenuSessionEventArgs>? MenuOpened;
    public event EventHandler<MenuSessionEventArgs>? MenuClosed;

    public void ApplyConfig(MenuConfig config) => _config = config;

    public IMenuBuilder CreateMenu(string title)
    {
        var menu = _config.Menu;
        return new MenuBuilder(title, menu.DefaultPageSize, menu.ShowBack, menu.ShowClose, menu.CloseOnSelect);
    }

    public MenuOpenResult Open(IPlayer player, IMenuDefinition menu) => OpenInternal(player, menu, push: false);
    public MenuOpenResult OpenSubMenu(IPlayer player, IMenuDefinition menu) => OpenInternal(player, menu, push: true);
    public MenuOpenResult ReplaceCurrent(IPlayer player, IMenuDefinition menu) =>
        OpenInternal(player, menu, push: true, replaceCurrent: true);

    private MenuOpenResult OpenInternal(IPlayer player, IMenuDefinition menu, bool push, bool replaceCurrent = false)
    {
        ArgumentNullException.ThrowIfNull(menu);
        if (!_available) return MenuOpenResult.Unavailable;
        if (!IsUsablePlayer(player)) return MenuOpenResult.InvalidPlayer;
        if (!_core.HasMenuPermission(player, menu.Permission)) return MenuOpenResult.NoPermission;
        if (!_core.HasVisibleOptions(player, menu)) return MenuOpenResult.NoOptions;
        return OpenCore(player, menu, push, replaceCurrent);
    }

    protected abstract MenuOpenResult OpenCore(IPlayer player, IMenuDefinition menu, bool push, bool replaceCurrent);
    public abstract bool Back(IPlayer player);
    public abstract bool Close(IPlayer player);
    public abstract bool IsOpen(IPlayer player);
    public abstract IMenuDefinition? GetCurrentMenu(IPlayer player);
    public abstract IReadOnlyList<IMenuDefinition> GetNavigationStack(IPlayer player);
    public void CloseAll() => ClearSessions(MenuCloseReason.Closed);
    public abstract void Shutdown(MenuCloseReason reason);
    public abstract void ClearSessions(MenuCloseReason reason);
    public abstract void CleanupPlayer(int playerId, MenuCloseReason reason = MenuCloseReason.Disconnected);
    public virtual void OnPlayerJoined(IPlayer player) { }
    public abstract void Dispose();

    protected static bool IsUsablePlayer(IPlayer player)
    {
        return player != null
            && player.IsValid
            && !player.IsFakeClient
            && (player.Controller?.IsValid ?? false);
    }

    protected void InvokeClosed(IMenuDefinition menu, IPlayer player, MenuCloseReason reason)
    {
        if (menu.Closed == null)
        {
            return;
        }

        var context = new MenuContext
        {
            Player = player,
            Menu = menu,
            Service = this,
            Reason = reason
        };

        _ = InvokeClosedAsync(menu, context, reason);
    }

    private async Task InvokeClosedAsync(IMenuDefinition menu, MenuContext context, MenuCloseReason reason)
    {
        try
        {
            await menu.Closed!(context);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "[sws2-cs2menus] Closed callback for menu '{MenuId}' threw for {PlayerName} ({PlayerId}, {Reason})",
                menu.Id,
                context.Player.Name,
                context.Player.PlayerID,
                reason);
        }
    }

    protected void RaiseMenuOpened(IPlayer player, IMenuDefinition menu)
    {
        try
        {
            MenuOpened?.Invoke(this, new MenuSessionEventArgs { Player = player, Menu = menu });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "[sws2-cs2menus] MenuOpened handler threw");
        }
    }

    protected void RaiseMenuClosed(IPlayer player, IMenuDefinition menu, MenuCloseReason reason)
    {
        try
        {
            MenuClosed?.Invoke(this, new MenuSessionEventArgs { Player = player, Menu = menu, Reason = reason });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "[sws2-cs2menus] MenuClosed handler threw");
        }
    }
}
