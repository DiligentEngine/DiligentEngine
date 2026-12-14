using Xunit;

namespace Diligent.Shell.Web.Tests;

/// The devices as FOLDS over a frame's events, which is the part of the shell that decides what a
/// game reads. None of it needs a browser: the listeners hand these methods their values, and
/// what is under test is the edge bookkeeping between frames.
public sealed class WebDeviceTests
{
    /// The whole point of a latch: a key pressed and released inside ONE frame reads as both, so
    /// a game polling once a frame cannot miss a fast tap.
    [Fact]
    public void AKeyPressedAndReleasedInOneFrameReadsAsBoth()
    {
        WebKeyboard keyboard = new WebKeyboard();
        keyboard.BeginFrame();
        keyboard.SetKey(KeyCode.W, true);
        keyboard.SetKey(KeyCode.W, false);

        Assert.True(keyboard.IsKeyPressed(KeyCode.W));
        Assert.True(keyboard.IsKeyReleased(KeyCode.W));
        Assert.False(keyboard.IsKeyDown(KeyCode.W));
    }

    [Fact]
    public void AHeldKeyStaysDownAcrossFramesAndItsEdgesClear()
    {
        WebKeyboard keyboard = new WebKeyboard();
        keyboard.BeginFrame();
        keyboard.SetKey(KeyCode.A, true);
        Assert.True(keyboard.IsKeyPressed(KeyCode.A));

        keyboard.BeginFrame();
        Assert.True(keyboard.IsKeyDown(KeyCode.A));
        Assert.False(keyboard.IsKeyPressed(KeyCode.A));
        Assert.False(keyboard.IsKeyReleased(KeyCode.A));
    }

    /// The focus loss path: the browser stops delivering keyup once the page loses focus, so a
    /// key held across an alt-tab would stay down forever without this.
    [Fact]
    public void ReleaseAllLetsEveryHeldKeyGoAndClearsTheModifiers()
    {
        WebKeyboard keyboard = new WebKeyboard();
        keyboard.BeginFrame();
        keyboard.SetKey(KeyCode.LeftShift, true);
        keyboard.SetKey(KeyCode.Q, true);
        keyboard.SetModifiers(KeyModifiers.Shift);

        keyboard.ReleaseAll();

        Assert.False(keyboard.IsKeyDown(KeyCode.LeftShift));
        Assert.False(keyboard.IsKeyDown(KeyCode.Q));
        Assert.Equal(KeyModifiers.None, keyboard.Modifiers);
    }

    /// An out of range code is clamped to index nought rather than reading past the array, which
    /// is what the shell does with a DOM code it does not know.
    [Fact]
    public void AnOutOfRangeKeyDoesNotReachPastTheArray()
    {
        WebKeyboard keyboard = new WebKeyboard();
        keyboard.BeginFrame();
        keyboard.SetKey((KeyCode)9999, true);
        Assert.False(keyboard.IsKeyDown(KeyCode.W));
    }

    /// Motion ACCUMULATES within a frame and the position is the latest: two moves in one frame
    /// give one position and the sum of the deltas, which is what a mouse look reads.
    [Fact]
    public void MotionAccumulatesItsDeltasAndKeepsTheLatestPosition()
    {
        WebMouse mouse = new WebMouse();
        mouse.BeginFrame();
        mouse.OnMotion(10.0f, 20.0f, 3.0f, 4.0f, 0, KeyModifiers.None);
        mouse.OnMotion(12.0f, 24.0f, 2.0f, 4.0f, 0, KeyModifiers.None);

        Assert.Equal(12.0f, mouse.X);
        Assert.Equal(24.0f, mouse.Y);
        Assert.Equal(5.0f, mouse.DeltaX);
        Assert.Equal(8.0f, mouse.DeltaY);
    }

    /// A new frame clears the deltas and the scroll but KEEPS the position, since the pointer did
    /// not move just because a frame ended.
    [Fact]
    public void ANewFrameClearsTheDeltasAndScrollButKeepsThePosition()
    {
        WebMouse mouse = new WebMouse();
        mouse.BeginFrame();
        mouse.OnMotion(10.0f, 20.0f, 3.0f, 4.0f, 0, KeyModifiers.None);
        mouse.OnWheel(1.0f, 2.0f);

        mouse.BeginFrame();

        Assert.Equal(10.0f, mouse.X);
        Assert.Equal(20.0f, mouse.Y);
        Assert.Equal(0.0f, mouse.DeltaX);
        Assert.Equal(0.0f, mouse.DeltaY);
        Assert.Equal(0.0f, mouse.ScrollX);
        Assert.Equal(0.0f, mouse.ScrollY);
    }

