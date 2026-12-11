using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.GUI.ToolkitTests;

/// A 600 by 400 view at the root's top-left, the graph's origin at its top-left at the zoom of 1: A
/// at (0, 0) and B at (300, 0) in view, C at (1200, 800) out of it. Its kinds of node: a Number
/// (Values; out "value": float), a Mix and a Tint (Maths; in "a" and "b": float, out "result"; in
/// "color": color, out "color").
public sealed class GraphViewBed
{
    public GraphViewBed()
    {
        Root = NewRoot(800.0f, 600.0f);
        GraphNodeInfo a = new GraphNodeInfo();
        MakeNode("A", new Float2(0.0f, 0.0f), a);
        A = Graph.AddNode(a);
        GraphNodeInfo b = new GraphNodeInfo();
        MakeNode("B", new Float2(300.0f, 0.0f), b);
        B = Graph.AddNode(b);
        GraphNodeInfo c = new GraphNodeInfo();
        MakeNode("C", new Float2(1200.0f, 800.0f), c);
        C = Graph.AddNode(c);
        GraphNodeInfo number = new GraphNodeInfo
        {
            Title = "Number",
        };

        number.AddPin(new GraphPinInfo("value", GraphPinDirection.Output, "float"));
        GraphNodeInfo mix = new GraphNodeInfo
        {
            Title = "Mix",
        };

        mix.AddPin(new GraphPinInfo("a", GraphPinDirection.Input, "float"));
        mix.AddPin(new GraphPinInfo("b", GraphPinDirection.Input, "float"));
        mix.AddPin(new GraphPinInfo("result", GraphPinDirection.Output, "float"));
        GraphNodeInfo tint = new GraphNodeInfo
        {
            Title = "Tint",
        };

        tint.AddPin(new GraphPinInfo("color", GraphPinDirection.Input, "color"));
        tint.AddPin(new GraphPinInfo("color", GraphPinDirection.Output, "color"));
        Graph.AddNodeType(new GraphNodeType("number", "Number", "Values"), number);
        Graph.AddNodeType(new GraphNodeType("mix", "Mix", "Maths"), mix);
        Graph.AddNodeType(new GraphNodeType("tint", "Tint", "Maths"), tint);
        Graph.TextFormat = Format;
        Graph.SetOnChange(change =>
        {
            GraphChange copy = new GraphChange();
            copy.Set(change);
            Changes.Add(copy);
        });

        D.Clipboard = Clipboard;
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        View.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(600.0f);
            s.Height = LayoutLength.Px(400.0f);
        });

        Root.AddChild(View);
        View.Source = Graph;
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public GraphView View { get; } = new GraphView();

    public GraphSet Graph { get; } = new GraphSet();

    public BlobFormat Format { get; } = new BlobFormat();

    public MemoryClipboard Clipboard { get; } = new MemoryClipboard();

    public List<GraphChange> Changes { get; } = [];

    public GraphId A { get; }

    public GraphId B { get; }

    public GraphId C { get; }

    public int NodeCount => Graph.State.Nodes.Count;

    public EventDispatcher D => Root.EventDispatcher!;

    public int Selected => View.SelectedNodes.Count;

    public int LinkCount => Graph.State.Links.Count;

    /// A node of the kind "mix" (so it copies and pastes) titled `title` at `at`, into `node`.
    public static void MakeNode(string title, Float2 at, GraphNodeInfo node)
    {
        ArgumentNullException.ThrowIfNull(node);

        node.Type = "mix";
        node.Title = title;
        node.Position = at;
        node.AddPin(new GraphPinInfo("in", GraphPinDirection.Input));
        node.AddPin(new GraphPinInfo("out", GraphPinDirection.Output));
    }

    public static bool Has(GraphPinRow? row, string cls) =>
        (row != null) && row.HasClass(cls);

    public static MenuItem? Item(Menu menu, string text) => CurveBed.Item(menu, text);

    public static void Activate(Menu menu, string text)
    {
        MenuItem? item = Item(menu, text);
        Assert.NotNull(item);
        _ = item!.HandleActivate();
    }

    public static int ChildIndex(Node parent, Node child)
    {
        ArgumentNullException.ThrowIfNull(parent);

        for (int i = 0; i < parent.ChildCount; i++)
        {
            if (parent.GetChildAt(i) == child)
            {
                return i;
            }
        }

        return parent.ChildCount;
    }

    public void RightClick(Float2 at)
    {
        _ = D.InjectMouseMove(at);
        _ = D.InjectMouseDown(at, MouseButton.Right);
        _ = D.InjectMouseUp(at, MouseButton.Right);
    }

    public Float2 Middle(GraphId node)
    {
        Rect r = View.NodeRect(node);
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    public Float2 Where(GraphId node) => Graph.GetNode(node)!.Position;

    public void Press(Float2 at, uint modifiers = 0)
    {
        _ = D.InjectMouseMove(at, modifiers);
        _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
    }

    public void Drag(Float2 from, Float2 to, uint modifiers = 0)
    {
        Press(from, modifiers);
        _ = D.InjectMouseMove(
            new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f), modifiers);
        _ = D.InjectMouseMove(to, modifiers);
        _ = D.InjectMouseUp(to, MouseButton.Left, modifiers);
    }

    public void Click(Float2 at, uint modifiers = 0)
    {
        Press(at, modifiers);
        _ = D.InjectMouseUp(at, MouseButton.Left, modifiers);
    }

    /// A later press is not the second of a double.
    public void Pause()
    {
        _ = D.InjectMouseMove(new Float2(790.0f, 590.0f));
        _ = D.InjectMouseDown(new Float2(790.0f, 590.0f), MouseButton.Left);
        _ = D.InjectMouseUp(new Float2(790.0f, 590.0f), MouseButton.Left);
    }

    public GraphId PinOf(GraphId node, string name)
    {
        GraphId inward = Graph.FindPin(node, name, GraphPinDirection.Input);
        return (inward != 0)
            ? inward
            : Graph.FindPin(node, name, GraphPinDirection.Output);
    }

    public Float2 PinAt(GraphId pin)
    {
        Assert.True(View.PinPoint(pin, out Float2 at));
        return at;
    }

    public GraphPinRow? Row(GraphId node, GraphId pin)
    {
        GraphNodeWidget? widget = View.GetNodeWidget(node);
        if (widget == null)
        {
            return null;
        }

        for (int i = 0; i < widget.PinRowCount; i++)
        {
            if (widget.PinRowAt(i).PinId == pin)
            {
                return widget.PinRowAt(i);
            }
        }

        return null;
    }

    public GraphId Add(string title, Float2 at)
    {
        GraphNodeInfo made = new GraphNodeInfo();
        MakeNode(title, at, made);
        GraphId node = Graph.AddNode(made);
        Root.UpdateLayout();
        return node;
    }

    /// Panned so the graph's (-100, -100) is at the view's top-left, not snapping, with a frame
    /// round A and B: from (-20, -40), 480 by 200. The changes so far forgotten.
    public GraphId Framed()
    {
        View.SnapToGrid = false;
        View.Pan = new Float2(-100.0f, -100.0f);
        GraphFrameInfo frame = new GraphFrameInfo
        {
            Title = "Group",
            Position = new Float2(-20.0f, -40.0f),
            Size = new Float2(480.0f, 200.0f),
        };

        GraphId id = Graph.CreateFrame(frame);
        Root.UpdateLayout();
        Changes.Clear();
        return id;
    }

    public GraphFrameInfo? FrameOf(GraphId frame)
    {
        foreach (GraphFrameInfo at in Graph.State.Frames)
        {
            if (at.Id == frame)
            {
                return at;
            }
        }

        return null;
    }
}

