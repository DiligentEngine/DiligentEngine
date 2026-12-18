using System;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Input;

/// Where a runtime reads its devices.
///
/// A seam rather than a direct shell reference, because the same map has to evaluate against
/// different devices depending on who is asking: the game host hands over the whole shell, while
/// play-in-editor hands over the game viewport's GATED facades so an unfocused viewport forwards
/// nothing.
///
/// Every accessor may return null, and a count may be zero. Devices come and go, and evaluation
/// reads absence as released rather than as an error.
public interface IInputSourceProvider
{
    IKeyboard? Keyboard { get; }

    IMouse? Mouse { get; }

    int GamepadCount { get; }

    /// Touch coordinates are NORMALISED window space, which is what the touch bindings' region
    /// model is expressed in.
    ///
    /// Defaulted, because not every provider has one.
    ITouch? Touch => null;

    /// This frame's tagged event stream, gated the same way the facades are.
    ///
    /// Polling cannot carry ORDER or PAYLOAD: a key sequence and the characters of text input both
    /// need these. Valid until the next shell pump. Defaulted empty so a pure polling provider, a
    /// test fake, stays valid.
    ReadOnlySpan<InputEvent> Events => default;

    IGamepad? GetGamepad(int index);

    /// The size of the area the mouse's position is measured in (the game's view, in the units
    /// Mouse reports), so the pointer reads 0 to 1 over the view. Zero when the source does not
    /// know it, and then only a finger is a pointer.
    Float2 PointerArea { get; }
}
