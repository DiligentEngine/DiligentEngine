using System;

namespace Diligent.Shell.Null;

/// Devices that report nothing.
///
/// They exist so a headless caller can use Input uniformly with no null checks. A shell whose
/// Input returned null would push that check into every consumer, and the one that forgets it
/// crashes only on the headless path.
public sealed class NullKeyboard : IKeyboard
{
    public KeyModifiers Modifiers => KeyModifiers.None;

    public bool IsKeyDown(KeyCode key) => false;

    public bool IsKeyPressed(KeyCode key) => false;

    public bool IsKeyReleased(KeyCode key) => false;
}

public sealed class NullMouse : IMouse
{
    public float X => 0.0f;

    public float Y => 0.0f;

    public float GlobalX => 0.0f;

    public float GlobalY => 0.0f;

    public float DeltaX => 0.0f;

    public float DeltaY => 0.0f;

    public float ScrollX => 0.0f;

    public float ScrollY => 0.0f;

    public bool RelativeMode => false;

    /// Visible, because that is the state a headless run is notionally in and a consumer asking is
    /// usually deciding whether to draw its own cursor.
    public bool CursorVisible => true;

    public bool IsButtonDown(MouseButton button) => false;

    public bool IsButtonPressed(MouseButton button) => false;

    public bool IsButtonReleased(MouseButton button) => false;

    public ReadOnlySpan<MouseStep> Steps => ReadOnlySpan<MouseStep>.Empty;

    public void SetRelativeMode(bool enabled)
    {
    }

    public void SetCursorVisible(bool visible)
    {
    }

    public void SetCursor(CursorType cursor)
    {
    }

    public void SetGlobalCapture(bool enabled)
    {
    }
}

public sealed class NullTouch : ITouch
{
    public int TouchCount => 0;

    public bool HasTouch => false;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        point = default;
        return false;
    }
}

public sealed class NullInputManager : IInputManager
{
    public IKeyboard Keyboard { get; } = new NullKeyboard();

    public IMouse Mouse { get; } = new NullMouse();

    public ITouch Touch { get; } = new NullTouch();

    public int GamepadCount => 0;

    public ReadOnlySpan<InputEvent> Events => default;

    public uint HoverWindow => 0;

    public uint FocusedWindow => 0;

    public IGamepad? GetGamepad(int index) => null;

    public void Update()
    {
    }
}