/// The graph view: a source's nodes as widgets made while in view and reused as it moves (a node
/// never seen made once to learn its size); a click or a box selecting, Shift or Ctrl adding or
/// taking away; a drag moving the selected nodes as one gesture through the source, on the grid
/// where it snaps, Escape cancelling it; read only moving nothing; a double click the application's;
/// the wheel zooming about the pointer within limits and a middle drag panning; framing every node.
/// Links: dragged from a pin, the source asked of each pin; an input's link end rewired or let go; a
/// node link from just outside a node's edge; a click selecting a link; highlights. Menus and keys:
/// the picker of node kinds; Delete, Escape, Ctrl+C and Ctrl+V; a node's menu duplicating and
/// beginning a node link; a link's deleting. Frames: behind the nodes, moved by their title with
/// what lies inside, resized from their edges, renamed in place, made around the selection from the
/// menu, deleted.
public class GraphViewTests
{
    [Fact]
    public void NodesAreWidgetsMadeWhileInViewReusedAsItPansAndZoomedWithIt()
    {
        GraphViewBed bed = new GraphViewBed();
        Assert.Equal(2, bed.View.MadeNodeCount);
        Assert.NotNull(bed.View.GetNodeWidget(bed.A));
        Assert.NotNull(bed.View.GetNodeWidget(bed.B));
        Assert.Null(bed.View.GetNodeWidget(bed.C));
        Assert.Equal("A", bed.View.GetNodeWidget(bed.A)!.TitleLabel.Text);
        Assert.Equal(2, bed.View.GetNodeWidget(bed.A)!.PinRowCount);

        // C was made once to learn its size, then went back to the pool.
        Assert.Equal(1, bed.View.PooledNodeCount);
        CheckNear(bed.View.NodeSize(bed.C).X, bed.View.NodeSize(bed.A).X);
        CheckNear(bed.View.NodeSize(bed.C).Y, bed.View.NodeSize(bed.A).Y);

        // Panned to C: its widget is one reused, and A's and B's go back to the pool.
        bed.View.Pan = new Float2(1100.0f, 700.0f);
        bed.Root.UpdateLayout();
        Assert.Equal(1, bed.View.MadeNodeCount);
        Assert.NotNull(bed.View.GetNodeWidget(bed.C));
        Assert.Equal("C", bed.View.GetNodeWidget(bed.C)!.TitleLabel.Text);
        Assert.Null(bed.View.GetNodeWidget(bed.A));
        Assert.Equal(3, bed.View.MadeNodeCount + bed.View.PooledNodeCount);
        Rect atC = bed.View.NodeRect(bed.C);
        CheckNear(atC.X, 100.0f);
        CheckNear(atC.Y, 100.0f);

        // Zoomed out, a widget is drawn at the zoom, its rect following.
        bed.View.Pan = new Float2(0.0f, 0.0f);
        bed.View.SetZoom(0.5f);
        bed.Root.UpdateLayout();
        Assert.NotNull(bed.View.GetNodeWidget(bed.B));
        CheckNear(bed.View.GetNodeWidget(bed.B)!.Scale.X, 0.5f);
        CheckNear(bed.View.NodeRect(bed.B).X, 150.0f);
        CheckNear(bed.View.NodeRect(bed.B).Width, bed.View.NodeSize(bed.B).X * 0.5f);

        // A pin is drawn on its node's edge: an input at the start, an output at the end.
        GraphNodeWidget node = bed.View.GetNodeWidget(bed.B)!;
        Assert.True(node.PinPoint(node.PinRowAt(0).PinId, out Float2 inward));
        Assert.True(node.PinPoint(node.PinRowAt(1).PinId, out Float2 outward));
        CheckNear(inward.X, 0.0f);
        CheckNear(outward.X, node.Size.X);
        Assert.True(inward.Y > node.Header.Size.Y);
    }

    [Fact]
    public void RightToLeftTheCanvasStillRunsLeftToRightInputsOnANodesLeftAndOutputsOnItsRight()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        bed.Root.UpdateLayout();
        Assert.True(bed.View.IsRightToLeft);

        // Its nodes at their canvas points, which right to left leaves.
        Assert.True(bed.View.PlacesChildren);
        GraphNodeWidget node = bed.View.GetNodeWidget(bed.A)!;
        GraphPinRow inRow = node.PinRowAt(0);
        GraphPinRow outRow = node.PinRowAt(1);
        Assert.Equal(GraphPinDirection.Input, inRow.PinDirection);
        Assert.False(inRow.IsRightToLeft);

        // The input's row at the node's left, the output's at its right, their pins on those edges.
        Rect nodeAt = node.ScreenBounds;
        CheckNear(inRow.ScreenBounds.X, nodeAt.X, 0.01);
        CheckNear(outRow.ScreenBounds.Right, nodeAt.Right, 0.01);
        Assert.True(node.PinPoint(inRow.PinId, out Float2 inAt));
        Assert.True(node.PinPoint(outRow.PinId, out Float2 outAt));
        CheckNear(inAt.X, 0.0f);
        CheckNear(outAt.X, node.Size.X);

        // A's output to B's input is the short way across, not round the nodes.
        GraphId aOut = bed.PinOf(bed.A, "out");
        GraphId bIn = bed.PinOf(bed.B, "in");

        // The root puts the view at its right.
        float shift = bed.View.ScreenBounds.X;

        Float2 Screen(Float2 at) => new Float2(at.X + shift, at.Y);

