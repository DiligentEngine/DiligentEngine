using System;
using Diligent.Core;
using Diligent.Input;
using Diligent.Shell;

namespace Diligent.Editor.Play;

/// The game's input, read through the viewport's surface so the run only sees the mouse while it
/// hovers the viewport, and the keys, gamepads and event stream only while the viewport is the
/// GUI's focused node: a field elsewhere in the editor types without the game reading it (one app
/// keyboard).
public sealed class GameViewportInputSource : IInputSourceProvider
{
    /// Both borrowed.
    public Diligent.GUI.Viewport? Viewport;
    public IInputManager? ShellInput;

    public IKeyboard? Keyboard => ((Viewport != null) && Viewport.IsFocused) ? Viewport.Keyboard : null;

    public IMouse? Mouse => Viewport?.Mouse;

    public int GamepadCount => (ShellInput != null)
        ? System.Math.Min(ShellInput.GamepadCount, InputSurface.MaxGamepads)
        : 0;

    public ITouch? Touch => Viewport?.Touch;

    public ReadOnlySpan<InputEvent> Events
    {
        get
        {
            // Key and text events stream only while the viewport owns the keyboard: the same gate
            // the surface's keyboard applies to the polled reads.
            InputSurface? surface = FocusedSurface;
            if ((surface == null) || !surface.Focused || (ShellInput == null))
            {
                return default;
            }

            return ShellInput.Events;
        }
    }

    /// The viewport's surface while the viewport is the GUI's focused node; else null.
    private InputSurface? FocusedSurface =>
        ((Viewport != null) && Viewport.IsFocused) ? Viewport.HostedSurface : null;

    public IGamepad? GetGamepad(int index) => FocusedSurface?.Gamepad(index);

    /// The viewport's content: its mouse reads in the content's pixels.
    public Float2 PointerArea => (Viewport?.HostedSurface is InputSurface surface)
        ? surface.Fit.ContentSize
        : new Float2(0.0f, 0.0f);
}
