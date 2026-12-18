using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Input;
using Diligent.Shell;
using Xunit;

namespace Diligent.Engine.Input.Tests;

/// A fitted source maps the fingers as it maps the mouse: in render pixels for the UI, and
/// normalized over the image for the touch regions.
public sealed class FittedTouchTests
{
    [Fact]
    public void AFittedSourceMapsTheFingersAsItMapsTheMouse()
    {
        // A letterboxed 320x180 game in a 1280x1080 window: a finger at the window's centre is the
        // render's centre; one on a bar falls outside the image.
        PointSource inner = new PointSource();
        FittedInputSource fitted = new FittedInputSource(inner)
        {
            Fit = new ContentFit(new Rectangle(0, 0, 1280, 1080), new Float2(320, 180),
                FitMode.Letterbox),
        };
        ITouch? touch = fitted.Touch;
        Assert.NotNull(touch);
        inner.FakeTouch.Points.Add(new TouchPoint(7, 0.5f, 0.5f, 1.0f, 640.0f, 540.0f));
        Assert.Equal(1, touch.TouchCount);
        Assert.True(touch.GetTouchPoint(0, out TouchPoint point));
        Assert.Equal(7ul, point.Id);
        Assert.True(Near(point.PointerX, 160.0f) && Near(point.PointerY, 90.0f),
            "render pixels for the UI");
        Assert.True(Near(point.X, 0.5f) && Near(point.Y, 0.5f),
            "normalized over the image for the regions");
        inner.FakeTouch.Points[0] =
            new TouchPoint(7, 0.5f, 90.0f / 1080.0f, 1.0f, 640.0f, 90.0f);
        Assert.True(touch.GetTouchPoint(0, out point));
        Assert.True(point.Y < 0.0f, "over the bar, outside the image");

        // Pillarboxed (2000x1080 shows 1920 wide at x 40): a finger on the image's left edge is x 0
        // over the image, not its 0.02 over the window.
        fitted.Fit = new ContentFit(new Rectangle(0, 0, 2000, 1080), new Float2(320, 180),
            FitMode.Letterbox);
        inner.FakeTouch.Points[0] =
            new TouchPoint(7, 40.0f / 2000.0f, 0.5f, 1.0f, 40.0f, 540.0f);
        Assert.True(touch.GetTouchPoint(0, out point));
        Assert.True(Near(point.X, 0.0f) && Near(point.PointerX, 0.0f), $"got {point.X}");

        // A source without touch has none to fit.
        FittedInputSource none = new FittedInputSource(new StubSource());
        Assert.Null(none.Touch);
    }

    /// A letterboxed 320x180 game in a 1280x1080 window: the frame's steps are mapped each from its
    /// own place, a bar's outside the image.
    [Fact]
    public void AFittedSourceMapsTheMousesStepsEachFromItsOwnPlace()
    {
        PointSource inner = new PointSource();
        FittedInputSource fitted = new FittedInputSource(inner)
        {
            Fit = new ContentFit(new Rectangle(0, 0, 1280, 1080), new Float2(320, 180),
                FitMode.Letterbox),
        };

        // Where the frame ended: not where the steps were.
        inner.FakeMouse.X = 1280.0f;
        inner.FakeMouse.Y = 1080.0f;
        inner.FakeMouse.StepList.Add(new MouseStep(MouseStepKind.Down, MouseButton.Left,
            new Float2(640.0f, 540.0f)));
        inner.FakeMouse.StepList.Add(new MouseStep(MouseStepKind.Move, MouseButton.Left,
            new Float2(0.0f, 180.0f)));
        ReadOnlySpan<MouseStep> steps = fitted.Mouse!.Steps;
        Assert.Equal(2, steps.Length);
        Assert.Equal(MouseStepKind.Down, steps[0].Kind);
        Assert.True(Near(steps[0].At.X, 160.0f) && Near(steps[0].At.Y, 90.0f));
        Assert.Equal(MouseStepKind.Move, steps[1].Kind);
        Assert.True(Near(steps[1].At.X, 0.0f) && Near(steps[1].At.Y, 0.0f));
    }

