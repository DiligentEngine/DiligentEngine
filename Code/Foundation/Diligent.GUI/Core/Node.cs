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

/// One GUI's element table: what a script's handle to a node resolves through, a slot and a
/// generation, so the tree owns its nodes and a script only ever holds them weakly. Each GUI owns
/// one, so two GUIs never share slots and a handle survives its node moving between roots. Handles
/// hold a reference to the table: when its GUI goes, the table is closed and every handle into it
/// reads as gone, never as freed memory. A slot does not hold its node: a node frees its slot as
/// it is destroyed.
public partial class ElementTable
{
    private partial struct Slot
    {
    }
}

public partial class Node
{
    /// Where a weak reference to a node resolves: its GUI's table, a slot and a generation.
    public partial struct ElementRef
    {
    }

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

    /// The node's own values, captured when a sheet first styles it. A class: it owns a layout
    /// style.
    public partial class UnstyledValues
    {
    }

    /// While one is open, the node's setters write without pinning: what a sheet applies, and a
    /// widget's defaults (set in its constructor, the values a sheet returns to). Held by `using`,
    /// so it ends with its block.
    public partial struct StyleWriteScope
    {
    }

    /// One argument of a translated text: a literal, or a value of the GUI's data by name. A
    /// class: it owns its text.
    public partial class TranslationArgument
    {
    }

    protected partial class Listener
    {
    }

    // Where each child's drawing reaches, in this node's children's space, ordered along the axis
    // they spread on, with the farthest reach so far at each place.
    private partial class ChildIndex
    {
    }

    private partial class CommandHandlerEntry
    {
    }

    private partial struct PropertyBinding
    {
    }

    private partial class TranslatedProperty
    {
    }

    // The last few measures, by the constraints each was for. One slot is not enough: a flex item
    // is measured for its base size and again at its resolved size, and with one slot each level of
    // nesting would measure what it holds twice (2^depth).
    private partial struct MeasureEntry
    {
    }
}

/// What Node.bf keeps out of the public surface.
internal static partial class NodeDetail
{
}
