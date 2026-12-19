using Sws2Cs2Menus.Contracts;

namespace Sws2Cs2Menus.Services;

/// <summary>One HUD page and its input state, scoped to a single player and menu.</summary>
internal sealed class HudMenuFrame(IMenuDefinition menu)
{
    public const int ItemSlots = 5;
    public IMenuDefinition Menu { get; } = menu;
    public int Page { get; set; }
    public int PageCount { get; private set; } = 1;
    public IMenuOptionDefinition[] PageItems { get; private set; } = [];
    public IMenuOptionDefinition? KeepOption { get; private set; }
    public bool UseKeyDown { get; set; }
    public bool IsCompactMapMenu => Menu.Layout is MenuLayout.MapVote or MenuLayout.MapPrefixPicker or MenuLayout.MapChangePicker;
    public bool WantsInput => !IsCompactMapMenu || UseKeyDown;

    // Live tallies replace the definition every second, even while the player is clicking.
    public bool RestoreFrom(HudMenuFrame previous)
    {
        if (previous.Menu.Id != Menu.Id || previous.Menu.Layout != Menu.Layout) return false;
        Page = previous.Page;
        UseKeyDown = previous.UseKeyDown;
        return true;
    }

    public void Populate(List<IMenuOptionDefinition> visibleOptions)
    {
        KeepOption = Menu.Layout == MenuLayout.MapVote
            ? visibleOptions.FirstOrDefault(option => option.Id == MenuServiceConstants.KeepCurrentMapOptionId)
            : null;
        if (KeepOption is not null) visibleOptions.Remove(KeepOption);

        var limit = Menu.Layout switch
        {
            MenuLayout.Dashboard => 2,
            MenuLayout.MapPicker => 4,
            _ => ItemSlots
        };
        var size = Math.Clamp(Menu.PageSize, 1, limit);
        PageCount = Math.Max(1, (visibleOptions.Count + size - 1) / size);
        Page = Math.Clamp(Page, 0, PageCount - 1);
        PageItems = visibleOptions.Skip(Page * size).Take(size).ToArray();
    }

    public IMenuOptionDefinition? ResolveButton(string buttonId)
    {
        if (!WantsInput) return null;
        if (buttonId == "sw_keep") return KeepOption;
        return buttonId.StartsWith("sw_item", StringComparison.Ordinal)
            && int.TryParse(buttonId.AsSpan("sw_item".Length), out var index)
            && index >= 0 && index < PageItems.Length ? PageItems[index] : null;
    }
}