    /// A game reads its pointer 0 to 1 over its letterboxed render, and past it over a bar.
    [Fact]
    public void AGamesPointerReadsZeroToOneOverItsLetterboxedRender()
    {
        PointSource inner = new PointSource();
        FittedInputSource fitted = new FittedInputSource(inner)
        {
            Fit = new ContentFit(new Rectangle(0, 0, 1280, 1080), new Float2(320, 180),
                FitMode.Letterbox),
        };
        Assert.True(Near(fitted.PointerArea.X, 320.0f));
        ActionRuntime runtime = new ActionRuntime();
        RunInput input = new RunInput(runtime);

        // Three quarters across the window and the render alike, in the middle.
        inner.FakeMouse.X = 960.0f;
        inner.FakeMouse.Y = 540.0f;
        runtime.Update(fitted, 1.0f / 60.0f);
        Assert.True(input.HasPointer());
        Assert.True(Near(input.Pointer().X, 0.75f) && Near(input.Pointer().Y, 0.5f));

        // In the top bar: above the render.
        inner.FakeMouse.Y = 90.0f;
        runtime.Update(fitted, 1.0f / 60.0f);
        Assert.True(input.Pointer().Y < 0.0f);
    }

    [Fact]
    public void AFittedSourceTurnedWithThePresentReadsTheGamesFrame()
    {
        // A landscape game on a 1080x1920 portrait window, presented turned three quarters (its top
        // on the screen's left), at the window's pixels turned (1920x1080, as the host fits it
        // without a render resolution).
        PointSource inner = new PointSource();
        FittedInputSource fitted = new FittedInputSource(inner)
        {
            Fit = new ContentFit(new Rectangle(0, 0, 1080, 1920), new Float2(1920, 1080),
                FitMode.Stretch, ContentRotation.ThreeQuarter),
        };
        IMouse? mouse = fitted.Mouse;
        Assert.NotNull(mouse);

        // The window's corners are the game's: bottom-left its top-left, top-left its top-right,
        // top-right its bottom-right.
        float[][] corners =
        [
            [0, 1920, 0, 0],
            [0, 0, 1920, 0],
            [1080, 0, 1920, 1080],
            [1080, 1920, 0, 1080],
        ];
        foreach (float[] corner in corners)
        {
            inner.FakeMouse.X = corner[0];
            inner.FakeMouse.Y = corner[1];
            Assert.True(Near(mouse.X, corner[2]) && Near(mouse.Y, corner[3]),
                $"window ({corner[0]}, {corner[1]}) reads ({mouse.X}, {mouse.Y})");
        }

        // A drag turns: up the window is right across the game, right across the window is down it.
        inner.FakeMouse.DeltaX = 0.0f;
        inner.FakeMouse.DeltaY = -10.0f;
        Assert.True(Near(mouse.DeltaX, 10.0f) && Near(mouse.DeltaY, 0.0f));
        inner.FakeMouse.DeltaX = 10.0f;
        inner.FakeMouse.DeltaY = 0.0f;
        Assert.True(Near(mouse.DeltaX, 0.0f) && Near(mouse.DeltaY, 10.0f));

        // A finger near the window's bottom-left is near the game's top-left, in its pixels and
        // normalized over it (where its touch regions are).
        ITouch? touch = fitted.Touch;
        Assert.NotNull(touch);
        inner.FakeTouch.Points.Add(new TouchPoint(0, 100.0f / 1080.0f, 1820.0f / 1920.0f, 1.0f,
            100.0f, 1820.0f));
        Assert.True(touch.GetTouchPoint(0, out TouchPoint point));
        Assert.True(Near(point.PointerX, 100.0f) && Near(point.PointerY, 100.0f));
        Assert.True(Near(point.X, 100.0f / 1920.0f) && Near(point.Y, 100.0f / 1080.0f));

        // A render resolution letterboxed in the turn: 300x180 at scale 6 leaves bars of 60 along
        // the window's top and bottom (the game's sides). A finger in the top bar is past the
        // game's right edge, outside it rather than gone.
        fitted.Fit = new ContentFit(new Rectangle(0, 0, 1080, 1920), new Float2(300, 180),
            FitMode.Letterbox, ContentRotation.ThreeQuarter);
        inner.FakeTouch.Points[0] =
            new TouchPoint(0, 0.5f, 30.0f / 1920.0f, 1.0f, 540.0f, 30.0f);
        Assert.True(touch.GetTouchPoint(0, out point));
        Assert.True(point.X > 1.0f);
        Assert.True(Near(point.Y, 0.5f));
        inner.FakeMouse.X = 540.0f;
        inner.FakeMouse.Y = 960.0f;
        Assert.True(Near(mouse.X, 150.0f) && Near(mouse.Y, 90.0f),
            "the window's centre is the game's");
    }

