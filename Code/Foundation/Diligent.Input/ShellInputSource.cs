using System;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Input;

/// The common case: the whole application's devices, straight off the shell.
public sealed class ShellInputSource : IInputSourceProvider
{
    private IInputManager? m_input;

    /// The manager is BORROWED. A shell outlives the runtime reading from it, and two owners of
    /// one device list is not a thing this can be.
    public ShellInputSource(IInputManager? input) => m_input = input;

    public IKeyboard? Keyboard => m_input?.Keyboard;

    public IMouse? Mouse => m_input?.Mouse;

    public ITouch? Touch => m_input?.Touch;

    public int GamepadCount => (m_input != null) ? m_input.GamepadCount : 0;

    public ReadOnlySpan<InputEvent> Events => (m_input != null) ? m_input.Events : default;

    /// Rebinds to another manager, or to none: a shell that restarts hands over a new one rather
    /// than making everything holding a source rebuild.
    public void SetInput(IInputManager? input) => m_input = input;

    public IGamepad? GetGamepad(int index) => m_input?.GetGamepad(index);

    /// The window the pointer moves over: its host sets it as the window resizes.
    public Float2 PointerArea { get; set; }
}
