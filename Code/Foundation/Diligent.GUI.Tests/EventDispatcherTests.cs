using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// EventDispatcher: hover enter/leave, click, focus (click and programmatic), key and text routing
/// to the focus node, and interaction-ref cleanup. Input is injected as abstract events (the shell
/// bridge's job), hit-tested via the tree's OverFind.
///
/// ALL SIXTEEN CASES OF THE BEEF SUITE.
public class EventDispatcherTests
{
    [Fact]
    public void HoverEnterLeaveTracksTheNodeUnderTheCursor()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node child = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f, root);
        EventDispatcher d = root.EventDispatcher;

        int enter = 0;
        int leave = 0;
        _ = child.AddEventListener(EventType.MouseEnter, _ => enter++);
        _ = child.AddEventListener(EventType.MouseLeave, _ => leave++);

        // Over child.
        _ = d.InjectMouseMove(new Float2(20.0f, 20.0f));
        Assert.Same(child, d.OverNode);
        Assert.Equal(1, enter);
        Assert.Equal(0, leave);

        // Off child, over root.
        _ = d.InjectMouseMove(new Float2(120.0f, 120.0f));
        Assert.Same(root, d.OverNode);
        Assert.Equal(1, leave);
    }

    [Fact]
    public void PressAndReleaseOnTheSameNodeIsAClickAndFocusesIt()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node child = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f);

        // A widget that takes focus.
        child.TabFocusable = true;
        root.AddChild(child);
        EventDispatcher d = root.EventDispatcher;

        int clicks = 0;
        _ = child.AddEventListener(EventType.MouseClick, _ => clicks++);

        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
        Assert.Same(child, d.FocusNode);
        Assert.True(child.IsFocused);

        // A click on what does not take focus (a backdrop) clears it, still delivering the click;
        // one on a child of a focusable widget focuses that widget.
        Node backdrop = SceneFixtures.NewNode(100.0f, 100.0f, 50.0f, 50.0f, root);
        int backdropClicks = 0;
        _ = backdrop.AddEventListener(EventType.MouseClick, _ => backdropClicks++);
        _ = d.InjectMouseDown(new Float2(120.0f, 120.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(120.0f, 120.0f), MouseButton.Left);
        Assert.Equal(1, backdropClicks);
        Assert.Null(d.FocusNode);
        Node inner = SceneFixtures.NewNode(5.0f, 5.0f, 10.0f, 10.0f, child);
        _ = inner;
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        Assert.Same(child, d.FocusNode);
    }

    [Fact]
    public void APressInANodeThatKeepsTheFocusLeavesItWhereItIs()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node field = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f);
        field.TabFocusable = true;
        root.AddChild(field);
        Node list = SceneFixtures.NewNode(100.0f, 100.0f, 80.0f, 80.0f);

        // A completion list.
        list.KeepsFocus = true;
        root.AddChild(list);
        Node row = SceneFixtures.NewNode(0.0f, 0.0f, 80.0f, 20.0f, list);
        EventDispatcher d = root.EventDispatcher;
        field.RequestFocus();
        Assert.Same(field, d.FocusNode);
        int clicks = 0;
        _ = row.AddEventListener(EventType.MouseClick, _ => clicks++);
        _ = d.InjectMouseDown(new Float2(110.0f, 105.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(110.0f, 105.0f), MouseButton.Left);
        Assert.Equal(1, clicks);

        // Kept.
        Assert.Same(field, d.FocusNode);

        // A focusable widget inside it still takes the focus.
        Node button = SceneFixtures.NewNode(0.0f, 40.0f, 80.0f, 20.0f);
        button.TabFocusable = true;
        list.AddChild(button);
        _ = d.InjectMouseDown(new Float2(110.0f, 145.0f), MouseButton.Left);
        Assert.Same(button, d.FocusNode);
    }

    [Fact]
    public void MouseEventPayloadIsAccessibleByACast()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        EventDispatcher d = root.EventDispatcher;

        Float2 seen = new Float2(-1.0f, -1.0f);
        _ = root.AddEventListener(
            EventType.MouseMove, e => seen = ((MouseEvent)e).Position);

        _ = d.InjectMouseMove(new Float2(33.0f, 44.0f));
        Assert.True(NodeFixtures.Near(seen.X, 33.0f));
        Assert.True(NodeFixtures.Near(seen.Y, 44.0f));
    }

    [Fact]
    public void KeyAndTextRouteToTheFocusNode()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node child = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 50.0f, root);
        EventDispatcher d = root.EventDispatcher;

        int keys = 0;
        int texts = 0;
        string lastText = string.Empty;
        _ = child.AddEventListener(EventType.KeyDown, _ => keys++);
        _ = child.AddEventListener(EventType.TextInput, e =>
        {
            texts++;
            lastText = ((TextInputEvent)e).Text;
        });

        // No focus yet: dropped.
        _ = d.InjectKeyDown(65);
        Assert.Equal(0, keys);

        d.FocusNode = child;
        _ = d.InjectKeyDown(65);
        _ = d.InjectText("hi");
        Assert.Equal(1, keys);
        Assert.Equal(1, texts);
        Assert.Equal("hi", lastText);
    }

    [Fact]
    public void ProgrammaticFocusGainsAndReleases()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node a = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 50.0f, root);
        Node b = SceneFixtures.NewNode(60.0f, 0.0f, 50.0f, 50.0f, root);
        EventDispatcher d = root.EventDispatcher;

        a.RequestFocus();
        Assert.Same(a, d.FocusNode);
        Assert.True(a.IsFocused);

        // Moves focus: a loses, b gains.
        b.RequestFocus();
        Assert.Same(b, d.FocusNode);
        Assert.False(a.IsFocused);
        Assert.True(b.IsFocused);

        b.ReleaseFocus();
        Assert.Null(d.FocusNode);
        Assert.False(b.IsFocused);
    }

    [Fact]
    public void ASubtreeLeavingTheTreeTakesTheHoverPressAndFocusRefsIntoIt()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node panel = SceneFixtures.NewNode(0.0f, 0.0f, 100.0f, 100.0f);
        Node child = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 50.0f, panel);
        Node other = SceneFixtures.NewNode(100.0f, 100.0f, 50.0f, 50.0f);
        root.AddChild(panel);
        root.AddChild(other);
        EventDispatcher d = root.EventDispatcher;

        _ = d.InjectMouseMove(new Float2(10.0f, 10.0f));
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        d.FocusNode = child;
        Assert.Same(child, d.OverNode);
        Assert.Same(child, d.FocusNode);

        // The child goes with its parent.
        root.RemoveChild(panel);

        // What is still under the pointer.
        Assert.Same(root, d.OverNode);
        Assert.False(child.Hovered);
        Assert.Null(d.FocusNode);

        // Told it lost focus while it still lived.
        Assert.False(child.IsFocused);

        // No press to finish.
        _ = d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(120.0f, 120.0f));
        Assert.Same(other, d.OverNode);

        // A node leaving elsewhere leaves the refs alone.
        d.FocusNode = other;
        root.AddChild(panel);
        root.RemoveChild(panel);
        Assert.Same(other, d.OverNode);
        Assert.Same(other, d.FocusNode);
    }

    [Fact]
    public void APopupLeavingTheTreeOrWithItsOwnerIsDroppedAndToldWhy()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node opener = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 20.0f, root);
        Node popup = SceneFixtures.NewNode(0.0f, 20.0f, 50.0f, 80.0f);
        EventDispatcher d = root.EventDispatcher;
        PopupCloseReason why = PopupCloseReason.Code;
        int closes = 0;
        PopupOptions first = new PopupOptions();
        first.OnClosed = reason =>
        {
            closes++;
            why = reason;
        };

        d.OpenPopup(opener, popup, first);

        // The opener's child while open.
        Assert.Same(opener, popup.Parent);
        Assert.True(popup.InTopLayer);
        popup.RemoveFromParent();
        Assert.Equal(0, d.PopupCount);
        Assert.Equal(1, closes);
        Assert.Equal(PopupCloseReason.OwnerRemoved, why);
        Assert.False(popup.InTopLayer);

        PopupOptions second = new PopupOptions();
        second.OnClosed = reason =>
        {
            closes++;
            why = reason;
        };

        d.OpenPopup(opener, popup, second);
        root.RemoveChild(opener);
        Assert.Equal(0, d.PopupCount);
        Assert.Equal(2, closes);
        Assert.Equal(PopupCloseReason.OwnerRemoved, why);
    }

    [Fact]
    public void TabNavigationCyclesThroughTabFocusableNodesInOrder()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node a = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 20.0f);

        // NOT focusable.
        Node skip = SceneFixtures.NewNode(0.0f, 20.0f, 50.0f, 20.0f);
        Node b = SceneFixtures.NewNode(0.0f, 40.0f, 50.0f, 20.0f);
        Node c = SceneFixtures.NewNode(0.0f, 60.0f, 50.0f, 20.0f);
        a.TabFocusable = true;
        b.TabFocusable = true;
        c.TabFocusable = true;
        root.AddChild(a);
        root.AddChild(skip);
        root.AddChild(b);
        root.AddChild(c);
        EventDispatcher d = root.EventDispatcher;

        // Nothing focused: Tab lands on the first stop.
        Assert.True(d.FocusNext());
        Assert.Same(a, d.FocusNode);

        // Tab skips the non-focusable node.
        Assert.True(d.FocusNext());
        Assert.Same(b, d.FocusNode);
        Assert.True(d.FocusNext());
        Assert.Same(c, d.FocusNode);

        // Wraps back to the first.
        Assert.True(d.FocusNext());
        Assert.Same(a, d.FocusNode);

        // Shift+Tab goes backwards (wraps to the last).
        Assert.True(d.FocusPrevious());
        Assert.Same(c, d.FocusNode);
    }

    [Fact]
    public void TheTabKeyDrivesFocusTraversalShiftTabReverses()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node a = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 20.0f);
        Node b = SceneFixtures.NewNode(0.0f, 40.0f, 50.0f, 20.0f);
        a.TabFocusable = true;
        b.TabFocusable = true;
        root.AddChild(a);
        root.AddChild(b);
        EventDispatcher d = root.EventDispatcher;

        _ = d.InjectKeyDown((uint)KeyCode.Tab);
        Assert.Same(a, d.FocusNode);
        _ = d.InjectKeyDown((uint)KeyCode.Tab);
        Assert.Same(b, d.FocusNode);
        _ = d.InjectKeyDown((uint)KeyCode.Tab, Events.KeyModShift);
        Assert.Same(a, d.FocusNode);
    }

    [Fact]
    public void TabIsConsumedNotRoutedButOtherKeysStillReachTheFocusNode()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node a = SceneFixtures.NewNode(0.0f, 0.0f, 50.0f, 20.0f);
        a.TabFocusable = true;
        root.AddChild(a);
        EventDispatcher d = root.EventDispatcher;

        int tabKeys = 0;
        int otherKeys = 0;
        _ = a.AddEventListener(EventType.KeyDown, e =>
        {
            if (((KeyEvent)e).KeyCode == (uint)KeyCode.Tab)
            {
                tabKeys++;
            }
            else
            {
                otherKeys++;
            }
        });

        // Focuses a, consumed.
        _ = d.InjectKeyDown((uint)KeyCode.Tab);
        Assert.Same(a, d.FocusNode);

        // The widget never saw the Tab.
        Assert.Equal(0, tabKeys);

        // A real key routes through.
        _ = d.InjectKeyDown((uint)KeyCode.Home);
        Assert.Equal(1, otherKeys);
    }

    [Fact]
    public void OnlyTheLeftButtonSynthesizesAClick()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node child = SceneFixtures.NewNode(0.0f, 0.0f, 100.0f, 100.0f, root);
        EventDispatcher d = root.EventDispatcher;

        int clicks = 0;
        int downs = 0;
        _ = child.AddEventListener(EventType.MouseClick, _ => clicks++);
        _ = child.AddEventListener(EventType.MouseDown, _ => downs++);

        // Right-click: down and up are delivered, but no click (no activation).
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Right);
        _ = d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Right);
        Assert.Equal(1, downs);
        Assert.Equal(0, clicks);

        // Left-click activates.
        _ = d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void AMoveCarriesTheModifiersHeldDuringIt()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        uint seen = 0;
        _ = root.AddEventListener(
            EventType.MouseMove, e => seen = ((MouseEvent)e).Modifiers);

        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseMove(new Float2(10.0f, 10.0f), Events.KeyModShift);
        Assert.Equal(Events.KeyModShift, seen);
        _ = d.InjectMouseMove(new Float2(12.0f, 10.0f));
        Assert.Equal(0u, seen);
    }

    [Fact]
    public void ADisabledWidgetOrOneInsideADisabledPanelTakesNoPointerInput()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Node backdrop = SceneFixtures.NewNode(0.0f, 0.0f, 200.0f, 200.0f);
        Node panel = SceneFixtures.NewNode(100.0f, 0.0f, 100.0f, 100.0f);
        Button button = new Button
        {
            Size = new Float2(50.0f, 20.0f),
        };

        Button inner = new Button
        {
            Size = new Float2(50.0f, 20.0f),
        };

        root.AddChild(backdrop);
        root.AddChild(button);
        root.AddChild(panel);
        panel.AddChild(inner);
        int clicks = 0;
        int innerClicks = 0;
        int behind = 0;
        int enters = 0;
        button.SetOnClick(() => clicks++);
        inner.SetOnClick(() => innerClicks++);
        _ = backdrop.AddEventListener(EventType.MouseDown, _ => behind++);
        _ = button.AddEventListener(EventType.MouseEnter, _ => enters++);
        EventDispatcher d = root.EventDispatcher;
        void Click(Float2 at)
        {
            _ = d.InjectMouseMove(at);
            _ = d.InjectMouseDown(at, MouseButton.Left);
            _ = d.InjectMouseUp(at, MouseButton.Left);
        }

        button.Enabled = false;
        Click(new Float2(10.0f, 10.0f));
        Assert.Equal(0, clicks);

        // It still covers what lies behind it, and is still hovered (a tooltip says why it is
        // disabled).
        Assert.Equal(0, behind);
        Assert.Equal(1, enters);
        Assert.Null(d.FocusNode);
        button.Enabled = true;
        Click(new Float2(10.0f, 10.0f));
        Assert.Equal(1, clicks);

        panel.Enabled = false;
        Assert.False(inner.IsTreeEnabled);
        Click(new Float2(110.0f, 10.0f));
        Assert.Equal(0, innerClicks);
        d.FocusNode = inner;

        // Nor by the keyboard.
        Assert.False(d.Activate());
        Assert.Equal(0, innerClicks);
    }

    [Fact]
    public void ACentredPopupSitsInTheRootsMiddleByItsSizeAgainAsTheRootResizes()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);

        // At the root's edge.
        Panel opener = new Panel
        {
            Position = new Float2(350.0f, 10.0f),
            Size = new Float2(40.0f, 20.0f),
        };

        Panel popup = new Panel
        {
            Size = new Float2(100.0f, 60.0f),
        };

        root.AddChild(opener);
        EventDispatcher d = root.EventDispatcher;
        PopupOptions options = new PopupOptions
        {
            Centered = true,

            // Not asked: centred.
            Anchor = opener,
        };

        d.OpenPopup(opener, popup, options);
        _ = root.UpdateLayout();
        Assert.True(
            NodeFixtures.Near(popup.ConvertToRootSpace(new Float2(0.0f, 0.0f)).X, 150.0f));

        Assert.True(
            NodeFixtures.Near(popup.ConvertToRootSpace(new Float2(0.0f, 0.0f)).Y, 120.0f));

        root.Size = new Float2(600.0f, 500.0f);
        _ = root.UpdateLayout();
        Assert.True(
            NodeFixtures.Near(popup.ConvertToRootSpace(new Float2(0.0f, 0.0f)).X, 250.0f));

        Assert.True(
            NodeFixtures.Near(popup.ConvertToRootSpace(new Float2(0.0f, 0.0f)).Y, 220.0f));

        _ = d.ClosePopup(popup);
    }

    /// A handler that removes its node leaves it alive until the dispatch returns. A node owned only
    /// by its parent was freed inside its own handler, and the dispatch went on reading it (an ASan
    /// run reports the read).
    [Fact]
    public void AHandlerRemovingItsNodeLeavesItAliveUntilTheDispatchReturns()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        EventDispatcher d = root.EventDispatcher;
        int removed = 0;
        Node wheeled = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f);
        _ = wheeled.AddEventListener(EventType.MouseWheel, e =>
        {
            removed++;
            e.Target!.RemoveFromParent();
        });

        Node pressed = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f);
        _ = pressed.AddEventListener(EventType.MouseDown, e =>
        {
            removed++;
            e.Target!.RemoveFromParent();
        });

        Node moved = SceneFixtures.NewNode(10.0f, 10.0f, 50.0f, 50.0f);
        _ = moved.AddEventListener(EventType.MouseMove, e =>
        {
            removed++;
            e.Target!.RemoveFromParent();
        });

        Node[] children = [wheeled, pressed, moved];

        root.AddChild(children[0]);
        _ = d.InjectMouseWheel(new Float2(20.0f, 20.0f), new Float2(0.0f, -1.0f));
        root.AddChild(children[1]);
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);
        root.AddChild(children[2]);
        _ = d.InjectMouseMove(new Float2(21.0f, 21.0f));
        Assert.Equal(3, removed);
        Assert.Equal(0, root.ChildCount);
    }
}