        bed.Drag(Screen(bed.PinAt(aOut)), Screen(bed.PinAt(bIn)));
        Assert.Equal(1, bed.LinkCount);
        List<Float2> points = [];
        Assert.True(bed.View.LinkPoints(bed.Graph.State.Links[0], points));
        float left = bed.View.NodeRect(bed.A).Right;
        float right = bed.View.NodeRect(bed.B).X;
        foreach (Float2 p in points)
        {
            Assert.True(p.X >= (left - 0.5f));
            Assert.True(p.X <= (right + 0.5f));
        }
    }

    [Fact]
    public void AClickOrABoxSelectsShiftOrCtrlAddsOrTakesAway()
    {
        GraphViewBed bed = new GraphViewBed();
        int told = 0;
        bed.View.SetOnSelectionChanged(() => told++);
        bed.Click(bed.Middle(bed.A));
        Assert.Equal(1, bed.Selected);
        Assert.True(bed.View.IsNodeSelected(bed.A));
        Assert.True(bed.View.GetNodeWidget(bed.A)!.HasClass("selected"));
        Assert.Equal(1, told);
        bed.Pause();
        bed.Click(new Float2(500.0f, 350.0f));

        // A click on nothing selects nothing.
        Assert.Equal(0, bed.Selected);
        bed.Pause();
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        bed.Click(bed.Middle(bed.B), Events.KeyModShift);
        Assert.Equal(2, bed.Selected);
        bed.Pause();
        bed.Click(bed.Middle(bed.A), Events.KeyModShift);

        // A second press soon after: still a toggle.
        bed.Click(bed.Middle(bed.A), Events.KeyModCtrl);
        Assert.Equal(2, bed.Selected);
        bed.Pause();
        bed.Click(bed.Middle(bed.B), Events.KeyModCtrl);
        Assert.Equal(1, bed.Selected);
        Assert.True(bed.View.IsNodeSelected(bed.A));
        Assert.False(bed.View.GetNodeWidget(bed.B)!.HasClass("selected"));

        // A box from nothing over both; with Shift it adds to what is selected.
        bed.Pause();
        bed.Drag(new Float2(590.0f, 390.0f), new Float2(10.0f, 10.0f));
        Assert.Equal(2, bed.Selected);
        bed.Pause();
        bed.Click(bed.Middle(bed.B));
        Assert.Equal(1, bed.Selected);
        Rect atA = bed.View.NodeRect(bed.A);
        bed.Drag(
            new Float2(atA.Right + 20.0f, 390.0f),
            new Float2(atA.X + 10.0f, atA.Y + 10.0f),
            Events.KeyModShift);
        Assert.Equal(2, bed.Selected);

        // A node the source takes away (an undo) leaves the selection.
        GraphId[] gone = [bed.A];
        Assert.True(bed.Graph.DeleteNodes(gone));
        Assert.Equal(1, bed.Selected);
        Assert.True(bed.View.IsNodeSelected(bed.B));
        bed.View.SetOnSelectionChanged(null);
    }

    [Fact]
    public void ADragMovesTheSelectedNodesAsOneGestureOnTheGridAndEscapeCancelsIt()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        bed.Click(bed.Middle(bed.B), Events.KeyModShift);
        bed.Pause();

        // 37 by 21 on a grid of 16: the pressed node lands at (32, 16), the other keeps its place
        // to it.
        Float2 from = bed.Middle(bed.A);
        bed.Drag(from, new Float2(from.X + 37.0f, from.Y + 21.0f));
        CheckNear(bed.Where(bed.A).X, 32.0f);
        CheckNear(bed.Where(bed.A).Y, 16.0f);
        CheckNear(bed.Where(bed.B).X, 332.0f);
        CheckNear(bed.Where(bed.B).Y, 16.0f);

        // One change for the whole drag.
        Assert.Single(bed.Changes);
        Assert.Equal(2, bed.Selected);
        bed.Graph.Apply(bed.Changes[0], true);
        CheckNear(bed.Where(bed.A).X, 0.0f);

        // Not snapping, it moves as the pointer did (over the zoom).
        bed.Pause();
        bed.View.SnapToGrid = false;
        bed.View.SetZoom(0.5f);
        bed.Root.UpdateLayout();
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        Float2 at = bed.Middle(bed.A);
        bed.Drag(at, new Float2(at.X + 10.0f, at.Y + 5.0f));
        CheckNear(bed.Where(bed.A).X, 20.0f);
        CheckNear(bed.Where(bed.A).Y, 10.0f);

        // Not selected.
        CheckNear(bed.Where(bed.B).X, 300.0f);
        Assert.Equal(2, bed.Changes.Count);

        // Escape mid-drag puts it back, and nothing is told.
        bed.Pause();
        Float2 again = bed.Middle(bed.A);
        bed.Press(again);
        _ = bed.D.InjectMouseMove(new Float2(again.X + 40.0f, again.Y + 40.0f));
        CheckNear(bed.Where(bed.A).X, 100.0f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        CheckNear(bed.Where(bed.A).X, 20.0f);
        _ = bed.D.InjectMouseUp(
            new Float2(again.X + 40.0f, again.Y + 40.0f), MouseButton.Left);
        CheckNear(bed.Where(bed.A).X, 20.0f);
        Assert.Equal(2, bed.Changes.Count);

        // Read only, a drag selects and moves nothing.
        bed.Pause();
        bed.View.IsReadOnly = true;
        Float2 still = bed.Middle(bed.A);
        bed.Drag(still, new Float2(still.X + 50.0f, still.Y));
        CheckNear(bed.Where(bed.A).X, 20.0f);
        Assert.Equal(2, bed.Changes.Count);
        Assert.True(bed.View.IsNodeSelected(bed.A));
    }

    [Fact]
    public void TheWheelZoomsAboutThePointerWithinItsLimitsAMiddleDragPans()
    {
        GraphViewBed bed = new GraphViewBed();
        Float2 at = new Float2(250.0f, 150.0f);
        Float2 under = bed.View.ViewToGraph(at);
        _ = bed.D.InjectMouseMove(at);
        _ = bed.D.InjectMouseWheel(at, new Float2(0.0f, 1.0f));
        CheckNear(bed.View.Zoom, 1.15f);
        CheckNear(bed.View.ViewToGraph(at).X, under.X);
        CheckNear(bed.View.ViewToGraph(at).Y, under.Y);
        for (int i = 0; i < 20; i++)
        {
            _ = bed.D.InjectMouseWheel(at, new Float2(0.0f, 1.0f));
        }

        CheckNear(bed.View.Zoom, bed.View.ZoomMax);
        for (int i = 0; i < 40; i++)
        {
            _ = bed.D.InjectMouseWheel(at, new Float2(0.0f, -1.0f));
        }

        CheckNear(bed.View.Zoom, bed.View.ZoomMin);

        bed.View.SetZoom(0.5f);
        Float2 pan = bed.View.Pan;
        _ = bed.D.InjectMouseDown(at, MouseButton.Middle);
        _ = bed.D.InjectMouseMove(new Float2(at.X + 50.0f, at.Y + 30.0f));
        _ = bed.D.InjectMouseUp(
            new Float2(at.X + 50.0f, at.Y + 30.0f), MouseButton.Middle);
        CheckNear(bed.View.Pan.X, pan.X - 100.0f);
        CheckNear(bed.View.Pan.Y, pan.Y - 60.0f);
        Assert.Empty(bed.Changes);
    }

    [Fact]
    public void ADoubleClickOnANodeIsTheApplicationsFramingFitsTheNodesInView()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId opened = 0;
        bed.View.SetOnNodeDoubleClick(node => opened = node);
        bed.Click(bed.Middle(bed.B));
        bed.Click(bed.Middle(bed.B));
        Assert.Equal(bed.B, opened);
        Assert.Empty(bed.Changes);
        bed.View.SetOnNodeDoubleClick(null);

        bed.View.FrameAll();
        bed.Root.UpdateLayout();
        Rect box = bed.View.ContentBounds;
        GraphId[] all = [bed.A, bed.B, bed.C];
        foreach (GraphId node in all)
        {
            Assert.True(box.Contains(bed.View.NodeRect(node)));
        }

        Assert.Equal(3, bed.View.MadeNodeCount);

        // Asked before it has a size, it frames them once it is laid out.
        GraphView later = new GraphView();
        later.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        later.Source = bed.Graph;
        later.FrameAll();
        bed.Root.AddChild(later);
        bed.Root.UpdateLayout();
        Rect small = later.ContentBounds;
        Assert.True(small.Width > 0.0f);
        foreach (GraphId node in all)
        {
            Assert.True(small.Contains(later.NodeRect(node)));
        }

        // It goes on fitting them as its nodes change size, until the canvas is moved.
        Assert.True(later.IsFitting);
        later.EditLayoutStyle(s => s.Width = LayoutLength.Px(420.0f));
        bed.Root.UpdateLayout();
        foreach (GraphId node in all)
        {
            Assert.True(later.ContentBounds.Contains(later.NodeRect(node)));
        }

        later.Pan = later.Pan;
        Assert.False(later.IsFitting);
        later.Source = null;

        // The selection alone, at no more than the zoom of 1.
        GraphId[] c = [bed.C];
        bed.View.SetSelectedNodes(c);
        bed.View.FrameSelection();
        CheckNear(bed.View.Zoom, 1.0f);
        Assert.True(box.Contains(bed.View.NodeRect(bed.C)));
        Assert.False(box.Intersects(bed.View.NodeRect(bed.A)));
    }

    [Fact]
    public void ADragFromAnOutputToAnInputThatFitsLinksThemThePinsLitAndDimmedAsTheSourceAnswers()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId aIn = bed.PinOf(bed.A, "in");
        GraphId aOut = bed.PinOf(bed.A, "out");
        GraphId bIn = bed.PinOf(bed.B, "in");
        GraphId bOut = bed.PinOf(bed.B, "out");
        Float2 from = bed.PinAt(aOut);
        bed.Press(from);
        _ = bed.D.InjectMouseMove(new Float2(from.X + 40.0f, from.Y + 150.0f));
        Assert.True(bed.View.IsLinking);
        Assert.True(GraphViewBed.Has(bed.Row(bed.B, bIn), "fits"));

        // A node does not feed itself.
        Assert.True(GraphViewBed.Has(bed.Row(bed.A, aIn), "refused"));

        // An output to an output.
        Assert.True(GraphViewBed.Has(bed.Row(bed.B, bOut), "refused"));
        _ = bed.D.InjectMouseMove(bed.PinAt(bIn));
        Assert.True(GraphViewBed.Has(bed.Row(bed.B, bIn), "target"));
        Assert.True(bed.View.LinkCheck.Allowed);
        _ = bed.D.InjectMouseUp(bed.PinAt(bIn), MouseButton.Left);
        Assert.False(bed.View.IsLinking);
        Assert.Equal(1, bed.LinkCount);
        Assert.Equal(aOut, bed.Graph.State.Links[0].FromPin);
        Assert.Equal(bIn, bed.Graph.State.Links[0].ToPin);
        Assert.Single(bed.Changes);
        Assert.Equal("Linked", bed.Changes[0].Words);
        Assert.False(GraphViewBed.Has(bed.Row(bed.B, bIn), "target"));
        Assert.False(GraphViewBed.Has(bed.Row(bed.A, aIn), "refused"));

        // Onto a pin it may not reach: refused, and why; nothing made.
        bed.Pause();
        bed.Press(bed.PinAt(aOut));
        _ = bed.D.InjectMouseMove(new Float2(from.X + 40.0f, from.Y + 150.0f));
        _ = bed.D.InjectMouseMove(bed.PinAt(aIn));
        Assert.False(bed.View.LinkCheck.Allowed);
        Assert.Equal("A node does not feed itself", bed.View.LinkCheck.Reason);
        _ = bed.D.InjectMouseUp(bed.PinAt(aIn), MouseButton.Left);
        Assert.Equal(1, bed.LinkCount);

        // Another output onto B's input: the link it would replace is known, and goes when it is
        // made.
        bed.Pause();
        GraphId d = bed.Add("D", new Float2(0.0f, 200.0f));
        GraphId dOut = bed.PinOf(d, "out");
        bed.Press(bed.PinAt(dOut));
        _ = bed.D.InjectMouseMove(new Float2(400.0f, 300.0f));
        _ = bed.D.InjectMouseMove(bed.PinAt(bIn));
        Assert.Single(bed.View.LinkCheck.Replaces);
        Assert.Equal(
            bed.Graph.State.Links[0].Id, bed.View.LinkCheck.Replaces[0]);
        _ = bed.D.InjectMouseUp(bed.PinAt(bIn), MouseButton.Left);
        Assert.Equal(1, bed.LinkCount);
        Assert.Equal(dOut, bed.Graph.State.Links[0].FromPin);

        // Dropped on nothing, a new link is not made; Escape mid-drag ends it too.
        bed.Pause();
        bed.Drag(bed.PinAt(bOut), new Float2(560.0f, 380.0f));
        Assert.Equal(1, bed.LinkCount);
        bed.Press(bed.PinAt(aOut));
        _ = bed.D.InjectMouseMove(bed.PinAt(bIn));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(bed.View.IsLinking);
        _ = bed.D.InjectMouseUp(bed.PinAt(bIn), MouseButton.Left);
        Assert.Equal(1, bed.LinkCount);
        Assert.Equal(2, bed.Changes.Count);
    }

    [Fact]
    public void AnInputsLinkEndIsDraggedOffToRewireItOrLetItGoFromAnInputWithNoneALinkBeginsBackwards()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId aOut = bed.PinOf(bed.A, "out");
        GraphId bIn = bed.PinOf(bed.B, "in");
        GraphLinkInfo made = new GraphLinkInfo
        {
            FromNode = bed.A,
            FromPin = aOut,
            ToNode = bed.B,
            ToPin = bIn,
        };

        GraphId link = bed.Graph.AddLink(made);
        GraphId d = bed.Add("D", new Float2(300.0f, 200.0f));
        GraphId dIn = bed.PinOf(d, "in");

        bed.Drag(bed.PinAt(bIn), bed.PinAt(dIn));
        Assert.Equal(1, bed.LinkCount);

        // The same link, its end moved.
        Assert.Equal(link, bed.Graph.State.Links[0].Id);
        Assert.Equal(d, bed.Graph.State.Links[0].ToNode);
        Assert.Equal(dIn, bed.Graph.State.Links[0].ToPin);
        Assert.Single(bed.Changes);
        Assert.Equal("Relinked", bed.Changes[0].Words);

        // Off and back where it came from: nothing changes.
        bed.Pause();
        bed.Press(bed.PinAt(dIn));
        _ = bed.D.InjectMouseMove(new Float2(560.0f, 380.0f));
        _ = bed.D.InjectMouseMove(bed.PinAt(dIn));
        Assert.True(bed.View.LinkCheck.Allowed);
        _ = bed.D.InjectMouseUp(bed.PinAt(dIn), MouseButton.Left);
        Assert.Single(bed.Changes);
        Assert.Equal(dIn, bed.Graph.State.Links[0].ToPin);

        // Dropped on nothing, it goes.
        bed.Pause();
        bed.Drag(bed.PinAt(dIn), new Float2(560.0f, 380.0f));
        Assert.Equal(0, bed.LinkCount);
        Assert.Equal(2, bed.Changes.Count);
        Assert.Equal("Unlinked", bed.Changes[1].Words);

        // From the input, now with none, to an output: a link from that output.
        bed.Pause();
        bed.Drag(bed.PinAt(dIn), bed.PinAt(aOut));
        Assert.Equal(1, bed.LinkCount);
        Assert.Equal(aOut, bed.Graph.State.Links[0].FromPin);
        Assert.Equal(dIn, bed.Graph.State.Links[0].ToPin);

        // Read only, a drag from a pin makes nothing.
        bed.Pause();
        bed.View.IsReadOnly = true;
        bed.Drag(bed.PinAt(bed.PinOf(bed.B, "out")), bed.PinAt(dIn));
        Assert.Equal(1, bed.LinkCount);
    }

    [Fact]
    public void AClickSelectsALinkShiftOrCtrlAddingOrTakingItAwayTheApplicationHighlightsNodesAndLinks()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId aOut = bed.PinOf(bed.A, "out");
        GraphId bIn = bed.PinOf(bed.B, "in");
        GraphLinkInfo made = new GraphLinkInfo
        {
            FromNode = bed.A,
            FromPin = aOut,
            ToNode = bed.B,
            ToPin = bIn,
        };

        GraphId link = bed.Graph.AddLink(made);
        List<Float2> points = [];
        Assert.True(bed.View.LinkPoints(made, points));

        // A curve.
        Assert.True(points.Count > 2);
        Float2 from = bed.PinAt(aOut);
        Float2 to = bed.PinAt(bIn);

        // The curve's middle.
        Float2 middle = new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f);
        Assert.Equal(link, bed.View.HitLink(middle));
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        bed.Click(middle);
        Assert.Single(bed.View.SelectedLinks);
        Assert.True(bed.View.IsLinkSelected(link));

        // A click on a link alone selects it alone.
        Assert.Equal(0, bed.Selected);
        bed.Pause();
        bed.Click(middle, Events.KeyModCtrl);
        Assert.Empty(bed.View.SelectedLinks);
        bed.Pause();
        bed.Click(middle);
        bed.Pause();
        bed.Click(new Float2(500.0f, 350.0f));
        Assert.Empty(bed.View.SelectedLinks);
        Assert.Empty(bed.Changes);

        // An undo taking the link away takes it from the selection.
        bed.Pause();
        bed.Click(middle);
        GraphId[] gone = [link];
        Assert.True(bed.Graph.Disconnect(gone));
        Assert.Empty(bed.View.SelectedLinks);

        GraphId[] a = [bed.A];
        bed.View.SetHighlightedNodes(a);
        bed.Root.UpdateLayout();
        Assert.True(bed.View.GetNodeWidget(bed.A)!.HasClass("highlighted"));
        Assert.False(bed.View.GetNodeWidget(bed.B)!.HasClass("highlighted"));
        bed.View.SetHighlightedLinks(gone);
        Assert.True(bed.View.IsLinkHighlighted(link));
    }

    [Fact]
    public void NodeLinksFromJustOutsideANodesEdgeWhereTheSourceTakesThemTheTwoWaysApartToItselfAfterLeavingIt()
    {
        GraphViewBed bed = new GraphViewBed();
        Rect atA = bed.View.NodeRect(bed.A);
        Rect atB = bed.View.NodeRect(bed.B);
        Float2 edgeA = new Float2(atA.Right + 3.0f, atA.Y + 4.0f);
        Float2 edgeB = new Float2(atB.X - 3.0f, atB.Y + 4.0f);

        // A graph of pins: the edge begins nothing.
        bed.Drag(edgeA, bed.Middle(bed.B));
        Assert.Equal(0, bed.LinkCount);

        bed.Graph.NodeLinks = true;
        bed.Pause();
        bed.Drag(edgeA, bed.Middle(bed.B));
        Assert.Equal(1, bed.LinkCount);
        GraphLinkInfo there = bed.Graph.State.Links[0];
        Assert.Equal(GraphLinkKind.Nodes, there.Kind);
        Assert.Equal(bed.A, there.FromNode);
        Assert.Equal(bed.B, there.ToNode);
        bed.Pause();
        bed.Drag(edgeB, bed.Middle(bed.A));
        Assert.Equal(2, bed.LinkCount);
        GraphLinkInfo back = bed.Graph.State.Links[1];
        Assert.Equal(bed.B, back.FromNode);

        // The two ways drawn apart, each with its own line to click.
        List<Float2> one = [];
        List<Float2> other = [];
        Assert.True(bed.View.LinkPoints(there, one));
        Assert.True(bed.View.LinkPoints(back, other));
        Float2 m1 = new Float2(
            (one[0].X + one[^1].X) * 0.5f, (one[0].Y + one[^1].Y) * 0.5f);
        Float2 m2 = new Float2(
            (other[0].X + other[^1].X) * 0.5f, (other[0].Y + other[^1].Y) * 0.5f);
        Assert.True(
            CoreMath.Abs(m1.Y - m2.Y) >= ((2.0f * GraphView.ParallelGap) - 0.01f));
        Assert.Equal(there.Id, bed.View.HitLink(m1));
        Assert.Equal(back.Id, bed.View.HitLink(m2));

        // Straight back onto its own node: nothing; out and back: a link to itself.
        bed.Pause();
        bed.Drag(edgeA, bed.Middle(bed.A));
        Assert.Equal(2, bed.LinkCount);
        bed.Pause();
        bed.Press(edgeA);
        _ = bed.D.InjectMouseMove(new Float2(560.0f, 380.0f));
        _ = bed.D.InjectMouseMove(bed.Middle(bed.A));
        _ = bed.D.InjectMouseUp(bed.Middle(bed.A), MouseButton.Left);
        Assert.Equal(3, bed.LinkCount);
        Assert.Equal(bed.A, bed.Graph.State.Links[2].FromNode);
        Assert.Equal(bed.A, bed.Graph.State.Links[2].ToNode);
        Assert.True(bed.View.LinkPoints(bed.Graph.State.Links[2], one));

        // A loop.
        Assert.True(one.Count > 2);
    }

    [Fact]
    public void NodeLinksTheSameWayEachLieFurtherApartThanTheOneBefore()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.Graph.NodeLinks = true;
        GraphLinkInfo link = new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = bed.A,
            ToNode = bed.B,
        };

        GraphId first = bed.Graph.AddLink(link);
        GraphId second = bed.Graph.AddLink(link);
        GraphId third = bed.Graph.AddLink(link);
        List<Float2> points = [];

        Float2 MiddleOf(GraphId id)
        {
            foreach (GraphLinkInfo at in bed.Graph.State.Links)
            {
                if (at.Id == id)
                {
                    Assert.True(bed.View.LinkPoints(at, points));
                    return new Float2(
                        (points[0].X + points[^1].X) * 0.5f,
                        (points[0].Y + points[^1].Y) * 0.5f);
                }
            }

            Assert.Fail("no such link");
            return default;
        }

        Float2 m0 = MiddleOf(first);

        // Across the line: the first lies on it (no reverse), the next 3 gaps off it, the one after
        // 5.
        Float2 along = new Float2(
            points[^1].X - points[0].X, points[^1].Y - points[0].Y);
        float length = CoreMath.Sqrt((along.X * along.X) + (along.Y * along.Y));
        along = new Float2(along.X / length, along.Y / length);

        float Across(Float2 m) =>
            CoreMath.Abs(((m.X - m0.X) * -along.Y) + ((m.Y - m0.Y) * along.X));

        CheckNear(Across(MiddleOf(second)), 3.0f * GraphView.ParallelGap);
        CheckNear(Across(MiddleOf(third)), 5.0f * GraphView.ParallelGap);
    }

    [Fact]
    public void TheMenuOverNothingAddsANodeThroughThePickerByCategoryWithASearch()
    {
        GraphViewBed bed = new GraphViewBed();
        Float2 at = new Float2(450.0f, 300.0f);
        bed.RightClick(at);
        Menu? menu = bed.View.Menu;
        Assert.NotNull(menu);
        Assert.NotNull(GraphViewBed.Item(menu!, "Paste"));

        // Nothing on the clipboard.
        Assert.False(GraphViewBed.Item(menu!, "Paste")!.Enabled);
        Assert.NotNull(GraphViewBed.Item(menu!, "Frame all"));
        GraphViewBed.Activate(menu!, "Add node…");
        Assert.True(bed.View.IsNodePickerOpen);
        GraphNodePicker picker = bed.View.NodePicker!;

        // Values: Number; Maths: Mix, Tint.
        Assert.Equal(3, picker.ShownCount);
        Assert.Equal("Number", picker.ShownAt(0).Name);
        Assert.Equal("Mix", picker.ShownAt(1).Name);
        picker.SetQuery("MI");
        Assert.Equal(1, picker.ShownCount);
        Assert.Equal("Mix", picker.ShownAt(0).Name);
        Assert.True(picker.ChooseCurrent());
        Assert.False(bed.View.IsNodePickerOpen);
        Assert.Single(bed.Changes);
        Assert.Equal("Added Mix", bed.Changes[0].Words);
        Assert.Equal(1, bed.Selected);
        GraphNodeInfo? made = bed.Graph.GetNode(bed.View.SelectedNodes[0]);
        Assert.NotNull(made);

        // Where the menu was, on the grid.
        CheckNear(made!.Position.X, 448.0f);
        CheckNear(made.Position.Y, 304.0f);

        // By the keys: Down to the second kind, Enter.
        Assert.True(bed.View.OpenNodePicker(new Float2(100.0f, 300.0f)));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Down);
        Assert.Equal(1, picker.Current);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.False(bed.View.IsNodePickerOpen);
        Assert.Equal(2, bed.Changes.Count);
        Assert.Equal("Added Mix", bed.Changes[1].Words);
    }

    [Fact]
    public void ALinkDroppedOnNothingOpensThePickerOfTheKindsItReachesTheNodeChosenComesLinkedOneChange()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId aOut = bed.PinOf(bed.A, "out");
        bed.Drag(bed.PinAt(aOut), new Float2(450.0f, 300.0f));
        Assert.True(bed.View.IsNodePickerOpen);
        GraphNodePicker picker = bed.View.NodePicker!;

        // Those with an input: Mix and Tint.
        Assert.Equal(2, picker.ShownCount);
        Assert.Equal("Mix", picker.ShownAt(0).Name);
        Assert.Equal("Tint", picker.ShownAt(1).Name);
        Assert.True(picker.Choose(0));
        Assert.Single(bed.Changes);
        Assert.Equal("Added Mix", bed.Changes[0].Words);
        Assert.Equal(1, bed.LinkCount);
        GraphLinkInfo link = bed.Graph.State.Links[0];
        Assert.Equal(aOut, link.FromPin);
        Assert.Equal(bed.View.SelectedNodes[0], link.ToNode);
        Assert.Equal(
            bed.Graph.FindPin(link.ToNode, "a", GraphPinDirection.Input), link.ToPin);
    }

    [Fact]
    public void DeleteEscapeCtrlCAndCtrlVAsThePropertyGridsDuplicateFromANodesMenu()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        bed.Click(bed.Middle(bed.B), Events.KeyModShift);
        _ = bed.D.InjectKeyDown((uint)KeyCode.C, Events.KeyModCtrl);
        Assert.True(bed.Clipboard.HasText);
        _ = bed.D.InjectMouseMove(new Float2(450.0f, 300.0f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.V, Events.KeyModCtrl);
        Assert.Single(bed.Changes);
        Assert.Equal("Pasted", bed.Changes[0].Words);
        Assert.Equal(5, bed.NodeCount);

        // The copies.
        Assert.Equal(2, bed.Selected);
        Assert.False(bed.View.IsNodeSelected(bed.A));
        GraphNodeInfo? first = bed.Graph.GetNode(bed.View.SelectedNodes[0]);
        Assert.NotNull(first);

        // Their top-left at the pointer.
        CheckNear(first!.Position.Y, 300.0f);

        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(3, bed.NodeCount);
        Assert.Equal(2, bed.Changes.Count);
        Assert.Equal("Deleted", bed.Changes[1].Words);
        Assert.Equal(0, bed.Selected);

        bed.Pause();
        bed.Click(bed.Middle(bed.A));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Equal(0, bed.Selected);

        // A selected link goes with Delete.
        GraphLinkInfo made = new GraphLinkInfo
        {
            FromNode = bed.A,
            FromPin = bed.PinOf(bed.A, "out"),
            ToNode = bed.B,
            ToPin = bed.PinOf(bed.B, "in"),
        };

        _ = bed.Graph.AddLink(made);
        Float2 from = bed.PinAt(made.FromPin);
        Float2 to = bed.PinAt(made.ToPin);
        bed.Pause();
        bed.Click(
            new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(0, bed.LinkCount);
        Assert.Equal("Unlinked", bed.Changes[^1].Words);

        // Duplicate beside it, from its menu (the clipboard kept).
        bed.Clipboard.SetText("kept");
        bed.RightClick(bed.Middle(bed.A));
        Assert.NotNull(bed.View.Menu);
        GraphViewBed.Activate(bed.View.Menu!, "Duplicate");
        Assert.Equal(4, bed.NodeCount);
        Assert.Equal(1, bed.Selected);
        GraphNodeInfo? copy = bed.Graph.GetNode(bed.View.SelectedNodes[0]);
        Assert.NotNull(copy);
        Assert.Equal("A", copy!.Title);
        CheckNear(copy.Position.X, 32.0f);
        CheckNear(copy.Position.Y, 32.0f);
        Assert.Equal("kept", bed.Clipboard.Text);

        // Read only: no Duplicate or Delete, and Delete deletes nothing.
        bed.View.IsReadOnly = true;
        bed.Pause();
        bed.RightClick(bed.Middle(bed.A));
        Assert.NotNull(bed.View.Menu);
        Assert.NotNull(GraphViewBed.Item(bed.View.Menu!, "Copy"));
        Assert.Null(GraphViewBed.Item(bed.View.Menu!, "Duplicate"));
        Assert.Null(GraphViewBed.Item(bed.View.Menu!, "Delete"));
        bed.D.CloseAllPopups();
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(4, bed.NodeCount);
    }

    [Fact]
    public void ANodesMenuBeginsANodeLinkThatFollowsThePointerUntilAClickALinksMenuDeletesIt()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.RightClick(bed.Middle(bed.A));
        Assert.NotNull(bed.View.Menu);

        // A graph of pins.
        Assert.Null(GraphViewBed.Item(bed.View.Menu!, "Add transition"));
        bed.D.CloseAllPopups();

        bed.Graph.NodeLinks = true;
        bed.Pause();
        bed.RightClick(bed.Middle(bed.A));
        Assert.NotNull(bed.View.Menu);
        GraphViewBed.Activate(bed.View.Menu!, "Add transition");
        Assert.True(bed.View.IsLinking);
        _ = bed.D.InjectMouseMove(bed.Middle(bed.B));
        Assert.True(bed.View.LinkCheck.Allowed);
        bed.Click(bed.Middle(bed.B));
        Assert.False(bed.View.IsLinking);
        Assert.Equal(1, bed.LinkCount);
        GraphLinkInfo link = bed.Graph.State.Links[0];
        Assert.Equal(GraphLinkKind.Nodes, link.Kind);
        Assert.Equal(bed.A, link.FromNode);
        Assert.Equal(bed.B, link.ToNode);

        // Escape ends one unmade.
        bed.Pause();
        bed.RightClick(bed.Middle(bed.B));
        GraphViewBed.Activate(bed.View.Menu!, "Add transition");
        Assert.True(bed.View.IsLinking);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(bed.View.IsLinking);
        Assert.Equal(1, bed.LinkCount);

        // The link's menu deletes it.
        List<Float2> points = [];
        Assert.True(bed.View.LinkPoints(link, points));
        bed.Pause();
        bed.RightClick(
            new Float2(
                (points[0].X + points[^1].X) * 0.5f,
                (points[0].Y + points[^1].Y) * 0.5f));
        Assert.NotNull(bed.View.Menu);
        GraphViewBed.Activate(bed.View.Menu!, "Delete");
        Assert.Equal(0, bed.LinkCount);
    }

    /// The link took the pointer during the item's release, the release ended and took the pointer
    /// back, and the view cancelled the link as the pointer left it: clicking "Add transition" did
    /// nothing. (Activating the item directly, as the test above does, never released anything.)
    [Fact]
    public void ANodeLinkBegunByClickingTheMenusItemOutlivesTheClickThatChoseIt()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.Graph.NodeLinks = true;
        bed.Pause();
        bed.RightClick(bed.Middle(bed.A));
        Menu? menu = bed.View.Menu;
        Assert.NotNull(menu);
        bed.Root.UpdateLayout();
        MenuItem? item = GraphViewBed.Item(menu!, "Add transition");
        Assert.NotNull(item);
        Float2 at = item!.ConvertToRootSpace(
            new Float2(item.Size.X * 0.5f, item.Size.Y * 0.5f));
        _ = bed.D.InjectMouseMove(at);
        _ = bed.D.InjectMouseDown(at, MouseButton.Left);
        _ = bed.D.InjectMouseUp(at, MouseButton.Left);
        Assert.True(bed.View.IsLinking);
        _ = bed.D.InjectMouseMove(bed.Middle(bed.B));
        Assert.True(bed.View.IsLinking);
        bed.Click(bed.Middle(bed.B));
        Assert.False(bed.View.IsLinking);
        Assert.Equal(1, bed.LinkCount);
    }

    [Fact]
    public void AFrameStandsBehindTheNodesDraggedByItsTitleItMovesWithWhatLiesInsideOneChange()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId frame = bed.Framed();
        Assert.NotNull(bed.View.GetFrameWidget(frame));
        Assert.Equal("Group", bed.View.GetFrameWidget(frame)!.TitleLabel.Text);
        Assert.True(
            GraphViewBed.ChildIndex(bed.View, bed.View.GetFrameWidget(frame)!)
                < GraphViewBed.ChildIndex(bed.View, bed.View.GetNodeWidget(bed.A)!));
        Rect r = bed.View.FrameRect(frame);
        CheckNear(r.X, 80.0f);
        CheckNear(r.Y, 60.0f);
        Float2 title = new Float2(r.X + 30.0f, r.Y + 10.0f);

        bed.Click(title);
        Assert.True(bed.View.IsFrameSelected(frame));
        Assert.True(bed.View.GetFrameWidget(frame)!.HasClass("selected"));
        Assert.Equal(0, bed.Selected);
        bed.Pause();
        bed.Drag(title, new Float2(title.X + 37.0f, title.Y + 21.0f));
        CheckNear(bed.FrameOf(frame)!.Position.X, 17.0f);
        CheckNear(bed.FrameOf(frame)!.Position.Y, -19.0f);

        // Inside it.
        CheckNear(bed.Where(bed.A).X, 37.0f);
        CheckNear(bed.Where(bed.B).X, 337.0f);

        // Outside.
        CheckNear(bed.Where(bed.C).X, 1200.0f);
        Assert.Single(bed.Changes);
        Assert.Equal("Moved", bed.Changes[0].Words);

        // Escape mid-drag puts it all back.
        bed.Pause();
        Float2 again = new Float2(
            bed.View.FrameRect(frame).X + 30.0f, bed.View.FrameRect(frame).Y + 10.0f);
        bed.Press(again);
        _ = bed.D.InjectMouseMove(new Float2(again.X + 50.0f, again.Y));
        CheckNear(bed.Where(bed.A).X, 87.0f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        _ = bed.D.InjectMouseUp(
            new Float2(again.X + 50.0f, again.Y), MouseButton.Left);
        CheckNear(bed.Where(bed.A).X, 37.0f);
        CheckNear(bed.FrameOf(frame)!.Position.X, 17.0f);
        Assert.Single(bed.Changes);

        // A box over the whole of it selects it, and the nodes it touches.
        bed.Pause();

        // It reaches 597 now.
        bed.Drag(new Float2(599.0f, 395.0f), new Float2(60.0f, 50.0f));
        Assert.True(bed.View.IsFrameSelected(frame));
        Assert.Equal(2, bed.Selected);
    }

    [Fact]
    public void AFramesEdgesResizeItPreviewedAndOneChangeOnReleaseEscapeCancels()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId frame = bed.Framed();
        Rect r = bed.View.FrameRect(frame);
        Float2 right = new Float2(r.Right - 2.0f, r.Y + (r.Height * 0.5f));
        bed.Press(right);
        _ = bed.D.InjectMouseMove(new Float2(right.X + 30.0f, right.Y));

        // Previewed.
        CheckNear(bed.View.FrameRect(frame).Width, 510.0f);
        Assert.Empty(bed.Changes);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        _ = bed.D.InjectMouseUp(
            new Float2(right.X + 30.0f, right.Y), MouseButton.Left);
        CheckNear(bed.View.FrameRect(frame).Width, 480.0f);
        Assert.Empty(bed.Changes);

        bed.Pause();
        bed.Drag(right, new Float2(right.X + 60.0f, right.Y));
        CheckNear(bed.FrameOf(frame)!.Size.X, 540.0f);
        Assert.Single(bed.Changes);
        Assert.Equal("Edited a frame", bed.Changes[0].Words);

        // From its bottom start corner: wider to the start, taller.
        bed.Pause();
        r = bed.View.FrameRect(frame);
        Float2 corner = new Float2(r.X + 2.0f, r.Bottom - 2.0f);
        bed.Drag(corner, new Float2(corner.X - 30.0f, corner.Y + 40.0f));
        CheckNear(bed.FrameOf(frame)!.Position.X, -50.0f);
        CheckNear(bed.FrameOf(frame)!.Position.Y, -40.0f);
        CheckNear(bed.FrameOf(frame)!.Size.X, 570.0f);
        CheckNear(bed.FrameOf(frame)!.Size.Y, 240.0f);

        // No smaller than its least.
        bed.Pause();
        r = bed.View.FrameRect(frame);
        Float2 left = new Float2(r.X + 2.0f, r.Y + (r.Height * 0.5f));
        bed.Drag(left, new Float2(left.X + 1000.0f, left.Y));
        CheckNear(bed.FrameOf(frame)!.Size.X, GraphView.FrameMinWidth);
    }

    [Fact]
    public void AFramesTitleAndBodyEditInPlaceTheMenuAddsAFrameRoundTheSelectionAndACommentDeleteDeletesThem()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId frame = bed.Framed();
        GraphFrameWidget widget = bed.View.GetFrameWidget(frame)!;
        widget.TitleLabel.BeginEdit();
        Assert.NotNull(widget.TitleLabel.Editor);
        widget.TitleLabel.Editor!.Text = "Renamed";
        Assert.True(widget.TitleLabel.EndEdit(true));
        Assert.Equal("Renamed", bed.FrameOf(frame)!.Title);
        Assert.Single(bed.Changes);
        Assert.Equal("Edited a frame", bed.Changes[0].Words);

        // While its body is edited, the keys are the field's: Delete deletes no node.
        bed.Click(bed.Middle(bed.A));
        widget.EditBody();
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(3, bed.NodeCount);
        widget.BodyLabel.Editor!.Text = "A note";
        Assert.True(widget.BodyLabel.EndEdit(true));
        Assert.Equal("A note", bed.FrameOf(frame)!.Body);
        bed.Root.UpdateLayout();
        Assert.True(widget.BodyLabel.Displayed);

        // Its title's menu renames it.
        bed.Pause();
        bed.RightClick(
            new Float2(
                bed.View.FrameRect(frame).X + 30.0f,
                bed.View.FrameRect(frame).Y + 10.0f));
        Assert.NotNull(bed.View.Menu);
        GraphViewBed.Activate(bed.View.Menu!, "Rename");
        Assert.True(widget.TitleLabel.IsEditing);
        Assert.True(widget.TitleLabel.EndEdit(false));

        // Round the selected nodes, from the menu over nothing.
        bed.Pause();
        bed.Click(bed.Middle(bed.A));
        bed.Pause();
        bed.Click(bed.Middle(bed.B), Events.KeyModShift);
        bed.RightClick(new Float2(300.0f, 380.0f));
        Assert.NotNull(bed.View.Menu);
        GraphViewBed.Activate(bed.View.Menu!, "Add frame");
        Assert.Equal(2, bed.Graph.State.Frames.Count);
        GraphFrameInfo round = bed.Graph.State.Frames[1];
        Assert.Equal("Framed", bed.Changes[^1].Words);
        Rect inside = new Rect(
            round.Position.X, round.Position.Y, round.Size.X, round.Size.Y);
        Assert.True(
            inside.Contains(
                new Rect(
                    0.0f,
                    0.0f,
                    bed.View.NodeSize(bed.A).X,
                    bed.View.NodeSize(bed.A).Y)));
        Assert.True(
            inside.Contains(
                new Rect(
                    300.0f,
                    0.0f,
                    bed.View.NodeSize(bed.B).X,
                    bed.View.NodeSize(bed.B).Y)));
        Assert.True(bed.View.IsFrameSelected(round.Id));

        // A comment where the menu was, nothing selected: a frame with a body.
        bed.Pause();
        bed.Click(new Float2(300.0f, 380.0f));
        bed.RightClick(new Float2(300.0f, 380.0f));
        GraphViewBed.Activate(bed.View.Menu!, "Add comment");
        Assert.Equal(3, bed.Graph.State.Frames.Count);
        GraphFrameInfo comment = bed.Graph.State.Frames[2];
        Assert.NotEmpty(comment.Body);
        bed.Root.UpdateLayout();
        Assert.NotNull(bed.View.GetFrameWidget(comment.Id));
        Assert.True(bed.View.GetFrameWidget(comment.Id)!.BodyLabel.Displayed);

        // Delete deletes the selected frame, and nothing else.
        GraphId commentId = comment.Id;
        Assert.True(bed.View.IsFrameSelected(commentId));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Equal(2, bed.Graph.State.Frames.Count);
        Assert.Equal("Deleted a frame", bed.Changes[^1].Words);
        Assert.Equal(3, bed.NodeCount);
        Assert.Empty(bed.View.SelectedFrames);
    }

    [Fact]
    public void ACommentLongerThanItsFrameScrollsInItsBoxToTheCaretWhileTypedInAndUnderTheWheel()
    {
        GraphViewBed bed = new GraphViewBed();
        GraphId frame = bed.Framed();
        GraphFrameWidget widget = bed.View.GetFrameWidget(frame)!;
        CachedFont font = new CachedFont(new SixFont(), null!);
        widget.BodyLabel.Font = font;
        widget.EditBody();
        TextArea? area = widget.BodyLabel.Editor as TextArea;
        Assert.NotNull(area);
        Assert.True(area!.IsFocused);

        // Thirty lines of 12 in a frame 200 tall.
        for (int i = 0; i < 30; i++)
        {
            _ = bed.D.InjectText("line");
            _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        }

        bed.Root.UpdateLayout();
        UIWidget box = widget.BodyBox;
        EditableLabel label = widget.BodyLabel;
        Rect frameAt = widget.ScreenBounds;

        // The frame's padding below it.
        Assert.True(box.ScreenBounds.Bottom <= (frameAt.Bottom - 7.5f));

        // As tall as its text, the box scrolled to its end, where the caret is.
        CheckNear(label.Size.Y, 31.0f * 12.0f);
        Assert.True(box.IsScrollContainer);
        CheckNear(box.ScrollOffset.Y, label.Size.Y - box.ContentBounds.Height);
        CheckNear(area.ScrollY, 0.0f);
        Assert.True(widget.ClipsChildren);

        // Back to the top (Ctrl+Home), the box follows the caret there.
        _ = bed.D.InjectKeyDown((uint)KeyCode.Home, Events.KeyModCtrl);
        CheckNear(box.ScrollOffset.Y, 0.0f);

        // Committed, it is as tall as its text, the box scrolling it; it reads from its top.
        Assert.True(label.EndEdit(true));
        bed.Root.UpdateLayout();
        CheckNear(label.Size.Y, 31.0f * 12.0f);
        CheckNear(label.BaselineAt(label.Size), label.Chrome.Top + 10.0f);
        CheckNear(box.ScrollOffset.Y, 0.0f);
        float zoom = bed.View.Zoom;
        Rect boxAt = box.ScreenBounds;

        // Between A and B.
        Float2 over = new Float2(boxAt.X + 200.0f, boxAt.Y + 40.0f);
        _ = bed.D.InjectMouseMove(over);
        _ = bed.D.InjectMouseWheel(over, new Float2(0.0f, -1.0f));
        Assert.True(box.ScrollTarget.Y > 0.0f);

        // The box took it.
        CheckNear(bed.View.Zoom, zoom);

        // At its top, the wheel up is the view's zoom again.
        box.ScrollOffset = new Float2(0.0f, 0.0f);
        _ = bed.D.InjectMouseWheel(over, new Float2(0.0f, 1.0f));
        Assert.True(bed.View.Zoom > zoom);
        label.Font = null;
        bed.Root.UpdateLayout();
    }

    // Further cases: the zoom's limits set from code, and a pin's widget told its state only while
    // a link is dragged.
    [Fact]
    public void TheZoomLimitsHoldTheZoomAndAPinsStateEndsWithTheDrag()
    {
        GraphViewBed bed = new GraphViewBed();
        bed.View.SetZoomLimits(0.5f, 0.8f);
        CheckNear(bed.View.Zoom, 0.8f);
        bed.View.SetZoom(0.1f);
        CheckNear(bed.View.Zoom, 0.5f);
        bed.View.SetZoomLimits(0.0f, 4.0f);
        CheckNear(bed.View.ZoomMin, 0.01f);
        bed.View.SetZoom(1.0f);
        bed.Root.UpdateLayout();
        GraphId bIn = bed.PinOf(bed.B, "in");
        Assert.Equal(GraphLinkState.None, bed.Row(bed.B, bIn)!.LinkState);
        bed.Press(bed.PinAt(bed.PinOf(bed.A, "out")));
        _ = bed.D.InjectMouseMove(new Float2(100.0f, 300.0f));
        Assert.Equal(GraphLinkState.Fits, bed.Row(bed.B, bIn)!.LinkState);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Equal(GraphLinkState.None, bed.Row(bed.B, bIn)!.LinkState);
        _ = bed.D.InjectMouseUp(new Float2(100.0f, 300.0f), MouseButton.Left);
    }
}
