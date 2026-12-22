using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Players;
using Sws2Cs2Menus.Contracts;

namespace Sws2Cs2Menus.Services;

internal static class MenuVisibility
{
    public static bool HasMenuPermission(this ISwiftlyCore core, IPlayer player, string? permission) =>
        string.IsNullOrWhiteSpace(permission) || core.Permission.PlayerHasPermission(player.SteamID, permission);

    public static bool IsVisible(this ISwiftlyCore core, IPlayer player, IMenuOptionDefinition option) =>
        !option.Hidden && core.HasMenuPermission(player, option.Permission)
            && core.HasMenuPermission(player, option.SubMenu?.Permission);

    public static bool HasVisibleOptions(this ISwiftlyCore core, IPlayer player, IMenuDefinition menu) =>
        menu.Options.Any(option => core.IsVisible(player, option));

    // Most map menus have no hidden rows. Reuse the immutable options in that case.
    public static IReadOnlyList<IMenuOptionDefinition> VisibleOptions(this ISwiftlyCore core,
        IPlayer player, IMenuDefinition menu)
    {
        var options = menu.Options;
        for (var i = 0; i < options.Count; i++)
        {
            if (core.IsVisible(player, options[i])) continue;
            var visible = new List<IMenuOptionDefinition>(options.Count - 1);
            for (var j = 0; j < i; j++) visible.Add(options[j]);
            for (var j = i + 1; j < options.Count; j++)
                if (core.IsVisible(player, options[j])) visible.Add(options[j]);
            return visible;
        }
        return options;
    }
}
