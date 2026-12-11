using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A widget with a tooltip whose content is a probe, in place of the Tooltip Node makes by default.
internal sealed class TipWidget : UIWidget
{
    public override Node? CreateTooltipContent(string text)
    {
        Probe tip = new Probe("tip")
        {
            Size = new Float2(60.0f, 20.0f),
        };

        return tip;
    }
}

/// What the dispatcher, the scene root and the GUI cluster do beyond the ported tests: bubbling
/// stopped by a handler, tab-index order, a popup's light dismiss, a tooltip's delay, a drag's
/// enter, over, drop and cancel, a bound command following its handlers and the focus, a subtree
/// leaving while pressed and captured, the frame's reasons, the bindings' one flush a frame,
/// commands and keystrokes along the focus path, leaving, entering and inert.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class DispatchTests
{
    [Fact]
    public void AHandledEventBubblesNoFurtherThanItsNode()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget card = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "card");
        UIWidget inner = SceneFixtures.NewWidget(card, 10, 10, 100, 100, "inner");
        RouteTrace trace = new RouteTrace();
        trace.Watch(card, EventType.MouseDown);

        // Its bubble listener takes it.
        _ = inner.AddEventListener(EventType.MouseDown, e => e.Handled = true);
        bool used = root.EventDispatcher.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);

        // Handled: the GUI used it.
        Assert.True(used);

        // Down through the card, never back up to it.
        Assert.True(trace.Is("card capture"));
    }

    [Fact]
    public void TabIndexOrdersTabPositiveFirstLowestFirstNegativeSkipped()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 400.0f);
        UIWidget a = SceneFixtures.NewWidget(root, 0, 0, 40, 20, "a");
        UIWidget b = SceneFixtures.NewWidget(root, 0, 30, 40, 20, "b");
        UIWidget c = SceneFixtures.NewWidget(root, 0, 60, 40, 20, "c");
        UIWidget skipped = SceneFixtures.NewWidget(root, 0, 90, 40, 20, "skipped");
        a.TabFocusable = true;
        b.TabFocusable = true;
        c.TabFocusable = true;
        skipped.TabFocusable = true;
        b.TabIndex = 2;
        c.TabIndex = 1;
        skipped.TabIndex = -1;
        EventDispatcher d = root.EventDispatcher;
        List<Node> stops = [];
        d.TabStops(stops);
        Assert.Equal(3, stops.Count);
        Assert.Same(c, stops[0]);
        Assert.Same(b, stops[1]);
        Assert.Same(a, stops[2]);
        Assert.True(d.FocusNext());
        Assert.Same(c, d.FocusNode);

        // From the first, round to the last.
        Assert.True(d.FocusPrevious());
        Assert.Same(a, d.FocusNode);

        // Never by Tab, though code still focuses it.
        skipped.RequestFocus();
        Assert.Same(skipped, d.FocusNode);
    }

    [Fact]
    public void APressOutsideAnAutoPopupClosesItAndIsConsumedAManualOneStays()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        int rootPresses = 0;
        int rootReleases = 0;
        _ = root.AddEventListener(EventType.MouseDown, e => rootPresses++);
        _ = root.AddEventListener(EventType.MouseUp, e => rootReleases++);
        Probe popup = SceneFixtures.NewProbe(
            null, "popup", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        PopupCloseReason why = PopupCloseReason.Code;
        PopupOptions options = SceneFixtures.At(new Float2(10.0f, 10.0f));
        options.OnClosed = reason => why = reason;
        d.OpenPopup(root, popup, options);
        int popupPresses = 0;
        _ = popup.AddEventListener(EventType.MouseDown, e => popupPresses++);

        // Inside: it stays, and hears the press.
        SceneFixtures.Click(d, new Float2(50.0f, 50.0f));
        Assert.True(d.IsPopupOpen(popup));
        Assert.Equal(1, popupPresses);

        // The press inside bubbled to the root.
        int before = rootPresses;

        // Outside.
        SceneFixtures.Click(d, new Float2(300.0f, 250.0f));
        Assert.False(d.IsPopupOpen(popup));
        Assert.Equal(PopupCloseReason.OutsidePress, why);

        // The press that closed it went no further.
        Assert.Equal(before, rootPresses);

        // Nor its release (the inside click's was the one).
        Assert.Equal(1, rootReleases);

        // A closed popup leaves the tree.
        Assert.Null(popup.Parent);

        Probe dialog = SceneFixtures.NewProbe(
            null, "dialog", new Float2(0.0f, 0.0f), new Float2(100.0f, 100.0f));

        d.OpenPopup(
            root, dialog, SceneFixtures.At(new Float2(10.0f, 10.0f), PopupKind.Manual));

        SceneFixtures.Click(d, new Float2(300.0f, 250.0f));

        // Closed from code only.
        Assert.True(d.IsPopupOpen(dialog));
        Assert.True(d.ClosePopup(dialog));

        // Not open now.
        Assert.False(d.ClosePopup(dialog));
    }

    [Fact]
    public void ATooltipShowsAfterItsDelayAPressHidesItAndTheNextShowsAtOnceWhileWarm()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        TipWidget a = new TipWidget
        {
            Position = new Float2(0.0f, 0.0f),
            Size = new Float2(100.0f, 40.0f),
            Tooltip = "first",
        };

        root.AddChild(a);
        TipWidget b = new TipWidget
        {
            Position = new Float2(200.0f, 0.0f),
            Size = new Float2(100.0f, 40.0f),
            Tooltip = "second",
        };

        root.AddChild(b);
        EventDispatcher d = root.EventDispatcher;
        Assert.True(NodeFixtures.Near(d.TooltipDelay, 0.5f));

        _ = d.InjectMouseMove(new Float2(10.0f, 10.0f));
        d.Tick(0.3f);

        // Not yet: 0.3 of 0.5 seconds.
        Assert.Null(d.ShownTooltip);
        d.Tick(0.3f);
        Assert.NotNull(d.ShownTooltip);
        Assert.IsType<Probe>(d.ShownTooltip);
        Assert.Equal(PopupKind.Hint, d.PopupOptionsAt(0)!.Kind);

        // Over the other while warm: it shows at the next tick.
        _ = d.InjectMouseMove(new Float2(210.0f, 10.0f));
        d.Tick(0.01f);
        Assert.NotNull(d.ShownTooltip);

        // The first one's went.
        Assert.Equal(1, d.PopupCount);

        // A press hides it, and it stays hidden over the same node.
        _ = d.InjectMouseDown(new Float2(210.0f, 10.0f), MouseButton.Left);
        _ = d.InjectMouseUp(new Float2(210.0f, 10.0f), MouseButton.Left);
        Assert.Null(d.ShownTooltip);
        d.Tick(1.0f);
        Assert.Null(d.ShownTooltip);
    }

    [Fact]
    public void ADragEntersGoesOverAndDropsOnItsTargetAndEscapeCancelsOne()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget source = SceneFixtures.NewWidget(root, 0, 0, 100, 40, "source");
        source.DragType = "text";
        source.DragValue = "hello";
        UIWidget target = SceneFixtures.NewWidget(root, 140, 0, 100, 40, "target");
        target.DropTypes = "text";
        List<string> seen = [];
        EventType[] types =
            [EventType.DragEnter, EventType.DragOver, EventType.DragLeave, EventType.Drop];

        foreach (EventType type in types)
        {
            _ = target.AddEventListener(type, e => seen.Add(Events.EventTypeName(e.Type)));
        }

        DropEffect ended = DropEffect.Copy;
        bool cancelled = false;
        int ends = 0;
        source.SetOnDragEnd(result =>
        {
            ended = result.Effect;
            cancelled = result.Cancelled;
            ends++;
        });

        int clicks = 0;
        _ = source.AddEventListener(EventType.MouseClick, e => clicks++);
        EventDispatcher d = root.EventDispatcher;

        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);

        // Within the threshold: still a press.
        _ = d.InjectMouseMove(new Float2(24.0f, 20.0f));
        Assert.False(d.IsDragging);

        // Past it: the source gives a drag.
        _ = d.InjectMouseMove(new Float2(30.0f, 20.0f));
        Assert.True(d.IsDragging);
        Assert.Same(source, d.DragSource);
        Assert.Equal("text", d.DragPayload.Type);

        // No drag-label: its value.
        Assert.Equal("hello", d.DragPayload.Label);
        Assert.True(source.IsDragSource);
        Assert.Null(d.DropTarget);

        // The drag's layer.
        Assert.Equal(1, d.PopupCount);
        _ = d.InjectMouseMove(new Float2(150.0f, 20.0f));
        Assert.Same(target, d.DropTarget);
        Assert.True(target.IsDropTarget);

        // The first the source allows.
        Assert.Equal(DropEffect.Move, d.DropEffect);
        Assert.Equal(Cursor.Move, d.Cursor);
        _ = d.InjectMouseMove(new Float2(155.0f, 20.0f));
        _ = d.InjectMouseUp(new Float2(155.0f, 20.0f), MouseButton.Left);
        Assert.False(d.IsDragging);
        Assert.Equal(5, seen.Count);
        Assert.Equal("dragenter", seen[0]);
        Assert.Equal("dragover", seen[1]);
        Assert.Equal("dragover", seen[2]);
        Assert.Equal("dragover", seen[3]);
        Assert.Equal("drop", seen[4]);
        Assert.Equal(1, ends);
        Assert.Equal(DropEffect.Move, ended);
        Assert.False(cancelled);

        // The press became the drag's.
        Assert.Equal(0, clicks);
        Assert.False(source.IsDragSource);
        Assert.False(target.IsDropTarget);
        Assert.Equal(0, d.PopupCount);

        seen.Clear();
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        _ = d.InjectMouseMove(new Float2(30.0f, 20.0f));
        _ = d.InjectMouseMove(new Float2(150.0f, 20.0f));
        Assert.Same(target, d.DropTarget);
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(d.IsDragging);
        Assert.Equal(2, ends);
        Assert.True(cancelled);
        Assert.Equal(DropEffect.None, ended);

        // The target told the drag left it.
        Assert.Equal("dragleave", seen[^1]);
        Assert.False(target.IsDropTarget);
    }

    [Fact]
    public void ABoundCommandFollowsItsHandlersAndTheFocus()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget editor = SceneFixtures.NewWidget(root, 0, 0, 200, 100, "editor");
        UIWidget inside = SceneFixtures.NewWidget(editor, 10, 10, 40, 20, "inside");
        inside.TabFocusable = true;
        StateProbe probe = new StateProbe();
        root.AddChild(probe);
        probe.Command = "cut";
        Assert.True(probe.HasCommand);
        Assert.Equal("cut", probe.Command);
        EventDispatcher d = root.EventDispatcher;
        d.FocusNode = inside;
        root.Context.Update(SceneFixtures.Frame);

        // No handler on the focus path.
        Assert.False(probe.Available);

        // A handler added: told.
        int cuts = 0;
        uint token = editor.OnCommand("cut", (ref CommandEvent command) => ++cuts);
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(probe.Available);
        Assert.True(probe.RunBoundCommand());
        Assert.Equal(1, cuts);

        // The focus left the editor.
        d.FocusNode = null;
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(probe.Available);
        d.FocusNode = inside;
        root.Context.Update(SceneFixtures.Frame);
        Assert.True(probe.Available);

        // Removed: told too.
        Assert.True(editor.RemoveCommandHandler(token));
        root.Context.Update(SceneFixtures.Frame);
        Assert.False(probe.Available);
        Assert.False(probe.RunBoundCommand());
    }

    [Fact]
    public void ASubtreeLeavingTheTreeTakesThePressAndTheCaptureIntoIt()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget panel = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "panel");
        UIWidget child = SceneFixtures.NewWidget(panel, 10, 10, 50, 50, "child");
        int lost = 0;
        _ = child.AddEventListener(EventType.PointerCaptureLost, e => lost++);
        int clicks = 0;
        _ = root.AddEventListener(EventType.MouseClick, e => clicks++);
        EventDispatcher d = root.EventDispatcher;
        _ = d.InjectMouseMove(new Float2(20.0f, 20.0f));
        _ = d.InjectMouseDown(new Float2(20.0f, 20.0f), MouseButton.Left);
        d.CapturePointer(child);
        Assert.True(child.Pressed && panel.Pressed && child.Hovered);
        root.RemoveChild(panel);
        Assert.False(child.Pressed);
        Assert.False(panel.Pressed);
        Assert.False(child.Hovered);

        // Told while it still lived.
        Assert.Equal(1, lost);
        Assert.Null(d.PointerCapture);

        // The press path went with the node it started at.
        Assert.False(root.Pressed);
        _ = d.InjectMouseUp(new Float2(20.0f, 20.0f), MouseButton.Left);

        // No press left to finish.
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void NeedsFrameSaysWhatAsksForOne()
    {
        SceneRoot root = SceneFixtures.NewScene(100.0f, 100.0f);
        Node child = SceneFixtures.NewNode(10.0f, 10.0f, 20.0f, 20.0f, root);

        // Nothing drawn yet.
        Assert.True(root.NeedsFrame());
        Assert.True(root.LastFrameStats.Reasons.Redraw);
        Assert.True(root.LastFrameStats.Reasons.Layout);
        _ = root.UpdateLayout();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        root.DrawFrame(dc);

        // Idle: it costs nothing.
        Assert.False(root.NeedsFrame());
        Assert.False(root.LastFrameStats.Reasons.Any);

        Property<int> value = new Property<int>(0);
        int seen = -1;
        child.Bind(() => seen = value.Get());

        // A binding runs at once.
        Assert.Equal(0, seen);
        value.Set(1);

        // Then on the GUI's frame.
        Assert.Equal(0, seen);
        Assert.True(root.NeedsFrame());
        Assert.True(root.LastFrameStats.Reasons.Pending);
        Assert.False(root.LastFrameStats.Reasons.Layout);
        root.Context.Update(TimeSpan.Zero);
        Assert.Equal(1, seen);
        Assert.False(root.NeedsFrame());

        child.Size = new Float2(30.0f, 30.0f);
        Assert.True(root.NeedsFrame());
        Assert.True(root.LastFrameStats.Reasons.Layout);
        _ = root.UpdateLayout();
        root.DrawFrame(dc);

        EventDispatcher d = root.EventDispatcher;
        d.PressDirection(NavDirection.Down);
        Assert.True(root.NeedsFrame());
        Assert.True(root.LastFrameStats.Reasons.HeldDirection);
        d.ReleaseDirection(NavDirection.Down);
        _ = root.NeedsFrame();
        Assert.False(root.LastFrameStats.Reasons.HeldDirection);
    }

    [Fact]
    public void TheBindingsRunOnceAFrameHoweverManyChangesReachThem()
    {
        SceneRoot root = SceneFixtures.NewScene();
        Node node = new Node();
        root.AddChild(node);
        Property<int> value = new Property<int>(0);
        int runs = 0;
        node.Bind(() =>
        {
            _ = value.Get();
            runs++;
        });

        Assert.Equal(1, runs);
        value.Set(1);
        value.Set(2);
        value.Set(3);

        // Queued once, not run.
        Assert.Equal(1, runs);
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal(2, runs);
        Assert.Equal(1u, root.Context.LastBindingCount);
        root.Context.Update(SceneFixtures.Frame);
        Assert.Equal(2, runs);
        Assert.Equal(0u, root.Context.LastBindingCount);
    }

    [Fact]
    public void ACommandRunsCaptureDownThenBubbleUpAndABoundKeystrokeRunsItAlongTheFocusPath()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget panel = SceneFixtures.NewWidget(root, 0, 0, 200, 200, "panel");
        UIWidget field = SceneFixtures.NewWidget(panel, 10, 10, 50, 20, "field");
        field.TabFocusable = true;
        List<string> order = [];
        _ = root.OnCommand(
            "save", (ref CommandEvent command) => order.Add("root-capture"), CommandPhase.Capture);

        _ = panel.OnCommand(
            "save", (ref CommandEvent command) => order.Add("panel-capture"),
            CommandPhase.Capture);

        _ = field.OnCommand("save", (ref CommandEvent command) => order.Add("field"));
        _ = panel.OnCommand("save", (ref CommandEvent command) => order.Add("panel"));
        _ = root.OnCommand("save", (ref CommandEvent command) => order.Add("root"));
        EventDispatcher d = root.EventDispatcher;
        d.FocusNode = field;

        Assert.True(root.RunCommand("save"));

        // The field's bubble handler stopped it.
        Assert.Equal(3, order.Count);
        Assert.Equal("root-capture", order[0]);
        Assert.Equal("panel-capture", order[1]);
        Assert.Equal("field", order[2]);
        Assert.True(root.IsCommandAvailable("save"));

        // A keystroke no widget takes goes to the keymap, which runs the command it binds.
        order.Clear();
        Assert.True(root.Context.Keymap.Bind("ctrl-s", "save"));
        Assert.True(d.InjectKeyDown((uint)KeyCode.S, Events.KeyModCtrl));
        Assert.Equal(3, order.Count);

        // One nothing on the focus path handles lets the key go on.
        Assert.True(root.Context.Keymap.Bind("ctrl-o", "open"));
        Assert.False(d.InjectKeyDown((uint)KeyCode.O, Events.KeyModCtrl));

        // Disabled, it does not run.
        order.Clear();
        root.Context.DefineCommand("save").Enabled = false;
        Assert.False(root.RunCommand("save"));
        Assert.Empty(order);
        Assert.False(root.IsCommandAvailable("save"));
    }

    [Fact]
    public void ALeavingNodeIsOutOfInputAtOnceAnEntranceWithNoStylePassEndsAtOnceAndInertLetsGo()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        EventDispatcher d = root.EventDispatcher;
        UIWidget leaving = SceneFixtures.NewWidget(root, 0, 0, 100, 40, "leaving");
        leaving.TabFocusable = true;
        _ = d.InjectMouseMove(new Float2(10.0f, 10.0f));
        leaving.RequestFocus();
        Assert.True(leaving.Hovered && leaving.IsFocused);
        leaving.Leave();
        Assert.True(leaving.IsLeaving);

        // It goes at the next update.
        Assert.Same(root, leaving.Parent);
        Assert.False(leaving.Hovered);
        Assert.Null(d.FocusNode);

        // What leaves takes no focus.
        leaving.RequestFocus();
        Assert.Null(d.FocusNode);
        root.Context.Update(TimeSpan.Zero);
        Assert.Null(leaving.Parent);

        UIWidget arriving = SceneFixtures.NewWidget(root, 0, 0, 100, 40, "arriving");
        int entered = 0;
        _ = arriving.AddEventListener(EventType.Entered, e => entered++);
        arriving.Enter();

        // No style pass: nothing plays an entrance.
        Assert.Equal(1, entered);
        Assert.False(arriving.IsArriving);

        UIWidget screen = SceneFixtures.NewWidget(root, 0, 100, 200, 100, "screen");
        UIWidget button = SceneFixtures.NewWidget(screen, 10, 10, 50, 20, "button");
        button.TabFocusable = true;
        int presses = 0;
        _ = button.AddEventListener(EventType.MouseDown, e => presses++);
        button.RequestFocus();
        Assert.Same(button, d.FocusNode);
        screen.SetInert(true);
        Assert.True(screen.IsInert);

        // It let the focus go.
        Assert.Null(d.FocusNode);
        button.RequestFocus();
        Assert.Null(d.FocusNode);
        _ = d.InjectMouseDown(new Float2(20.0f, 120.0f), MouseButton.Left);
        Assert.Equal(0, presses);
        _ = d.InjectMouseUp(new Float2(20.0f, 120.0f), MouseButton.Left);
        screen.SetInert(false);
        _ = d.InjectMouseDown(new Float2(20.0f, 120.0f), MouseButton.Left);
        Assert.Equal(1, presses);
    }
}
