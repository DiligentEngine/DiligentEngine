namespace Diligent.GUI;

/// When a button activates: on the release over it (a click), or on the press.
public enum ButtonAction : byte
{
    Release,
    Press,
}

/// An exclusive group of toggle buttons from code (markup groups them by a `name`): at most one
/// is checked, and unless it allows none, a click on the checked one leaves it checked. The
/// buttons hold the group, so it outlives them, and each leaves it as it goes.
public partial class ButtonGroup
{
}

public partial class ButtonIndicator
{
}

public partial class ButtonBase
{
}
