using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The window: a title-bar drag moves it, the grip resizes it (clamped to the minimum), title
/// clicks fall through to the draggable bar, and a press raises it to the front; a move or resize
/// reported when the press lets go, and a title bar handed to a drag source. One asked to fit its
/// height to its content.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class WindowTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    [Fact]
    public void DraggingTheTitleBarMovesTheWindow()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(50.0f, 50.0f),
            TitleBarHeight = 28.0f,
        };

        root.AddChild(win);
        EventDispatcher d = root.EventDispatcher;

        // A press on the title bar (world y about 60, within [50, 78)), then a drag by (40, 30).
        d.InjectMouseDown(new Float2(120.0f, 60.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(160.0f, 90.0f));
        Assert.True(Near(win.Position.X, 90.0f));
        Assert.True(Near(win.Position.Y, 80.0f));

        // On it goes; the deltas add up.
        d.InjectMouseMove(new Float2(170.0f, 90.0f));
        Assert.True(Near(win.Position.X, 100.0f));
        d.InjectMouseUp(new Float2(170.0f, 90.0f), MouseButton.Left);

        // No longer dragging.
        d.InjectMouseMove(new Float2(300.0f, 300.0f));
        Assert.True(Near(win.Position.X, 100.0f));
    }

    [Fact]
    public void TitleClicksFallThroughTheCaptionToTheDraggableBar()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(0.0f, 0.0f),
            Title = "Hello",
        };

        root.AddChild(win);
        EventDispatcher d = root.EventDispatcher;

        // A press over where the caption sits (the title bar's top left) and a drag; the
        // hit-test-transparent Label must let the bar receive it, so the window still moves.
        d.InjectMouseDown(new Float2(20.0f, 12.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(45.0f, 12.0f));
        Assert.True(Near(win.Position.X, 25.0f));
    }

    [Fact]
    public void DraggingTheGripResizesClampedToTheMinimum()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(0.0f, 0.0f),
        };

        win.SetMinSize(new Float2(120.0f, 80.0f));
        root.AddChild(win);
        EventDispatcher d = root.EventDispatcher;

        // The grip is a 14 by 14 square at the bottom right: world about [186, 200) by [136, 150).
        d.InjectMouseDown(new Float2(193.0f, 143.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(243.0f, 193.0f));
        Assert.True(Near(win.Size.X, 250.0f));
        Assert.True(Near(win.Size.Y, 200.0f));

        // Shrunk far past the minimum: it clamps.
        d.InjectMouseMove(new Float2(0.0f, 0.0f));
        Assert.True(Near(win.Size.X, 120.0f));
        Assert.True(Near(win.Size.Y, 80.0f));
    }

    [Fact]
    public void RightToLeftItsTitleBarIsTheMirrorOfLeftToRightItsGripAtTheBottomLeft()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(220.0f, 150.0f),
            TitleBarHeight = 28.0f,
        };

        root.AddChild(win);
        root.UpdateLayout();
        DragHandle bar = win.TitleBar;

        // The title and the close button.
        Assert.Equal(2, bar.ChildCount);

        float width = bar.Size.X;
        Float2[] at = new Float2[2];
        Float2[] size = new Float2[2];
        for (int i = 0; i < 2; i++)
        {
            at[i] = bar.GetChildAt(i)!.Position;
            size[i] = bar.GetChildAt(i)!.Size;
        }

        // The close button kept off the edge.
        Assert.True((at[1].X + size[1].X) < (width - 1.0f));

        // Over the content.
        Node grip = win.GetChildAt(win.ChildCount - 1)!;
        Assert.Equal(Cursor.NwseResize, grip.Cursor);

        win.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        root.UpdateLayout();
        for (int i = 0; i < 2; i++)
        {
            Assert.True(Near(bar.GetChildAt(i)!.Position.X, width - at[i].X - size[i].X));
            Assert.True(Near(bar.GetChildAt(i)!.Size.X, size[i].X));
        }

        // The grip at its bottom left, its cursor the way that corner resizes.
        Assert.True(Near(grip.Position.X, 0.0f));
        Assert.Equal(Cursor.NeswResize, grip.Cursor);
    }

    [Fact]
    public void ContentHostIsPlacedBelowTheTitleBarAndAddable()
    {
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            TitleBarHeight = 30.0f,
        };

        Node host = win.Content;
        Assert.NotNull(host);
        Assert.True(Near(host.Size.X, 200.0f));

        // 150 less 30.
        Assert.True(Near(host.Size.Y, 120.0f));

        UIWidget child = new UIWidget
        {
            Size = new Float2(40.0f, 40.0f),
        };

        host.AddChild(child);
        Assert.Equal(1, host.ChildCount);
    }

    [Fact]
    public void PressingTheTitleRaisesTheWindowToTheFront()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window a = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(0.0f, 0.0f),
        };

        Window b = new Window
        {
            Size = new Float2(200.0f, 150.0f),

            // Separate, so the click hits only a.
            Position = new Float2(300.0f, 0.0f),
        };

        root.AddChild(a);

        // b is on top (the last child).
        root.AddChild(b);
        Assert.Same(b, root.GetChildAt(1));

        EventDispatcher d = root.EventDispatcher;

        // A press on a's title raises it.
        d.InjectMouseDown(new Float2(20.0f, 12.0f), MouseButton.Left);
        Assert.Same(a, root.GetChildAt(1));
        d.InjectMouseUp(new Float2(20.0f, 12.0f), MouseButton.Left);
    }

    [Fact]
    public void TheRightButtonDoesNotDragTheWindow()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(50.0f, 50.0f),
        };

        root.AddChild(win);
        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(120.0f, 60.0f), MouseButton.Right);
        d.InjectMouseMove(new Float2(200.0f, 120.0f));

        // It did not move.
        Assert.True(Near(win.Position.X, 50.0f));
        Assert.True(Near(win.Position.Y, 50.0f));
    }

    [Fact]
    public void TheCloseButtonClosesAWindowPlacedInATreeWhichOpensAgain()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(50.0f, 50.0f),
            TitleBarHeight = 28.0f,
        };

        int closed = 0;
        win.SetOnClose(() => closed++);

        // Placed, as a page's markup or a host does, never opened.
        root.AddChild(win);
        root.UpdateLayout();

        Node? close = null;
        for (Node? bar = win.FirstChild; (bar != null) && (close == null); bar = bar.NextSibling)
        {
            for (int i = 0; i < bar.ChildCount; i++)
            {
                if (bar.GetChildAt(i) is WindowCloseButton)
                {
                    close = bar.GetChildAt(i);
                }
            }
        }

        Assert.NotNull(close);

        Float2 Middle() =>
            close.ConvertToWorldSpace(new Float2(close.Size.X * 0.5f, close.Size.Y * 0.5f));

        Float2 at = Middle();
        EventDispatcher d = root.EventDispatcher;
        d.InjectMouseDown(at, MouseButton.Left);
        d.InjectMouseUp(at, MouseButton.Left);
        Assert.Null(win.Parent);
        Assert.Equal(1, closed);

        // And it opens again where it was asked to.
        win.Open(root);
        Assert.Same(root, win.Parent);
        Assert.True(win.IsOpen);
        root.UpdateLayout();
        d.InjectMouseDown(Middle(), MouseButton.Left);
        d.InjectMouseUp(Middle(), MouseButton.Left);
        Assert.Null(win.Parent);
        Assert.Equal(2, closed);
    }

    [Fact]
    public void OneHeldByItsTreeAloneClosesAndCallsBackNotFreedBeforeItDoes()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        int closed = 0;
        {
            Window made = new Window
            {
                Size = new Float2(200.0f, 150.0f),
            };

            made.SetOnClose(() => closed++);
            root.AddChild(made);
            made.Open(root);
        }

        // The tree holds it alone now, as a script's window.
        Assert.Equal(1, root.ChildCount);
        Window? win = root.GetChildAt(0) as Window;
        Assert.NotNull(win);
        win.Close();
        Assert.Equal(1, closed);
        Assert.Equal(0, root.ChildCount);
    }

    [Fact]
    public void AMoveOrResizeTheUserMadeIsReportedOnceThePressLetsGoAHandedOverTitleBarStartsADragInstead()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),
            Position = new Float2(50.0f, 50.0f),
        };

        root.AddChild(win);
        EventDispatcher d = root.EventDispatcher;
        int arranged = 0;
        win.SetOnUserArranged(() => arranged++);

        d.InjectMouseDown(new Float2(120.0f, 60.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(140.0f, 70.0f));
        d.InjectMouseMove(new Float2(160.0f, 80.0f));

        // Not each move.
        Assert.Equal(0, arranged);
        d.InjectMouseUp(new Float2(160.0f, 80.0f), MouseButton.Left);
        Assert.Equal(1, arranged);

        // A press that moves nothing.
        d.InjectMouseDown(new Float2(160.0f, 80.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(160.0f, 80.0f), MouseButton.Left);
        Assert.Equal(1, arranged);

        Float2 grip = new Float2(win.Position.X + 193.0f, win.Position.Y + 143.0f);
        d.InjectMouseDown(grip, MouseButton.Left);
        d.InjectMouseMove(new Float2(grip.X + 30.0f, grip.Y + 10.0f));
        d.InjectMouseUp(new Float2(grip.X + 30.0f, grip.Y + 10.0f), MouseButton.Left);
        Assert.Equal(2, arranged);
        Assert.True(Near(win.Size.X, 230.0f));

        // Handed over: the title bar moves nothing itself; its drag source's drag starts past the
        // threshold.
        DragHandle bar = win.TitleBar;
        Assert.NotNull(bar);
        bar.DragsItself = false;
        bool started = false;
        bar.SetDragSource(r =>
        {
            r.Payload.Type = "test/window";
            started = true;
            return true;
        });

        Float2 at = new Float2(win.Position.X + 40.0f, win.Position.Y + 10.0f);
        Float2 was = win.Position;
        d.InjectMouseDown(at, MouseButton.Left);
        d.InjectMouseMove(new Float2(at.X + 20.0f, at.Y));
        Assert.True(started);
        Assert.True(d.IsDragging);
        Assert.True(Near(win.Position.X, was.X));
        d.InjectKeyDown((uint)KeyCode.Escape);
        d.InjectMouseUp(new Float2(at.X + 20.0f, at.Y), MouseButton.Left);
        Assert.Equal(2, arranged);
    }

    /// One that fits its height to its content follows the content at each layout, its middle kept.
    [Fact]
    public void OneThatFitsItsHeightToItsContentFollowsItAtEachLayoutItsMiddleKept()
    {
        SceneRoot root = SceneFixtures.NewScene(600.0f, 400.0f);
        Window win = new Window
        {
            Size = new Float2(200.0f, 150.0f),

            // Its middle at y 125.
            Position = new Float2(50.0f, 50.0f),
            TitleBarHeight = 30.0f,
        };

        UIWidget body = new UIWidget
        {
            Size = new Float2(100.0f, 80.0f),
        };

        win.Content.AddChild(body);
        root.AddChild(win);

        root.UpdateLayout();

        // Not asked to fit: as set.
        Assert.True(Near(win.Size.Y, 150.0f));

        win.FitsHeightToContent = true;
        root.UpdateLayout();
        Assert.True(Near(win.Size.X, 200.0f));

        // The title bar and the content.
        Assert.True(Near(win.Size.Y, 110.0f));
        Assert.True(Near(win.Position.Y, 70.0f));
        Assert.True(Near(win.Content.Size.Y, 80.0f));

        // The content grows (a line that wraps, a stage shown): the window grows with it.
        body.Size = new Float2(100.0f, 120.0f);
        root.UpdateLayout();
        Assert.True(Near(win.Size.Y, 150.0f));
        Assert.True(Near(win.Position.Y, 50.0f));
    }
}