    [Fact]
    public void ScrollAccumulatesWithinAFrame()
    {
        WebMouse mouse = new WebMouse();
        mouse.BeginFrame();
        mouse.OnWheel(0.5f, 1.0f);
        mouse.OnWheel(0.25f, 0.5f);

        Assert.Equal(0.75f, mouse.ScrollX);
        Assert.Equal(1.5f, mouse.ScrollY);
    }

    [Fact]
    public void AMouseButtonLatchesItsEdgesAndReleaseAllLetsItGo()
    {
        WebMouse mouse = new WebMouse();
        mouse.BeginFrame();
        mouse.OnButton(MouseButton.Left, true, 0, KeyModifiers.None);
        Assert.True(mouse.IsButtonPressed(MouseButton.Left));
        Assert.True(mouse.IsButtonDown(MouseButton.Left));

        mouse.BeginFrame();
        Assert.True(mouse.IsButtonDown(MouseButton.Left));
        mouse.ReleaseAll();
        Assert.False(mouse.IsButtonDown(MouseButton.Left));
    }

    /// Relative mode reads the lock the BROWSER holds, not the ask: a page may lock the pointer
    /// only from a user action, so asking off browser leaves it unlocked rather than pretending.
    [Fact]
    public void RelativeModeFollowsTheBrowsersLockRatherThanTheAsk()
    {
        WebMouse mouse = new WebMouse();
        mouse.SetRelativeMode(true);
        Assert.False(mouse.RelativeMode);

        mouse.OnLockChanged(true);
        Assert.True(mouse.RelativeMode);

        mouse.OnLockChanged(false);
        Assert.False(mouse.RelativeMode);
    }

    [Fact]
    public void TheCursorVisibilityIsRemembered()
    {
        WebMouse mouse = new WebMouse();
        Assert.True(mouse.CursorVisible);
        mouse.SetCursorVisible(false);
        Assert.False(mouse.CursorVisible);
    }

    /// Fingers are keyed by the browser's identifier, so a second event for one finger UPDATES
    /// it rather than adding another: a touchmove carries every live finger.
    [Fact]
    public void AFingerIsUpdatedByItsIdentifierRatherThanAdded()
    {
        WebTouch touch = new WebTouch();
        touch.Upsert(new TouchPoint(7, 0.1f, 0.2f));
        touch.Upsert(new TouchPoint(7, 0.3f, 0.4f));

        Assert.Equal(1, touch.TouchCount);
        Assert.True(touch.GetTouchPoint(0, out TouchPoint point));
        Assert.Equal(7ul, point.Id);
        Assert.Equal(0.3f, point.X);
        Assert.Equal(0.4f, point.Y);
    }

    [Fact]
    public void FingersComeAndGoIndependently()
    {
        WebTouch touch = new WebTouch();
        touch.Upsert(new TouchPoint(1, 0.1f, 0.1f));
        touch.Upsert(new TouchPoint(2, 0.2f, 0.2f));
        Assert.Equal(2, touch.TouchCount);
        Assert.True(touch.HasTouch);

        touch.Remove(1);
        Assert.Equal(1, touch.TouchCount);
        Assert.True(touch.GetTouchPoint(0, out TouchPoint remaining));
        Assert.Equal(2ul, remaining.Id);

        // Removing one that is not there changes nothing.
        touch.Remove(99);
        Assert.Equal(1, touch.TouchCount);

        touch.Clear();
        Assert.False(touch.HasTouch);
        Assert.False(touch.GetTouchPoint(0, out _));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(5)]
    public void AnIndexOutsideTheLiveFingersAnswersFalse(int index)
    {
        WebTouch touch = new WebTouch();
        Assert.False(touch.GetTouchPoint(index, out TouchPoint point));
        Assert.Equal(default, point);
    }
}
