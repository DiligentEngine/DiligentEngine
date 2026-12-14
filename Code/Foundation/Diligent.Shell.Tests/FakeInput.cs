using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Shell.Tests;

/// A mouse a test drives directly. Every field is public so a test reads like the state it is
/// describing rather than a sequence of setters.
internal sealed class FakeMouse : IMouse
{
    public float PosX;
    public float PosY;
    public float GlobalPosX;
    public float GlobalPosY;
    public float MoveX;
    public float MoveY;
    public float WheelX;
    public float WheelY;

    public bool[] Down = new bool[5];
    public bool[] Pressed = new bool[5];
    public bool[] Released = new bool[5];

    public bool Relative;

    /// SetRelativeMode calls that changed it.
    public int RelativeChanges;

    public bool Visible = true;
    public CursorType LastCursor = CursorType.Default;
    public bool GlobalCapture;

    public float X => PosX;

    public float Y => PosY;

    public float GlobalX => GlobalPosX;

    public float GlobalY => GlobalPosY;

    public float DeltaX => MoveX;

    public float DeltaY => MoveY;

    public float ScrollX => WheelX;

    public float ScrollY => WheelY;

    public bool IsButtonDown(MouseButton button) => Down[(int)button];

    public bool IsButtonPressed(MouseButton button) => Pressed[(int)button];

    public bool IsButtonReleased(MouseButton button) => Released[(int)button];

    /// This frame's, as the test writes them.
    public List<MouseStep> StepList = new List<MouseStep>();

    public ReadOnlySpan<MouseStep> Steps => CollectionsMarshal.AsSpan(StepList);

    public bool RelativeMode => Relative;

    public void SetRelativeMode(bool enabled)
    {
        if (enabled != Relative)
        {
            RelativeChanges++;
        }

        Relative = enabled;
    }

    public bool CursorVisible => Visible;

    public void SetCursorVisible(bool visible) => Visible = visible;

    public void SetCursor(CursorType cursor) => LastCursor = cursor;

    public void SetGlobalCapture(bool enabled) => GlobalCapture = enabled;

    /// Presses a button: down and pressed this frame.
    public void Press(MouseButton button)
    {
        Down[(int)button] = true;
        Pressed[(int)button] = true;
        Released[(int)button] = false;
    }

    /// Releases a button: up, and released this frame.
    public void Release(MouseButton button)
    {
        Down[(int)button] = false;
        Pressed[(int)button] = false;
        Released[(int)button] = true;
    }

    /// Clears the edges, the way a real frame roll would, leaving the held state.
    public void NextFrame()
    {
        for (int i = 0; i < 5; i++)
        {
            Pressed[i] = false;
            Released[i] = false;
        }

        MoveX = 0;
        MoveY = 0;
        WheelX = 0;
        WheelY = 0;
    }
}

internal sealed class FakeKeyboard : IKeyboard
{
    public HashSet<KeyCode> DownKeys = [];
    public HashSet<KeyCode> PressedKeys = [];
    public HashSet<KeyCode> ReleasedKeys = [];
    public KeyModifiers Mods = KeyModifiers.None;

    public bool IsKeyDown(KeyCode key) => DownKeys.Contains(key);

    public bool IsKeyPressed(KeyCode key) => PressedKeys.Contains(key);

    public bool IsKeyReleased(KeyCode key) => ReleasedKeys.Contains(key);

    public KeyModifiers Modifiers => Mods;
}

internal sealed class FakeGamepad : IGamepad
{
    public int DeviceIndex;
    public string DeviceName = "Fake Pad";
    public bool IsConnected = true;
    public HashSet<GamepadButton> DownButtons = [];
    public float[] Axes = new float[6];

    public float LastRumbleLow;
    public float LastRumbleHigh;
    public uint LastRumbleMs;

    public int Index => DeviceIndex;

    public string Name => DeviceName;

    public bool Connected => IsConnected;

    public bool IsButtonDown(GamepadButton button) => DownButtons.Contains(button);

    public bool IsButtonPressed(GamepadButton button) => DownButtons.Contains(button);

    public bool IsButtonReleased(GamepadButton button) => false;

    public float Axis(GamepadAxis axis) => Axes[(int)axis];

    public void SetRumble(float lowFrequency, float highFrequency, uint durationMs)
    {
        LastRumbleLow = lowFrequency;
        LastRumbleHigh = highFrequency;
        LastRumbleMs = durationMs;
    }
}

internal sealed class FakeTouch : ITouch
{
    public List<TouchPoint> Points = [];

    public int TouchCount => Points.Count;

    public bool HasTouch => Points.Count > 0;

    public bool GetTouchPoint(int index, out TouchPoint point)
    {
        if (index < 0 || index >= Points.Count)
        {
            point = default;
            return false;
        }

        point = Points[index];
        return true;
    }
}

internal sealed class FakeInputManager : IInputManager
{
    public FakeMouse MouseDevice = new FakeMouse();
    public FakeKeyboard KeyboardDevice = new FakeKeyboard();
    public FakeTouch TouchDevice = new FakeTouch();
    public List<FakeGamepad> Gamepads = [];
    public List<InputEvent> EventList = [];

    public uint Hover;
    public uint Focus;
    public int Updates;

    public IKeyboard Keyboard => KeyboardDevice;

    public IMouse Mouse => MouseDevice;

    public ITouch Touch => TouchDevice;

    public int GamepadCount => Gamepads.Count;

    public IGamepad? GetGamepad(int index) =>
        index >= 0 && index < Gamepads.Count ? Gamepads[index] : null;

    public ReadOnlySpan<InputEvent> Events => CollectionsMarshal.AsSpan(EventList);

    public uint HoverWindow => Hover;

    public uint FocusedWindow => Focus;

    public void Update()
    {
        Updates++;
        MouseDevice.NextFrame();
        EventList.Clear();
    }
}