    /// On a scaled display the pointer arrives in window units and the game draws at the window's
    /// pixels: a window of 800x450 units holding 1200x675 pixels (150%), the game at its pixels.
    /// The pointer at the units' centre is the pixels' centre, and motion scales the same way.
    [Fact]
    public void OnAScaledDisplayThePointersWindowUnitsBecomeTheWindowsPixels()
    {
        PointSource inner = new PointSource();
        FittedInputSource fitted = new FittedInputSource(inner)
        {
            Fit = new ContentFit(new Rectangle(0, 0, 1200, 675), new Float2(1200, 675),
                FitMode.Stretch),
            PixelsPerUnit = new Float2(1.5f, 1.5f),
        };
        IMouse? mouse = fitted.Mouse;
        Assert.NotNull(mouse);
        inner.FakeMouse.X = 400.0f;
        inner.FakeMouse.Y = 225.0f;
        Assert.True(Near(mouse.X, 600.0f) && Near(mouse.Y, 337.5f), $"at {mouse.X}, {mouse.Y}");
        inner.FakeMouse.DeltaX = 10.0f;
        Assert.True(Near(mouse.DeltaX, 15.0f), "motion scales too");
        ITouch? touch = fitted.Touch;
        Assert.NotNull(touch);
        inner.FakeTouch.Points.Add(new TouchPoint(3, 0.25f, 0.5f, 1.0f, 200.0f, 225.0f));
        Assert.True(touch.GetTouchPoint(0, out TouchPoint point));
        Assert.True(Near(point.PointerX, 300.0f), "a finger as the pointer");
        Assert.True(Near(point.X, 0.25f), "normalized over the image as before");
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) < 1e-3f;

    /// Fingers set by the test, as a shell reports them.
    private sealed class PointTouch : ITouch
    {
        public List<TouchPoint> Points { get; } = [];

        public int TouchCount => Points.Count;

        public bool HasTouch => Points.Count != 0;

        public bool GetTouchPoint(int index, out TouchPoint point)
        {
            point = default;
            if ((index < 0) || (index >= Points.Count))
            {
                return false;
            }

            point = Points[index];
            return true;
        }
    }

    /// A mouse set by the test, its position and motion only.
    private sealed class PointMouse : IMouse
    {
        public float X { get; set; }

        public float Y { get; set; }

        public float GlobalX => X;

        public float GlobalY => Y;

        public float DeltaX { get; set; }

        public float DeltaY { get; set; }

        public float ScrollX => 0.0f;

        public float ScrollY => 0.0f;

        public bool RelativeMode => false;

        public bool CursorVisible => true;

        public bool IsButtonDown(MouseButton button) => false;

        public bool IsButtonPressed(MouseButton button) => false;

        public bool IsButtonReleased(MouseButton button) => false;

        /// This frame's, as the test writes them.
        public List<MouseStep> StepList { get; } = [];

        public ReadOnlySpan<MouseStep> Steps => CollectionsMarshal.AsSpan(StepList);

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

    private sealed class PointSource : IInputSourceProvider
    {
        public PointTouch FakeTouch { get; } = new PointTouch();

        public PointMouse FakeMouse { get; } = new PointMouse();

        public IKeyboard? Keyboard => null;

        public IMouse? Mouse => FakeMouse;

        public int GamepadCount => 0;

        public ITouch? Touch => FakeTouch;

        public IGamepad? GetGamepad(int index) => null;

        public Float2 PointerArea => new Float2(0.0f, 0.0f);
    }
}
