namespace Diligent.Core;

/// The shape a game is made for: Any takes the window's shape; Landscape or Portrait is turned to
/// fit a window of the other shape (ContentFit.TurnFor). Its cases are reflected: a settings
/// editor offers them by name.
public enum ScreenOrientation
{
    Any,
    Landscape,
    Portrait,
}
