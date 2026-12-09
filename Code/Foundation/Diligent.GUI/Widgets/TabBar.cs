namespace Diligent.GUI;

/// Which tabs show their close part.
public enum TabCloseDisplay : byte
{
    /// None: tabs close from code alone.
    Never,
    /// The selected tab's.
    Selected,
    /// The selected tab's and the hovered one's.
    Hover,
    /// Every closable tab's.
    Always,
}

/// When the strip's list button shows.
public enum TabListDisplay : byte
{
    /// While the tabs overflow the strip.
    Overflow,
    /// Always (a strip whose button does more than list: docking's).
    Always,
}

public partial class TabCloseButton
{
}

public partial class Tab
{
}

public partial class TabStrip
{
}

public partial class TabListButton
{
}

public partial class TabCloseAllButton
{
}

public partial class TabBar
{
}

/// What TabBar.bf keeps out of the public surface.
internal static partial class TabBarDetail
{
}
