using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Shell.Tests;

/// The router: hover, focus and capture across a set of surfaces.
///
/// These are the answers that must be EXCLUSIVE, and getting them wrong is what makes two
/// viewports both react to one click.
public class InputRouterTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    /// A surface over a 200x100 region showing 400x200 of content, so the content scale is
    /// exactly two and the arithmetic in the assertions stays readable.
    private static InputSurface Surface(IInputManager raw, uint window, float x, float y)
    {
        ContentFit fit = new ContentFit(new Rectangle(x, y, 200, 100), new Float2(400, 200),
            FitMode.Stretch);
        return new InputSurface(raw, window, fit);
    }

    [Fact]
    public void ThePointerHoversTheSurfaceUnderIt()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface first = Surface(raw, 1, 0, 0);
        InputSurface second = Surface(raw, 1, 300, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(first);
        router.AddSurface(second);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();

        Assert.Same(first, router.Hovered);
        Assert.True(first.Hovered);
        Assert.False(second.Hovered, "exactly one surface is hovered");

        raw.MouseDevice.PosX = 350;
        router.Update();
        Assert.Same(second, router.Hovered);
        Assert.False(first.Hovered);

        // Between them, over neither.
        raw.MouseDevice.PosX = 250;
        router.Update();
        Assert.Null(router.Hovered);
        Assert.True(!first.Hovered && !second.Hovered);
    }

    /// A surface in ANOTHER window is not hovered however well its rectangle lines up. Two
    /// windows both showing a viewport at the same place is ordinary.
    [Fact]
    public void ASurfaceInAnotherWindowIsNotHovered()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface inWindowOne = Surface(raw, 1, 0, 0);
        InputSurface inWindowTwo = Surface(raw, 2, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(inWindowOne);
        router.AddSurface(inWindowTwo);

        raw.Hover = 2;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();

        Assert.Same(inWindowTwo, router.Hovered);
        Assert.False(inWindowOne.Hovered);
    }

    /// Overlapping surfaces: the LAST added wins, which is how a panel drawn on top of another
    /// takes the pointer.
    [Fact]
    public void TheLastAddedSurfaceIsTopmost()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface below = Surface(raw, 1, 0, 0);
        InputSurface above = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(below);
        router.AddSurface(above);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();

        Assert.Same(above, router.Hovered);
        Assert.False(below.Hovered);
    }

    /// A press pins the pointer to the surface it started on, so a drag that leaves the rectangle
    /// keeps reporting there. Without it a camera drag stops the moment the cursor crosses the
    /// viewport edge.
    [Fact]
    public void APressCapturesUntilTheButtonIsReleased()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);
        InputSurface other = Surface(raw, 1, 300, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);
        router.AddSurface(other);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();

        Assert.True(surface.Captured);
        Assert.True(surface.MouseActive);

        // Drag right out of the surface and over the other one.
        raw.MouseDevice.NextFrame();
        raw.MouseDevice.PosX = 350;
        router.Update();

        Assert.True(surface.Captured, "still captured off its own rectangle");
        Assert.True(surface.MouseActive, "so its mouse still reports");
        Assert.False(surface.Hovered, "though it is no longer hovered");
        Assert.False(other.Captured, "and the surface under the pointer did not steal it");

        raw.MouseDevice.NextFrame();
        raw.MouseDevice.Release(MouseButton.Left);
        router.Update();

        Assert.Null(router.Captured);
        Assert.True(surface.Mouse.IsButtonReleased(MouseButton.Left),
            "the frame the capture ends, it reads the release");

        raw.MouseDevice.NextFrame();
        router.Update();
        Assert.False(surface.Captured);
        Assert.False(surface.MouseActive);
    }

    /// A release outside every surface, or over another window, still reaches the surface the
    /// press began on: a reader of button edges (a GUI's drag) would otherwise stay pressed.
    [Fact]
    public void ASurfacePressedOnReadsTheReleaseWhereverThePointerIsLetGo()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 100, 100);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);
        raw.Hover = 1;

        // Pressed inside, dragged out: held, the surface keeps the pointer.
        raw.MouseDevice.PosX = 150;
        raw.MouseDevice.PosY = 150;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(surface.Mouse.IsButtonPressed(MouseButton.Left));

        raw.MouseDevice.NextFrame();
        raw.MouseDevice.PosX = 40;
        raw.MouseDevice.PosY = 40;
        router.Update();
        Assert.True(surface.Mouse.IsButtonDown(MouseButton.Left));

        // Let go outside the surface: it reads the release (the frame the capture ends).
        raw.MouseDevice.NextFrame();
        raw.MouseDevice.Release(MouseButton.Left);
        router.Update();
        Assert.True(surface.Mouse.IsButtonReleased(MouseButton.Left));
        Assert.Null(router.Hovered);

        // The next frame it is just a surface the pointer is not over.
        raw.MouseDevice.NextFrame();
        router.Update();
        Assert.False(surface.Mouse.IsButtonReleased(MouseButton.Left));
        Assert.False(surface.MouseActive);

        // Let go over another window: the same.
        raw.MouseDevice.PosX = 150;
        raw.MouseDevice.PosY = 150;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        raw.MouseDevice.NextFrame();
        raw.Hover = 2;
        router.Update();
        raw.MouseDevice.NextFrame();
        raw.MouseDevice.Release(MouseButton.Left);
        router.Update();
        Assert.True(surface.Mouse.IsButtonReleased(MouseButton.Left));
    }

    /// Only the captured or hovered target gets a delta, so one drag moves one viewport.
    [Fact]
    public void OnlyTheTargetReceivesTheDelta()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface first = Surface(raw, 1, 0, 0);
        InputSurface second = Surface(raw, 1, 300, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(first);
        router.AddSurface(second);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.MoveX = 10;
        raw.MouseDevice.MoveY = 4;
        router.Update();

        // The content is twice the region, so a window delta doubles in content space.
        Assert.True(Near(first.ContentDelta.X, 20.0f), $"got {first.ContentDelta.X}");
        Assert.True(Near(first.ContentDelta.Y, 8.0f));
        Assert.True(Near(second.ContentDelta.X, 0.0f), "the other surface saw no movement");
        Assert.True(Near(second.ContentDelta.Y, 0.0f));
    }

    /// The pointer position is mapped into the surface's own content space.
    [Fact]
    public void ThePointerIsMappedIntoContentSpace()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 100, 50);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;

        // The region's top left, which is the content origin.
        raw.MouseDevice.PosX = 100;
        raw.MouseDevice.PosY = 50;
        router.Update();
        Assert.True(Near(surface.ContentMouse.X, 0.0f), $"got {surface.ContentMouse.X}");
        Assert.True(Near(surface.ContentMouse.Y, 0.0f));

        // The region's centre, which is the centre of the content.
        raw.MouseDevice.PosX = 200;
        raw.MouseDevice.PosY = 100;
        router.Update();
        Assert.True(Near(surface.ContentMouse.X, 200.0f), $"got {surface.ContentMouse.X}");
        Assert.True(Near(surface.ContentMouse.Y, 100.0f));
    }

    /// The last content position is KEPT once the pointer leaves, rather than snapping to the
    /// origin, so anything reading it mid drag does not see a jump.
    [Fact]
    public void TheContentPositionIsHeldWhenThePointerLeaves()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 100;
        raw.MouseDevice.PosY = 50;
        router.Update();
        Float2 held = surface.ContentMouse;
        Assert.True(Near(held.X, 200.0f));

        // Pointer moves to another window entirely.
        raw.Hover = 2;
        router.Update();

        Assert.False(surface.Hovered);
        Assert.True(Near(surface.ContentMouse.X, held.X), "the last position was kept");
        Assert.True(Near(surface.ContentMouse.Y, held.Y));
    }

    [Fact]
    public void FocusFollowsAClickByDefault()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();
        Assert.False(surface.Focused, "hovering alone does not focus");

        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(surface.Focused, "the click did");

        // And focus SURVIVES the pointer leaving, so typing does not stop when the mouse wanders
        // off.
        raw.MouseDevice.NextFrame();
        raw.MouseDevice.Release(MouseButton.Left);
        raw.Hover = 2;
        router.Update();
        Assert.True(surface.Focused, "focus is not lost merely by moving away");
    }

    [Fact]
    public void FocusCanFollowTheHoverInstead()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface first = Surface(raw, 1, 0, 0);
        InputSurface second = Surface(raw, 1, 300, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(first);
        router.AddSurface(second);
        router.SetFocusFollowsHover(true);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.Update();
        Assert.True(first.Focused, "hovering focused it, with no click");

        raw.MouseDevice.PosX = 350;
        router.Update();
        Assert.True(second.Focused);
        Assert.False(first.Focused);

        // Over neither: the last focus is KEPT, so a brief exit does not drop the keyboard.
        raw.MouseDevice.PosX = 250;
        router.Update();
        Assert.True(second.Focused, "focus survives the pointer leaving every surface");
    }

    /// An overlay can swallow the mouse for a frame, so a viewport camera does not also react to
    /// the wheel the overlay is using.
    [Fact]
    public void AnExternalOverlayCanSwallowTheMouse()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        router.SetExternalCapture(true, false);
        router.Update();

        Assert.False(surface.Hovered, "the overlay has the pointer");
        Assert.Null(router.Hovered);

        // A click while the overlay owns the mouse does not capture or focus the surface.
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.False(surface.Captured);
        Assert.False(surface.Focused);
    }

    /// An overlay taking the KEYBOARD drops surface focus, so typing in a text field does not
    /// also drive the viewport.
    [Fact]
    public void AnExternalOverlayCanSwallowTheKeyboard()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(surface.Focused);

        raw.MouseDevice.NextFrame();
        router.SetExternalCapture(false, true);
        router.Update();

        Assert.False(surface.Focused, "the overlay has the keyboard");
        Assert.True(surface.Hovered, "but the pointer still routes normally");
    }

    /// An overlay grabbing the mouse mid drag RELEASES the capture, rather than leaving a surface
    /// pinned to a pointer it can no longer see.
    [Fact]
    public void AnOverlayTakingTheMouseReleasesCapture()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(surface.Captured);

        raw.MouseDevice.NextFrame();
        router.SetExternalCapture(true, false);
        router.Update();
        Assert.False(surface.Captured, "capture let go when the overlay took over");
    }

    /// Removing a surface clears every role it held, so the router never routes to something the
    /// caller is about to drop.
    [Fact]
    public void RemovingASurfaceClearsItsRoles()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface surface = Surface(raw, 1, 0, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(surface);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(surface.Captured && surface.Focused && surface.Hovered);

        router.RemoveSurface(surface);

        Assert.Null(router.Hovered);
        Assert.Null(router.Focused);
        Assert.Null(router.Captured);

        // And a later update does not touch it.
        router.Update();
        Assert.Null(router.Hovered);
    }

    /// Capture is taken by the button that goes down, and a second button pressed during the drag
    /// does not move it.
    [Fact]
    public void ASecondButtonDoesNotMoveTheCapture()
    {
        FakeInputManager raw = new FakeInputManager();
        InputSurface first = Surface(raw, 1, 0, 0);
        InputSurface second = Surface(raw, 1, 300, 0);

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(first);
        router.AddSurface(second);

        raw.Hover = 1;
        raw.MouseDevice.PosX = 50;
        raw.MouseDevice.PosY = 50;
        raw.MouseDevice.Press(MouseButton.Left);
        router.Update();
        Assert.True(first.Captured);

        // Move over the other surface and press a second button while still holding.
        raw.MouseDevice.NextFrame();
        raw.MouseDevice.PosX = 350;
        raw.MouseDevice.Press(MouseButton.Right);
        router.Update();

        Assert.True(first.Captured, "the original capture holds");
        Assert.False(second.Captured);
    }

    /// A router locks the pointer for the surface it is pinned to, while that surface asks, and
    /// only ever undoes a lock it took itself: every open page shares the window's mouse, so one
    /// page must not undo another's lock or a game's mouselook. And a drag from another router's
    /// surface only passes over this one's.
    [Fact]
    public void ARouterLocksThePointerForItsPinnedSurfaceAndUndoesOnlyItsOwnLock()
    {
        FakeInputManager raw = new FakeInputManager { Hover = 1 };

        // Two pages, each its router and its viewport, side by side in one window.
        InputSurface left = Surface(raw, 1, 0, 0);
        InputSurface right = Surface(raw, 1, 300, 0);

        using InputRouter leftRouter = new InputRouter(raw);
        leftRouter.AddSurface(left);
        using InputRouter rightRouter = new InputRouter(raw);
        rightRouter.AddSurface(right);

        FakeMouse mouse = raw.MouseDevice;
        mouse.PosY = 50;

        void Frame(float x)
        {
            mouse.PosX = x;
            leftRouter.Update();
            rightRouter.Update();
            mouse.NextFrame();
        }

        // Asking with no press: nothing.
        left.SetPointerLock(true);
        Frame(50);
        Assert.False(mouse.Relative);
        Assert.Null(leftRouter.PointerLockedBy);

        // Pressed on the left viewport, which asks: locked once, hidden.
        mouse.Press(MouseButton.Right);
        Frame(50);
        Assert.True(mouse.Relative);
        Assert.False(mouse.Visible);
        Assert.Same(left, leftRouter.PointerLockedBy);
        Assert.Equal(1, mouse.RelativeChanges);

        // The drag carries the pointer over the other page: neither router changes it.
        Frame(350);
        Frame(350);
        Assert.True(mouse.Relative);
        Assert.Equal(1, mouse.RelativeChanges);
        Assert.Null(rightRouter.PointerLockedBy);

        // Nor does the other page take the drag passing over it as its own.
        Assert.False(right.Hovered);
        Assert.False(right.MouseActive);
        Assert.False(right.Mouse.IsButtonDown(MouseButton.Right));
        Assert.True(left.Mouse.IsButtonDown(MouseButton.Right));

        // Let go: unlocked, shown; the page under the pointer is hovered again.
        mouse.Release(MouseButton.Right);
        Frame(350);
        Assert.True(right.Hovered);
        Assert.False(mouse.Relative);
        Assert.True(mouse.Visible);
        Assert.Equal(2, mouse.RelativeChanges);

        // A lock it did not take (a game's mouselook) it never undoes.
        mouse.Relative = true;
        Frame(50);
        mouse.Press(MouseButton.Right);
        Frame(350);
        mouse.Release(MouseButton.Right);
        Frame(350);
        Assert.True(mouse.Relative);

        // A surface taken out while it holds the lock takes the lock with it.
        mouse.Relative = false;
        mouse.Press(MouseButton.Right);
        Frame(50);
        Assert.Same(left, leftRouter.PointerLockedBy);
        leftRouter.RemoveSurface(left);
        Assert.False(mouse.Relative);
        Assert.Null(leftRouter.PointerLockedBy);
    }

    /// A game that locked the pointer through its surface's own mouse (mouse look) keeps reading
    /// its movement and its buttons wherever the hidden pointer drifts, past the surface's edge
    /// too; freed, the surface no longer has the mouse out there.
    [Fact]
    public void ASurfaceWhoseGameLockedThePointerKeepsItsMovementWhereverTheHiddenPointerDrifts()
    {
        FakeInputManager raw = new FakeInputManager { Hover = 1 };

        // A game's tab on the left half of an 800 wide window, its content at one to one.
        InputSurface game = new InputSurface(raw, 1, new ContentFit(
            new Rectangle(0, 0, 400, 400), new Float2(400, 400), FitMode.Stretch));

        using InputRouter router = new InputRouter(raw);
        router.AddSurface(game);

        FakeMouse mouse = raw.MouseDevice;

        void Frame(float x, float dx)
        {
            mouse.PosX = x;
            mouse.PosY = 200;
            mouse.MoveX = dx;
            router.Update();
            mouse.NextFrame();
        }

        // The game locks the pointer through its own mouse; the hidden pointer drifts past the
        // tab's right edge, and the game still reads its movement.
        Frame(200, 0);
        game.Mouse.SetRelativeMode(true);
        Assert.True(mouse.Relative);
        Assert.True(game.HoldsRelativeMode);

        Frame(650, 30);
        Assert.True(game.MouseActive);
        Assert.True(Near(game.Mouse.DeltaX, 30.0f), $"{game.Mouse.DeltaX}");

        // Freed: past the edge, the tab no longer has the mouse.
        game.Mouse.SetRelativeMode(false);
        Assert.False(game.HoldsRelativeMode);

        Frame(650, 30);
        Assert.False(game.MouseActive);
        Assert.True(Near(game.Mouse.DeltaX, 0.0f));
    }
}
