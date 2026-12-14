using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Shell.Tests;

/// The surface's device facades. They implement the same interfaces as the shell's, so anything
/// written against IMouse works unchanged when handed one of these; what changes is that they are
/// transformed and gated.
public class InputSurfaceTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    private static InputSurface Surface(IInputManager raw, uint window = 1)
    {
        ContentFit fit = new ContentFit(new Rectangle(0, 0, 200, 100), new Float2(400, 200),
            FitMode.Stretch);
        return new InputSurface(raw, window, fit);
    }

    /// The mouse is gated on hover OR capture, so a drag off the rectangle keeps reporting.
    [Fact]
    public void TheMouseIsGatedOnHoverOrCapture()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        raw.MouseDevice.WheelY = 3.0f;
        raw.MouseDevice.Press(MouseButton.Left);

        // Nothing applied yet, so no gate: everything reads as inactive.
        Assert.False(surface.MouseActive);
        Assert.False(surface.Mouse.IsButtonDown(MouseButton.Left));
        Assert.True(Near(surface.Mouse.ScrollY, 0.0f), "the wheel does not leak through");

        surface.ApplyGate(true, false, false, new Float2(10, 20), new Float2(1, 2));
        Assert.True(surface.Mouse.IsButtonDown(MouseButton.Left));
        Assert.True(surface.Mouse.IsButtonPressed(MouseButton.Left));
        Assert.True(Near(surface.Mouse.ScrollY, 3.0f));

        // Captured but not hovered is still active: that is a drag in progress.
        surface.ApplyGate(false, false, true, new Float2(10, 20), new Float2(1, 2));
        Assert.True(surface.MouseActive);
        Assert.True(surface.Mouse.IsButtonDown(MouseButton.Left));
    }

    /// Position and delta come from the gate, already in content space.
    [Fact]
    public void TheMouseReportsContentSpace()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 25;
        surface.ApplyGate(true, false, false, new Float2(100, 50), new Float2(4, 8));

        Assert.True(Near(surface.Mouse.X, 100.0f), "content, not the raw window position");
        Assert.True(Near(surface.Mouse.Y, 50.0f));
        Assert.True(Near(surface.Mouse.DeltaX, 4.0f));
        Assert.True(Near(surface.Mouse.DeltaY, 8.0f));
    }

    /// The global position is desktop space and surface independent, so it passes through
    /// untransformed and UNGATED: multi window drag maths depends on it staying valid even while
    /// the surface is not hovered.
    [Fact]
    public void TheGlobalPositionPassesStraightThrough()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        raw.MouseDevice.GlobalPosX = 1234;
        raw.MouseDevice.GlobalPosY = 567;

        Assert.False(surface.MouseActive);
        Assert.True(Near(surface.Mouse.GlobalX, 1234.0f), "still readable while inactive");
        Assert.True(Near(surface.Mouse.GlobalY, 567.0f));
    }

    /// Cursor and capture control act on the REAL device: a surface asking for a resize cursor
    /// means it, gate or no gate.
    [Fact]
    public void CursorControlReachesTheRealDevice()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        surface.Mouse.SetCursor(CursorType.ResizeEW);
        Assert.Equal(CursorType.ResizeEW, raw.MouseDevice.LastCursor);

        surface.Mouse.SetCursorVisible(false);
        Assert.False(raw.MouseDevice.Visible);
        Assert.False(surface.Mouse.CursorVisible);

        surface.Mouse.SetRelativeMode(true);
        Assert.True(raw.MouseDevice.Relative);
        Assert.True(surface.Mouse.RelativeMode);

        surface.Mouse.SetGlobalCapture(true);
        Assert.True(raw.MouseDevice.GlobalCapture);
    }

    /// The keyboard is gated on FOCUS, not hover, so two viewports cannot both act on one
    /// keystroke.
    [Fact]
    public void TheKeyboardIsGatedOnFocus()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        _ = raw.KeyboardDevice.DownKeys.Add(KeyCode.W);
        _ = raw.KeyboardDevice.PressedKeys.Add(KeyCode.W);
        raw.KeyboardDevice.Mods = KeyModifiers.LeftShift;

        // Hovered but NOT focused: the keyboard stays shut.
        surface.ApplyGate(true, false, false, Float2.Zero, Float2.Zero);
        Assert.False(surface.Keyboard.IsKeyDown(KeyCode.W));
        Assert.False(surface.Keyboard.IsKeyPressed(KeyCode.W));
        Assert.Equal(KeyModifiers.None, surface.Keyboard.Modifiers);

        surface.ApplyGate(true, true, false, Float2.Zero, Float2.Zero);
        Assert.True(surface.Keyboard.IsKeyDown(KeyCode.W));
        Assert.True(surface.Keyboard.IsKeyPressed(KeyCode.W));
        Assert.Equal(KeyModifiers.LeftShift, surface.Keyboard.Modifiers);
    }

    /// The gamepad is gated on focus too, but rumble is not: asking an unfocused pad to stop has
    /// to work.
    [Fact]
    public void TheGamepadIsGatedButRumbleIsNot()
    {
        FakeInputManager raw = new FakeInputManager();
        FakeGamepad pad = new FakeGamepad { DeviceIndex = 0 };
        _ = pad.DownButtons.Add(GamepadButton.South);
        pad.Axes[(int)GamepadAxis.LeftX] = 0.75f;
        raw.Gamepads.Add(pad);

        InputSurface surface = Surface(raw);

        surface.ApplyGate(true, false, false, Float2.Zero, Float2.Zero);
        IGamepad? gamepad = surface.Gamepad(0);
        Assert.NotNull(gamepad);
        Assert.False(gamepad.IsButtonDown(GamepadButton.South), "unfocused, so the pad is quiet");
        Assert.True(Near(gamepad.Axis(GamepadAxis.LeftX), 0.0f));

        // Identity still reads through, so a UI can list pads without focusing them.
        Assert.True(gamepad.Connected);
        Assert.Equal("Fake Pad", gamepad.Name);
        Assert.Equal(0, gamepad.Index);

        // Rumble is not gated.
        gamepad.SetRumble(0.5f, 0.25f, 100);
        Assert.True(Near(pad.LastRumbleLow, 0.5f), "rumble reached the device while unfocused");
        Assert.Equal(100u, pad.LastRumbleMs);

        surface.ApplyGate(true, true, false, Float2.Zero, Float2.Zero);
        Assert.True(gamepad.IsButtonDown(GamepadButton.South));
        Assert.True(Near(gamepad.Axis(GamepadAxis.LeftX), 0.75f));
    }

    /// An index with no device behind it answers safely rather than trapping.
    [Fact]
    public void AnAbsentGamepadIsHarmless()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);
        surface.ApplyGate(true, true, false, Float2.Zero, Float2.Zero);

        IGamepad? gamepad = surface.Gamepad(0);
        Assert.NotNull(gamepad);
        Assert.False(gamepad.Connected);
        Assert.False(gamepad.IsButtonDown(GamepadButton.South));
        Assert.True(Near(gamepad.Axis(GamepadAxis.LeftX), 0.0f));
        gamepad.SetRumble(1.0f, 1.0f, 10); // must not trap

        Assert.Null(surface.Gamepad(-1));
        Assert.Null(surface.Gamepad(InputSurface.MaxGamepads));
    }

    /// Touch points are transformed into normalised content space and FILTERED to those that land
    /// on the surface, so the index a caller iterates is an index among this surface's touches.
    [Fact]
    public void TouchesAreTransformedAndFiltered()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);
        surface.SetWindowSize(new Float2(400, 200));

        // Normalised to the window: 0.25 of 400 is x=100, inside the 200 wide region.
        raw.TouchDevice.Points.Add(new TouchPoint(1, 0.25f, 0.25f, 0.8f));

        // 0.75 of 400 is x=300, outside it.
        raw.TouchDevice.Points.Add(new TouchPoint(2, 0.75f, 0.25f, 1.0f));

        Assert.Equal(1, surface.Touch.TouchCount);
        Assert.True(surface.Touch.HasTouch);

        Assert.True(surface.Touch.GetTouchPoint(0, out TouchPoint point));
        Assert.Equal(1u, point.Id);

        // x=100 of a 200 region showing 400 content is content x=200, normalised 0.5.
        Assert.True(Near(point.X, 0.5f), $"got {point.X}");
        Assert.True(Near(point.Pressure, 0.8f), "pressure passes through");

        // And in the surface's pointer space, content pixels, where its mouse reports.
        Assert.True(Near(point.PointerX, 200.0f), $"got {point.PointerX}");

        Assert.False(surface.Touch.GetTouchPoint(1, out _), "there is no second one here");
        Assert.False(surface.Touch.GetTouchPoint(-1, out _));
    }

    /// A surface that has not been told its window size cannot transform a touch, and says so
    /// rather than dividing by zero.
    [Fact]
    public void TouchWithoutAWindowSizeReportsNothing()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        raw.TouchDevice.Points.Add(new TouchPoint(1, 0.25f, 0.25f, 1.0f));

        Assert.Equal(0, surface.Touch.TouchCount);
        Assert.False(surface.Touch.HasTouch);
        Assert.False(surface.Touch.GetTouchPoint(0, out _));
    }

    /// A surface can be re-targeted at another window, which is what follows a panel undocked
    /// into a floating one.
    [Fact]
    public void ASurfaceCanBeMovedToAnotherWindow()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 2;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();
        Assert.False(surface.Hovered, "it is in window one, the pointer is in window two");

        surface.SetWindow(2);
        router.Update();
        Assert.True(surface.Hovered, "and now it follows");
        Assert.Equal(2u, surface.Window);
    }

    /// Re-fitting changes where the surface is and what it shows, which is what a resized or
    /// scrolled viewport does every frame it changes.
    [Fact]
    public void TheFitCanBeChanged()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw);

        surface.SetRegion(new Rectangle(10, 20, 100, 50));
        Assert.True(Near(surface.Fit.Region.X, 10.0f));
        Assert.True(Near(surface.Fit.Region.Width, 100.0f));

        surface.SetContentSize(new Float2(50, 25));
        Assert.True(Near(surface.Fit.ContentSize.X, 50.0f));

        surface.SetFitMode(FitMode.Letterbox);
        Assert.Equal(FitMode.Letterbox, surface.Fit.Mode);

        surface.SetWindowSize(new Float2(800, 600));
        Assert.True(Near(surface.WindowSize.X, 800.0f));
    }

    /// The editor's Game tab previewing a portrait phone: a landscape game turned three quarters
    /// in a portrait viewport. The router maps the mouse and a finger into the game's frame and
    /// turns a drag's motion with it.
    [Fact]
    public void ATurnedSurfaceReadsTheMouseAndFingersInTheGamesFrame()
    {
        FakeInputManager raw = new FakeInputManager { Hover = 1, Focus = 1 };

        // A 600x800 viewport at (100, 100) of a 1920x1080 window, showing an 800x600 game turned.
        InputSurface surface = new InputSurface(raw, 1, new ContentFit(
            new Rectangle(100, 100, 600, 800), new Float2(800, 600), FitMode.Stretch,
            ContentRotation.ThreeQuarter));
        surface.SetWindowSize(new Float2(1920, 1080));

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        // Near the viewport's bottom-left is near the game's top-left.
        raw.MouseDevice.PosX = 110;
        raw.MouseDevice.PosY = 890;
        router.Update();
        Assert.Same(surface, router.Hovered);
        Assert.True(Near(surface.Mouse.X, 10.0f) && Near(surface.Mouse.Y, 10.0f),
            $"got ({surface.Mouse.X}, {surface.Mouse.Y})");

        // A drag up the viewport moves right across the game.
        raw.MouseDevice.MoveY = -10;
        router.Update();
        Assert.True(Near(surface.Mouse.DeltaX, 10.0f) && Near(surface.Mouse.DeltaY, 0.0f),
            $"got ({surface.Mouse.DeltaX}, {surface.Mouse.DeltaY})");

        // A finger at the same place is at the game's top-left too, normalized over the game.
        raw.TouchDevice.Points.Add(new TouchPoint(1, 110.0f / 1920.0f, 890.0f / 1080.0f));
        Assert.Equal(1, surface.Touch.TouchCount);
        Assert.True(surface.Touch.GetTouchPoint(0, out TouchPoint mapped));
        Assert.True(Near(mapped.PointerX, 10.0f, 0.1f) && Near(mapped.PointerY, 10.0f, 0.1f),
            $"got ({mapped.PointerX}, {mapped.PointerY})");
        Assert.True(Near(mapped.X, 10.0f / 800.0f, 0.001f)
            && Near(mapped.Y, 10.0f / 600.0f, 0.001f));
    }

    /// A surface's mouse steps are the raw mouse's in its content space, and only its own: a move
    /// or a press outside it, or in another window, is left out; a release is kept, at the last
    /// place inside, since the press it ends was the surface's.
    [Fact]
    public void ASurfacesMouseStepsAreItsOwnInItsContentSpace()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = new InputSurface(raw, 1, new ContentFit(
            new Rectangle(100, 100, 800, 600), new Float2(800, 600), FitMode.Stretch));
        List<MouseStep> steps = raw.MouseDevice.StepList;

        // Not over the surface: nothing of the frame is its.
        steps.Add(new MouseStep(MouseStepKind.Down, MouseButton.Left, new Float2(500, 400),
            KeyModifiers.None, 1));
        surface.ApplyGate(false, false, false, new Float2(0, 0), new Float2(0, 0));
        Assert.Equal(0, surface.Mouse.Steps.Length);

        steps.Clear();
        // Outside: not its press.
        steps.Add(new MouseStep(MouseStepKind.Down, MouseButton.Left, new Float2(40, 40),
            KeyModifiers.None, 1));
        // In: content (50, 20).
        steps.Add(new MouseStep(MouseStepKind.Move, MouseButton.Left, new Float2(150, 120),
            KeyModifiers.None, 1));
        steps.Add(new MouseStep(MouseStepKind.Down, MouseButton.Left, new Float2(150, 120),
            KeyModifiers.None, 1));
        // Out again: left out.
        steps.Add(new MouseStep(MouseStepKind.Move, MouseButton.Left, new Float2(40, 40),
            KeyModifiers.None, 1));
        // Its release, at the last place in.
        steps.Add(new MouseStep(MouseStepKind.Up, MouseButton.Left, new Float2(40, 40),
            KeyModifiers.None, 1));
        // Another window's press.
        steps.Add(new MouseStep(MouseStepKind.Down, MouseButton.Left, new Float2(150, 120),
            KeyModifiers.None, 2));
        surface.ApplyGate(true, false, false, new Float2(50, 20), new Float2(0, 0));
        ReadOnlySpan<MouseStep> mapped = surface.Mouse.Steps;
        Assert.Equal(3, mapped.Length);
        Assert.Equal(MouseStepKind.Move, mapped[0].Kind);
        Assert.Equal(MouseStepKind.Down, mapped[1].Kind);
        Assert.Equal(MouseStepKind.Up, mapped[2].Kind);
        foreach (MouseStep step in mapped)
        {
            Assert.True(Near(step.At.X, 50.0f) && Near(step.At.Y, 20.0f));
        }
    }
}
