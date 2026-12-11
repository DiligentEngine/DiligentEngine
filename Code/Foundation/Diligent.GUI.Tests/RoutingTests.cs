using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Records "node phase" for every listener call on the nodes it watches, capture and bubble.
internal sealed class RouteTrace
{
    public List<string> Calls { get; } = [];

    public void Watch(Node node, EventType type)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            // Capture, then bubble.
            _ = node.AddEventListener(type, e => Calls.Add(
                RoutingTests.Name(node)
                + " "
                + ((e.Phase == EventPhase.Capture)
                    ? "capture"
                    : (e.Phase == EventPhase.Target) ? "target" : "bubble")),
                pass == 0);
        }
    }

    public bool Is(params string[] expected)
    {
        if (Calls.Count != expected.Length)
        {
            return false;
        }

        for (int i = 0; i < expected.Length; i++)
        {
            if (Calls[i] != expected[i])
            {
                return false;
            }
        }

        return true;
    }
}

/// Routing: an input event goes down from the root through the capture listeners, reaches its
/// target, and comes back up, each node's own handler running in the bubble phase and a handled
/// event ending the route after its node; the hover and press paths (every node under the pointer is
/// hovered, every node holding the pressed one is pressed); pointer capture and its loss; a click on
/// the nearest node holding the press and the release; click counts; the fingers; and what the
/// Inject calls tell a host.
///
/// ALL SEVENTEEN CASES OF THE BEEF SUITE.
public class RoutingTests
{
    public static string Name(Node node) => (node is UIWidget widget) ? widget.Id : "root";

