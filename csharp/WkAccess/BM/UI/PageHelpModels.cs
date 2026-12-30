namespace WkAccess.BM.UI;

/// <summary>Page-help facts are deliberately passive data. The policy never holds a widget delegate.</summary>
internal enum PageHelpKeyKind
{
    Literal,
    ModAction,
}

/// <summary>One operation that the game/our own menu is currently offering.</summary>
internal sealed class PageHelpOffer
{
    public string Id { get; set; } = "";
    public PageHelpKeyKind Kind { get; set; }
    /// <summary>A fixed/NATIVE key label, or an action ID when Kind is ModAction.</summary>
    public string Key { get; set; } = "";
    public string Action { get; set; } = "";
    /// <summary>Lower numbers are more useful at this exact focus. Ties keep game/facts order.</summary>
    public int Priority { get; set; } = 100;
    /// <summary>False for a row that is known but not currently usable.</summary>
    public bool Available { get; set; } = true;
    // Only explicitly documented menu/profile actions can display a missing binding.
    public bool ShowUnbound { get; set; }

    public PageHelpOffer Clone() => (PageHelpOffer)MemberwiseClone();
}

/// <summary>
/// A factual snapshot captured only when the player asks or presses a key inside the open help.
/// Owner/Focus are references used only for identity checks; no text or state is retained after Close.
/// </summary>
internal sealed class PageHelpSnapshot
{
    public bool Eligible { get; set; }
    public bool NeedsIsolation { get; set; }
    public object? Owner { get; set; }
    public object? Focus { get; set; }
    public string Context { get; set; } = "";
    public PageHelpOffer[] Keyboard { get; set; } = Array.Empty<PageHelpOffer>();
    public PageHelpOffer[] Gamepad { get; set; } = Array.Empty<PageHelpOffer>();

    public static PageHelpSnapshot Unavailable => new();
}
