namespace Diligent.GUI;

/// How a popup closes (after the web's popover kinds): `Auto` on a press outside it and on `back`
/// (Escape, the pad's East), and when another auto popup that it does not hold opens; `Manual` only
/// from code (a dialog); `Hint` (a tooltip) on any press or key, never closing the others, never
/// taking focus or the pointer.
public enum PopupKind : byte
{
    Auto,
    Manual,
    Hint,
}
