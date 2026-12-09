namespace Diligent.GUI;

/// What a focus scope does when navigation reaches its edge: not a scope; pass to the neighbours
/// outside it (the default for a scope); wrap around to its other side (menus, carousels); or
/// contain focus (a dialog).
public enum NavScope : byte
{
    None,
    Pass,
    Wrap,
    Contain,
}

public partial class Node
{
    // Overrides where the geometry is wrong (`nav-up`, `nav-down`, `nav-left`, `nav-right`,
    // `nav-next`, `nav-prev`): a widget's id to go to, `none` to stop, or `auto` (or empty) for the
    // picker or the tab order. Reflected with their CSS names, so sheets, markup and scripts set
    // them alike; a scope's kind (`nav-scope`: pass, wrap, contain, none) and default focus
    // (`nav-default`) likewise.
    public enum NavOverride : byte
    {
        Up,
        Down,
        Left,
        Right,
        Next,
        Previous,
        Count,
    }

    /// Which way its content runs: as what holds it does (the top of a GUI: its language's, as the
    /// Localization's tables say), left to right, or right to left (CSS's `direction`). Auto
    /// (HTML's dir="auto"): its text's paragraphs each run as their first strong character reads,
    /// typed or translated; its boxes run as what holds it does.
    public enum LayoutDirection : byte
    {
        Inherit,
        LeftToRight,
        RightToLeft,
        Auto,
    }

    /// Whether its translated properties resolve their keys: as what holds it does (the root
    /// does), always, or never (a key then shows as written).
    public enum AutoTranslate : byte
    {
        Inherit,
        Always,
        Off,
    }
}