    [Fact]
    public void APressGoesDownThroughCaptureReachesItsTargetAndComesBackUp()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        UIWidget inner = SceneFixtures.NewWidget(card, 10, 10, 100, 100, "inner");
        RouteTrace trace = new RouteTrace();
        trace.Watch(card, EventType.MouseDown);
        trace.Watch(inner, EventType.MouseDown);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.True(trace.Is("card capture", "inner target", "inner target", "card bubble"));
        _ = d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);

        // A parent handling the press in capture keeps it from its child (a list taking a drag).
        trace.Calls.Clear();
        _ = card.AddEventListener(EventType.MouseDown, e => e.Handled = true, true);
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.True(trace.Is("card capture"));
    }

    [Fact]
    public void AHandlerRemovingTheNodesAboveItDoesNotBreakTheWalk()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        UIWidget inner = SceneFixtures.NewWidget(card, 10, 10, 100, 100, "inner");
        int cardSaw = 0;
        _ = card.AddEventListener(EventType.MouseDown, _ => cardSaw++);
        _ = inner.AddEventListener(EventType.MouseDown, _ => root.RemoveChild(card));
        _ = root.EventDispatcher.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.Null(card.Parent);

        // It left the tree before the press came back up.
        Assert.Equal(0, cardSaw);
    }

    [Fact]
    public void EveryNodeUnderThePointerIsHoveredAndToldAsItJoinsOrLeaves()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        UIWidget a = SceneFixtures.NewWidget(card, 10, 10, 50, 50, "a");
        UIWidget b = SceneFixtures.NewWidget(card, 100, 10, 50, 50, "b");
        int cardEnters = 0;
        int cardLeaves = 0;
        int aLeaves = 0;
        int bEnters = 0;
        _ = card.AddEventListener(EventType.MouseEnter, _ => cardEnters++);
        _ = card.AddEventListener(EventType.MouseLeave, _ => cardLeaves++);
        _ = a.AddEventListener(EventType.MouseLeave, _ => aLeaves++);
        _ = b.AddEventListener(EventType.MouseEnter, _ => bEnters++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseMove(new Float2(20.0f, 20.0f));
        Assert.True(a.Hovered);

        // :hover holds for the card while a is under the pointer.
        Assert.True(card.Hovered);
        Assert.Equal(1, cardEnters);

        // a to b, inside the card.
        _ = d.InjectMouseMove(new Float2(110.0f, 20.0f));
        Assert.False(a.Hovered);
        Assert.True(b.Hovered);
        Assert.Equal(1, aLeaves);
        Assert.Equal(1, bEnters);

        // Never left.
        Assert.Equal(1, cardEnters);
        Assert.Equal(0, cardLeaves);
        _ = d.InjectMouseMove(new Float2(300.0f, 300.0f));
        Assert.False(card.Hovered);
        Assert.Equal(1, cardLeaves);
        Assert.Same(root, d.OverNode);
    }

    [Fact]
    public void ThePressedNodeAndTheNodesHoldingItArePressedUntilTheRelease()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        UIWidget a = SceneFixtures.NewWidget(card, 10, 10, 50, 50, "a");
        UIWidget other = SceneFixtures.NewWidget(root, 250, 0, 50, 50, "other");
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.True(a.Pressed);
        Assert.True(card.Pressed);
        Assert.False(other.Pressed);
        _ = d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.False(a.Pressed);
        Assert.False(card.Pressed);
    }

    [Fact]
    public void PointerCaptureHoldsTheMovesAndTheReleaseAndIsLostWhenItEnds()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget knob = SceneFixtures.NewWidget(root, 0, 0, 50, 50, "knob");
        UIWidget other = SceneFixtures.NewWidget(root, 200, 0, 50, 50, "other");
        int knobMoves = 0;
        int otherMoves = 0;
        int lost = 0;
        _ = knob.AddEventListener(EventType.MouseMove, _ => knobMoves++);
        _ = other.AddEventListener(EventType.MouseMove, _ => otherMoves++);
        _ = knob.AddEventListener(EventType.PointerCaptureLost, _ => lost++);
        EventDispatcher d = root.EventDispatcher;
        d.CapturePointer(knob);

        // Over the other node.
        _ = d.InjectMouseMove(new Float2(210.0f, 10.0f));
        Assert.Equal(1, knobMoves);
        Assert.Equal(0, otherMoves);

        // Hover still follows the pointer.
        Assert.True(other.Hovered);
        _ = d.InjectMouseUp(new Float2(210.0f, 10.0f), MouseButton.Left);

        // The press ended it.
        Assert.Equal(1, lost);
        Assert.Null(d.PointerCapture);

        d.CapturePointer(knob);

        // Taken by another.
        d.CapturePointer(other);
        Assert.Equal(2, lost);
        int otherLost = 0;
        _ = other.AddEventListener(EventType.PointerCaptureLost, _ => otherLost++);

        // Taken back.
        d.CapturePointer(knob);
        Assert.Equal(1, otherLost);

        // Leaving the tree.
        root.RemoveChild(knob);
        Assert.Equal(3, lost);
        Assert.Null(d.PointerCapture);
    }

    [Fact]
    public void PressesNearInTimeAndPlaceCountUpAPauseOrAMoveStartsAgain()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget target = SceneFixtures.NewWidget(root, 0, 0, 100, 100, "box");
        List<uint> counts = [];
        _ = target.AddEventListener(
            EventType.MouseDown, e => counts.Add(((MouseEvent)e).ClickCount));

        EventDispatcher d = root.EventDispatcher;
        void Press(float x)
        {
            _ = d.InjectMouseDown(new Float2(x, 10.0f), MouseButton.Left);
            _ = d.InjectMouseUp(new Float2(x, 10.0f), MouseButton.Left);
        }

        Press(10.0f);
        Press(12.0f);
        Press(11.0f);

        // A pause.
        d.Tick(1.0f);
        Press(11.0f);

        // Far away.
        Press(60.0f);
        Assert.Equal(5, counts.Count);
        Assert.Equal(1u, counts[0]);
        Assert.Equal(2u, counts[1]);
        Assert.Equal(3u, counts[2]);
        Assert.Equal(1u, counts[3]);
        Assert.Equal(1u, counts[4]);
    }

    [Fact]
    public void TheFirstFingerDrivesThePointerMovesFollowItAndASecondFingerIsIgnored()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget a = SceneFixtures.NewWidget(root, 0, 0, 50, 50, "a");
        UIWidget b = SceneFixtures.NewWidget(root, 100, 0, 50, 50, "b");
        int downs = 0;
        int moves = 0;
        _ = root.AddEventListener(EventType.MouseDown, _ => downs++);
        _ = a.AddEventListener(EventType.MouseMove, _ => moves++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectTouchDown(1, new Float2(10.0f, 10.0f));

        // A second finger.
        Assert.False(d.InjectTouchDown(2, new Float2(110.0f, 10.0f)));
        Assert.False(d.InjectTouchMove(2, new Float2(120.0f, 10.0f)));
        Assert.Equal(1, downs);

        // The press holds the moves for a.
        _ = d.InjectTouchMove(1, new Float2(110.0f, 10.0f));
        Assert.Equal(1, moves);

        // And hover follows the finger.
        Assert.True(b.Hovered);
        Assert.False(d.InjectTouchUp(2, new Float2(120.0f, 10.0f)));
        Assert.True(d.IsTouchActive);
        _ = d.InjectTouchUp(1, new Float2(110.0f, 10.0f));
        Assert.False(d.IsTouchActive);
    }

    [Fact]
    public void EveryFingerDownIsFollowedWhereItWentDownAndWhereItIsUntilItLifts()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        EventDispatcher d = root.EventDispatcher;
        Assert.Empty(d.Fingers);
        _ = d.InjectTouchDown(1, new Float2(10.0f, 10.0f));
        _ = d.InjectTouchDown(2, new Float2(110.0f, 10.0f));
        _ = d.InjectTouchMove(2, new Float2(120.0f, 30.0f));
        Assert.Equal(2, d.Fingers.Count);
        Assert.Equal(2ul, d.Fingers[1].Id);
        Assert.True(NodeFixtures.Near(d.Fingers[1].Start.X, 110.0f));
        Assert.True(NodeFixtures.Near(d.Fingers[1].Now.X, 120.0f));
        Assert.True(NodeFixtures.Near(d.Fingers[1].Now.Y, 30.0f));

        // The first lifting leaves the second followed, and the pointer free.
        _ = d.InjectTouchUp(1, new Float2(10.0f, 10.0f));
        Assert.Single(d.Fingers);
        Assert.Equal(2ul, d.Fingers[0].Id);
        Assert.False(d.IsTouchActive);
        _ = d.InjectTouchUp(2, new Float2(120.0f, 30.0f));
        Assert.Empty(d.Fingers);
    }

    [Fact]
    public void TapsCountAsADoubleTapOverAWiderDistanceThanClicks()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget target = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "box");
        List<uint> counts = [];
        _ = target.AddEventListener(
            EventType.MouseDown, e => counts.Add(((MouseEvent)e).ClickCount));

        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectTouchDown(1, new Float2(50.0f, 50.0f));
        _ = d.InjectTouchUp(1, new Float2(50.0f, 50.0f));

        // 18 apart: a finger's wobble.
        _ = d.InjectTouchDown(2, new Float2(68.0f, 50.0f));
        _ = d.InjectTouchUp(2, new Float2(68.0f, 50.0f));
        d.Tick(1.0f);
        _ = d.InjectMouseDown(new Float2(50.0f, 50.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(50.0f, 50.0f), MouseButton.Left);

        // Too far for a mouse.
        _ = d.InjectMouseDown(new Float2(68.0f, 50.0f), MouseButton.Left);
        Assert.Equal(4, counts.Count);
        Assert.Equal(2u, counts[1]);
        Assert.Equal(1u, counts[3]);
    }

    [Fact]
    public void PointerEventsAndCursorComeFromASheetTheCursorIsTheNearestSetOne()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        card.AddClass("card");

        // Over the card.
        UIWidget glass = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "glass");
        glass.AddClass("glass");
        UIWidget inner = SceneFixtures.NewWidget(card, 10, 10, 50, 50, "inner");
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(".glass { pointer-events: none; } .card { cursor: pointer; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseMove(new Float2(20.0f, 20.0f));

        // Through the glass; the card's cursor, inherited by the inner box.
        Assert.Same(inner, d.OverNode);
        Assert.Equal(Cursor.Pointer, d.Cursor);
        inner.Cursor = Cursor.Text;
        Assert.Equal(Cursor.Text, d.Cursor);
        _ = d.InjectMouseMove(new Float2(300.0f, 300.0f));
        Assert.Equal(Cursor.Default, d.Cursor);

        // While a press holds the pointer, the pressed node's look stays (a drag keeps its cursor).
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(300.0f, 300.0f));
        Assert.Equal(Cursor.Text, d.Cursor);
        _ = d.InjectMouseUp(new Float2(300.0f, 300.0f), MouseButton.Left);
        Assert.Equal(Cursor.Default, d.Cursor);
    }

    [Fact]
    public void KeysBubbleFromTheFocusAScrollerScrollsOnlyWhenItIsFocused()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget page = SceneFixtures.NewWidget(root, 0, 0, 300, 300, "page");
        UIWidget field = SceneFixtures.NewWidget(page, 10, 10, 100, 30, "field");
        field.TabFocusable = true;
        int pageKeys = 0;
        _ = page.AddEventListener(EventType.KeyDown, _ => pageKeys++);
        EventDispatcher d = root.EventDispatcher;
        d.FocusNode = field;

        // Nobody used it.
        Assert.False(d.InjectKeyDown((uint)KeyCode.F5));
        Assert.Equal(1, pageKeys);

        ScrollView scroller = new ScrollView
        {
            Size = new Float2(100.0f, 100.0f),
        };

        root.AddChild(scroller);

        // What it scrolls over.
        UIWidget tall = SceneFixtures.NewWidget(scroller, 0, 0, 10, 400, "tall");
        UIWidget inside = SceneFixtures.NewWidget(scroller, 0, 0, 50, 20, "inside");
        _ = root.UpdateLayout();
        inside.TabFocusable = true;
        d.FocusNode = inside;
        _ = d.InjectKeyDown((uint)KeyCode.PageDown);

        // The key was the widget's to leave.
        Assert.True(NodeFixtures.Near(scroller.ScrollOffset.Y, 0.0f));
        d.FocusNode = scroller;
        Assert.True(d.InjectKeyDown((uint)KeyCode.PageDown));
        Assert.True(scroller.ScrollOffset.Y > 0.0f);
    }

    [Fact]
    public void TheWheelGoesUpFromThePointerAScrollerAtItsEndLeavesItToTheOneAroundIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        ScrollView outer = new ScrollView
        {
            Size = new Float2(200.0f, 200.0f),
        };

        root.AddChild(outer);
        UIWidget outerTall = SceneFixtures.NewWidget(outer, 150, 0, 10, 800, "outer-tall");
        ScrollView inner = new ScrollView
        {
            Size = new Float2(100.0f, 100.0f),
        };

        outer.AddChild(inner);
        UIWidget innerTall = SceneFixtures.NewWidget(inner, 0, 0, 10, 150, "inner-tall");
        _ = root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;
        Assert.True(d.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -10.0f)));
        Assert.True(inner.ScrollOffset.Y > 0.0f);
        Assert.True(NodeFixtures.Near(outer.ScrollOffset.Y, 0.0f));

        // To the inner one's end, and on.
        for (int i = 0; i < 20; ++i)
        {
            _ = d.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -10.0f));
        }

        Assert.True(NodeFixtures.Near(inner.ScrollOffset.Y, inner.ScrollRange.Y));
        Assert.True(outer.ScrollOffset.Y > 0.0f);
    }

    [Fact]
    public void AHandledEventEndsAfterItsNodeTheNodesOwnListenersStillRun()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        Button button = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        card.AddChild(button);
        int buttonClicks = 0;
        int cardClicks = 0;
        button.SetOnClick(() => buttonClicks++);
        _ = button.AddEventListener(EventType.MouseClick, _ => buttonClicks++);
        _ = card.AddEventListener(EventType.MouseClick, _ => cardClicks++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);

        // Its handler and its listener; and the button took the click.
        Assert.Equal(2, buttonClicks);
        Assert.Equal(0, cardClicks);
        _ = d.InjectMouseDown(new Float2(150.0f, 150.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(150.0f, 150.0f), MouseButton.Left);
        Assert.Equal(1, cardClicks);
    }

    [Fact]
    public void AClickGoesToTheNearestNodeHoldingBothThePressAndTheRelease()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget row = SceneFixtures.NewWidget(root, 0, 0, 300, 50, "row");
        UIWidget a = SceneFixtures.NewWidget(row, 0, 0, 50, 50, "a");
        UIWidget b = SceneFixtures.NewWidget(row, 100, 0, 50, 50, "b");
        List<string> clicked = [];
        Node[] watched = [row, a, b];
        foreach (Node node in watched)
        {
            _ = node.AddEventListener(EventType.MouseClick, e =>
            {
                if (e.Phase == EventPhase.Target)
                {
                    clicked.Add(Name(node));
                }
            });
        }

        EventDispatcher d = root.EventDispatcher;

        // On a, released on b.
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(110.0f, 10.0f), MouseButton.Left);
        Assert.Single(clicked);
        Assert.Equal("row", clicked[0]);

        // A button holding a label: a click on the label is the button's.
        Button button = new Button
        {
            Position = new Float2(0.0f, 100.0f),
            Size = new Float2(100.0f, 40.0f),
        };

        root.AddChild(button);
        Label caption = new Label
        {
            Size = new Float2(60.0f, 20.0f),
        };

        button.AddChild(caption);
        int presses = 0;
        button.SetOnClick(() => presses++);
        _ = d.InjectMouseDown(new Float2(10.0f, 105.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(10.0f, 105.0f), MouseButton.Left);
        Assert.Equal(1, presses);
    }

    [Fact]
    public void TheInjectCallsTellAHostWhetherTheGUIUsedTheInput()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);

        // A full-window layout container.
        UIWidget layer = SceneFixtures.NewWidget(root, 0, 0, 400, 400, "layer");
        Button button = new Button
        {
            Position = new Float2(10.0f, 10.0f),
            Size = new Float2(80.0f, 30.0f),
            TabFocusable = true,
        };

        layer.AddChild(button);
        EventDispatcher d = root.EventDispatcher;
        Assert.True(d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left));
        Assert.True(d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left));

        // The game's.
        Assert.False(d.InjectMouseDown(new Float2(300.0f, 300.0f), MouseButton.Left));
        Assert.False(d.InjectMouseUp(new Float2(300.0f, 300.0f), MouseButton.Left));
        Assert.True(d.IsPointerOver(new Float2(20.0f, 20.0f)));
        Assert.False(d.IsPointerOver(new Float2(300.0f, 300.0f)));
        NodeBox backdrop = new NodeBox
        {
            BackgroundColor = new Color(0.0f, 0.0f, 0.0f, 0.5f),
        };

        // A backdrop that paints.
        layer.SetBox(backdrop, false);
        Assert.True(d.IsPointerOver(new Float2(300.0f, 300.0f)));

        d.FocusNode = button;

        // Activated.
        Assert.True(d.InjectKeyDown((uint)KeyCode.Return));
        Assert.False(d.InjectKeyDown((uint)KeyCode.F7));
    }

    [Fact]
    public void ATapIsAPressAReleaseAndAClickMarkedAsTouchWithNoHoverLeftBehind()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Button button = new Button
        {
            Position = new Float2(10.0f, 10.0f),
            Size = new Float2(80.0f, 30.0f),
        };

        root.AddChild(button);
        List<string> seen = [];
        EventType[] kinds = [EventType.MouseDown, EventType.MouseUp, EventType.MouseClick];
        foreach (EventType type in kinds)
        {
            _ = button.AddEventListener(type, e =>
            {
                MouseEvent m = (MouseEvent)e;
                if ((m.Pointer == PointerType.Touch) && (m.PointerId == 7))
                {
                    seen.Add((e.Type == EventType.MouseDown)
                        ? "down"
                        : (e.Type == EventType.MouseUp) ? "up" : "click");
                }
            });
        }

        EventDispatcher d = root.EventDispatcher;
        Assert.True(d.InjectTouchDown(7, new Float2(20.0f, 20.0f)));

        // While the finger is down.
        Assert.True(button.Hovered);
        Assert.True(button.Pressed);
        Assert.True(d.InjectTouchUp(7, new Float2(20.0f, 20.0f)));
        Assert.Equal(3, seen.Count);
        Assert.Equal("down", seen[0]);
        Assert.Equal("up", seen[1]);
        Assert.Equal("click", seen[2]);

        // The finger lifted: nothing under it.
        Assert.False(button.Hovered);
        Assert.Null(d.OverNode);
    }

    [Fact]
    public void CancelPointerEndsAPressWithNoClickAndASliderDropsItsDrag()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        Button button = new Button
        {
            Size = new Float2(80.0f, 30.0f),
        };

        root.AddChild(button);
        int clicks = 0;
        int cancels = 0;
        button.SetOnClick(() => clicks++);
        _ = button.AddEventListener(EventType.PointerCancel, _ => cancels++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectTouchDown(1, new Float2(10.0f, 10.0f));

        // A scroller began panning under the finger.
        d.CancelPointer();
        Assert.Equal(1, cancels);
        Assert.False(button.Pressed);
        _ = d.InjectTouchUp(1, new Float2(10.0f, 10.0f));
        Assert.Equal(0, clicks);

        Slider slider = new Slider
        {
            Position = new Float2(0.0f, 100.0f),
            Size = new Float2(200.0f, 20.0f),
        };

        root.AddChild(slider);
        _ = d.InjectMouseDown(new Float2(100.0f, 110.0f), MouseButton.Left);
        float before = (float)slider.Value;
        d.CancelPointer();
        _ = d.InjectMouseMove(new Float2(190.0f, 110.0f));

        // The drag ended with the press.
        Assert.True(NodeFixtures.Near((float)slider.Value, before));
        _ = d.InjectMouseUp(new Float2(190.0f, 110.0f), MouseButton.Left);
    }
}
