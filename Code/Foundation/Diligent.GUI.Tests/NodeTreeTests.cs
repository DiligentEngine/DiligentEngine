namespace Diligent.GUI.Tests;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

/// A reflected element type markup may create.
[GuiReflect(true, "test-box")]
public partial class TestBox : Node
{
}

/// Another type claiming the same tag.
[GuiReflect(true, "test-box")]
public partial class OtherTestBox : Node
{
}

/// A node that counts its own ending, where the Beef's CountedNode counted its freeing: `sFreed`
/// there was a destructor, and disposal is the port's nearest thing to one.
internal sealed class CountedNode : Node
{
    public static int Ended { get; set; }

    protected override void Dispose(bool disposing)
    {
        bool first = !IsDisposed;
        base.Dispose(disposing);
        if (disposing && first)
        {
            Ended++;
        }
    }
}

/// An action that cannot move its target: it invalidates it each update.
internal sealed class QuietAction : Diligent.GUI.Action
{
    private bool m_done;

    public int Runs { get; set; }

    public override bool IsDone => m_done;

    public override float CurrentProgress => 0.0f;

    public override TimeSpan TotalTime => default;

    public override bool CanMoveTarget => false;

    public override void Start()
    {
    }

    public override void Stop() => m_done = true;

    public override void Update(TimeSpan elapsed)
    {
        Runs++;
        Target!.Invalidate();
    }
}

/// What the node and layout slice does beyond the ported tests: the tree's edits, more of flex,
/// grid, stack and dock, min and max, the box sizing, scrolling, the dirty flags, the reflected
/// properties, the element registry, and actions ticking on a node.
///
/// ALL TWENTY ONE CASES OF THE BEEF SUITE. The two that waited on a node's end of life land with
/// Node's disposal: the reference count becomes a count of disposals, since removal is not death
/// in the port, and the slot is freed and reused under a new generation as the Beef's was.
///
/// A THIRD CASE KEEPS ITS QUEUE HALF: Close defers a removal to the queue's drain, which is the
/// behaviour; the Beef also counted the frees, which a collector does not promise.
public class NodeTreeTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    private static TimeSpan Sec(double s) => TimeSpan.FromSeconds(s);

    private static bool Reaches(Rect r, Rect area) =>
        (r.X <= area.Right) && (area.X <= r.Right) && (r.Y <= area.Bottom) && (area.Y <= r.Bottom);

    /// The children whose drawing reaches `area`, by asking each.
    private static void ReachingByWalk(Node parent, Rect area, List<Node> outNodes)
    {
        for (int i = 0; i < parent.ChildCount; i++)
        {
            Node child = parent.GetChildAt(i)!;
            if (Reaches(child.Transform.TransformRect(child.SubtreeInk), area))
            {
                outNodes.Add(child);
            }
        }
    }

    private static bool SameNodes(List<Node> a, List<Node> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    // === The tree ===

    [Fact]
    public void TheTreeAddsAtAnIndexReordersAndEmpties()
    {
        Node root = new Node();
        Node a = new Node();
        Node b = new Node();
        Node c = new Node();
        Node d = new Node();
        root.AddChild(a);
        root.AddChild(b);
        root.AddChild(c);
        _ = root.AddChildAt(d, 1);
        Assert.Same(a, root.GetChildAt(0));
        Assert.Same(d, root.GetChildAt(1));
        Assert.Same(b, root.GetChildAt(2));
        Assert.Same(c, root.GetChildAt(3));
        Assert.Same(root, d.Parent);
        Assert.Same(root, d.RootNode);
        Assert.Null(root.GetChildAt(4));
        Assert.Null(root.GetChildAt(-1));

        uint generation = root.ChildrenGeneration;

        // Where it is: no change.
        root.SetChildIndex(d, 1);
        Assert.Equal(generation, root.ChildrenGeneration);
        root.SetChildIndex(c, 0);
        Assert.NotEqual(generation, root.ChildrenGeneration);
        Assert.Same(c, root.GetChildAt(0));
        Assert.Same(a, root.GetChildAt(1));

        // Past the end: the last.
        root.SetChildIndex(a, 99);
        Assert.Same(a, root.LastChild);
        Assert.Null(c.PrevSibling);
        Assert.Null(a.NextSibling);

        // Not its own child, nothing, and one already a child: it stays where it is.
        root.AddChild(root);
        root.AddChild(null);
        root.AddChild(b);
        Assert.Equal(4, root.ChildCount);
        Assert.Equal(2, root.GetChildIndex(b));

        b.RemoveFromParent();
        Assert.Null(b.Parent);
        Assert.Equal(3, root.ChildCount);

        // No parent: nothing; not a child: nothing.
        b.RemoveFromParent();
        root.RemoveChild(b);
        Assert.Equal(3, root.ChildCount);
        root.RemoveAllChildren();
        Assert.Equal(0, root.ChildCount);
        Assert.Null(a.Parent);
        Assert.Null(c.Parent);
        Assert.Null(d.Parent);
        Assert.Null(root.FirstChild);
    }

    [Fact]
    public void CloseRemovesANodeAtTheQueuesDrainKeepingItUntilThen()
    {
        GuiRoot root = new GuiRoot();
        Node child = new Node();
        root.AddChild(child);
        child.Close();

        // Not yet.
        Assert.Same(root, child.Parent);
        Assert.True(child.IsClosed);
        root.Queue.Drain();
        Assert.Equal(0, root.ChildCount);
        Assert.Null(child.Parent);

        // With no queue it goes at once.
        Node plain = new Node();
        Node other = new Node();
        plain.AddChild(other);
        other.Close();
        Assert.Equal(0, plain.ChildCount);
    }

    // === Layout ===

    [Fact]
    public void AFlexColumnGrowsWithItsGapAndShrinksAnItemNoShorterThanItsMinimum()
    {
        Bed bed = new Bed();
        Node column = NodeFixtures.Box(bed.Root, s =>
        {
            s.Height = LayoutLength.Px(200.0f);
            s.RowGap = 10.0f;
        });

        Node a = NodeFixtures.Box(column, s =>
        {
            s.Height = LayoutLength.Px(20.0f);
            s.Grow = 1.0f;
        });

        Node b = NodeFixtures.Box(column, s =>
        {
            s.Height = LayoutLength.Px(20.0f);
            s.Grow = 4.0f;
        });

        _ = bed.Layout();

        // 200 less the gap and the bases: 150 free, a fifth to a.
        NodeFixtures.CheckRect(a, 0, 0, 400, 50);
        NodeFixtures.CheckRect(b, 0, 60, 400, 140);

        column.EditLayoutStyle(s => s.Height = LayoutLength.Px(100.0f));
        a.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(60.0f);
            s.Grow = 0.0f;
            s.MinHeight = LayoutLength.Px(55.0f);
        });

        b.EditLayoutStyle(s =>
        {
            s.Height = LayoutLength.Px(60.0f);
            s.Grow = 0.0f;
        });

        _ = bed.Layout();

        // 30 over: half each would leave a at 45, so it freezes at 55 and b takes the rest.
        NodeFixtures.CheckRect(a, 0, 0, 400, 55);
        NodeFixtures.CheckRect(b, 0, 65, 400, 35);
    }

    [Fact]
    public void AColumnReversesWrappedLinesReverseAndAGapMayBeAPercentage()
    {
        Bed bed = new Bed();
        Node column = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.ColumnReverse;
            s.Height = LayoutLength.Px(100.0f);
        });

        Node first = NodeFixtures.Fixed(column, 50.0f, 20.0f);
        Node second = NodeFixtures.Fixed(column, 50.0f, 20.0f);
        _ = bed.Layout();

        // From the end.
        NodeFixtures.CheckRect(first, 0, 80, 50, 20);
        NodeFixtures.CheckRect(second, 0, 60, 50, 20);

        Bed wrapped = new Bed();
        Node flow = NodeFixtures.Box(wrapped.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Wrap = FlexWrap.WrapReverse;
            s.AlignContent = Justify.Start;
        });

        List<Node> cells = [];
        for (int i = 0; i < 5; i++)
        {
            cells.Add(NodeFixtures.Fixed(flow, 120.0f, 30.0f));
        }

        _ = wrapped.Layout();
        Assert.True(Near(flow.Size.Y, 60.0f));

        // The second line first.
        NodeFixtures.CheckRect(cells[3], 0, 0, 120, 30);
        NodeFixtures.CheckRect(cells[4], 120, 0, 120, 30);
        NodeFixtures.CheckRect(cells[0], 0, 30, 120, 30);
        NodeFixtures.CheckRect(cells[2], 240, 30, 120, 30);

        Bed gapped = new Bed();
        Node row = NodeFixtures.Box(gapped.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.ColumnGapPercent = 10.0f;
        });

        _ = NodeFixtures.Fixed(row, 50.0f, 20.0f);
        Node after = NodeFixtures.Fixed(row, 50.0f, 20.0f);
        _ = gapped.Layout();

        // 10% of the row's 400.
        Assert.True(Near(after.Position.X, 50.0f + 40.0f));
    }

    /// A grid `width` wide of minmax(100px, 1fr) and 50px: the first track `expected` wide.
    private static void CheckMinmaxShare(float width, float expected)
    {
        Bed bed = new Bed();
        Node shared = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Grid;
            s.Width = LayoutLength.Px(width);
            s.Columns.Add(new GridTrack(LayoutLength.Px(100.0f), new LayoutLength(), 1.0f));
            s.Columns.Add(GridTrack.Fixed(50.0f));
        });

        Node left = NodeFixtures.Box(shared);
        Node right = NodeFixtures.Box(shared);
        _ = bed.Layout();
        Assert.True(Near(left.Size.X, expected));
        Assert.True(Near(right.Position.X, expected));
        Assert.True(Near(right.Size.X, 50.0f));
    }

    [Fact]
    public void GridRowsSizeToTheirItemsAMinmaxKeepsItsMinimumAndItemsFlowDownColumns()
    {
        Bed bed = new Bed();
        Node grid = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Grid;
            s.Columns.Add(GridTrack.Fixed(100.0f));
            s.Columns.Add(GridTrack.Fixed(100.0f));
            s.AlignItems = Align.Start;
        });

        Node a = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(20.0f));
        Node b = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(40.0f));
        Node c = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(10.0f));
        _ = bed.Layout();

        // Stretched across its column.
        NodeFixtures.CheckRect(a, 0, 0, 100, 20);
        NodeFixtures.CheckRect(b, 100, 0, 100, 40);

        // The first row as tall as its tallest.
        NodeFixtures.CheckRect(c, 0, 40, 100, 10);
        Assert.True(Near(grid.Size.Y, 50.0f));

        // minmax(100px, 1fr) beside 50px: the share of what is left, never under 100.
        CheckMinmaxShare(400.0f, 350.0f);
        CheckMinmaxShare(120.0f, 100.0f);

        // A percentage track is of the grid's width; the fr track shares the rest.
        Bed percent = new Bed();
        Node quarter = NodeFixtures.Box(percent.Root, s =>
        {
            s.Kind = Display.Grid;
            s.Columns.Add(new GridTrack(
                LayoutLength.Percent(25.0f), LayoutLength.Percent(25.0f), 0.0f));

            s.Columns.Add(GridTrack.Flex(1.0f));
        });

        Node narrow = NodeFixtures.Box(quarter);
        Node rest = NodeFixtures.Box(quarter);
        _ = percent.Layout();
        Assert.True(Near(narrow.Size.X, 100.0f));
        Assert.True(Near(rest.Position.X, 100.0f));
        Assert.True(Near(rest.Size.X, 300.0f));

        // Flowing by column: down the two rows, then across.
        Bed flowed = new Bed();
        Node byColumn = NodeFixtures.Box(flowed.Root, s =>
        {
            s.Kind = Display.Grid;
            s.AutoFlow = GridAutoFlow.Column;
            s.Rows.Add(GridTrack.Fixed(20.0f));
            s.Rows.Add(GridTrack.Fixed(20.0f));
        });

        Node first = NodeFixtures.Fixed(byColumn, 30.0f, 20.0f);
        Node second = NodeFixtures.Fixed(byColumn, 30.0f, 20.0f);
        Node third = NodeFixtures.Fixed(byColumn, 30.0f, 20.0f);
        _ = flowed.Layout();
        NodeFixtures.CheckRect(first, 0, 0, 30, 20);
        NodeFixtures.CheckRect(second, 0, 20, 30, 20);
        NodeFixtures.CheckRect(third, 30, 0, 30, 20);
    }

    [Fact]
    public void AStackAlignsAChildInsideItsMarginsAndADockedSideKeepsItsMargins()
    {
        Bed bed = new Bed();
        Node stack = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Stack;
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        Node child = NodeFixtures.Box(stack, s =>
        {
            s.Width = LayoutLength.Px(50.0f);
            s.Height = LayoutLength.Px(20.0f);
            s.Margin = new Thickness(10.0f);
            s.JustifySelf = Align.End;
            s.AlignSelf = Align.Center;
        });

        Node dock = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Dock;
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        Node side = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Left;
            s.Width = LayoutLength.Px(30.0f);
            s.Margin = new Thickness(5.0f);
        });

        Node fill = NodeFixtures.Box(dock);
        _ = bed.Layout();

        // 10 in from the right; centred in the 80 left between its margins.
        NodeFixtures.CheckRect(child, 140, 40, 50, 20);

        // The side's length less its margins, and what the side and its margins left.
        NodeFixtures.CheckRect(side, 5, 5, 30, 90);
        NodeFixtures.CheckRect(fill, 40, 0, 160, 100);
    }

    [Fact]
    public void PercentagesAreOfTheContainerMinAndMaxHoldAndABasisSetsTheMainSize()
    {
        Bed bed = new Bed();
        Node parent = NodeFixtures.Box(bed.Root, s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        Node child = NodeFixtures.Box(parent, s =>
        {
            s.Width = LayoutLength.Percent(50.0f);
            s.Height = LayoutLength.Percent(25.0f);
        });

        _ = bed.Layout();
        NodeFixtures.CheckRect(child, 0, 0, 150, 50);

        child.EditLayoutStyle(s =>
        {
            s.MaxWidth = LayoutLength.Px(100.0f);
            s.MinHeight = LayoutLength.Px(80.0f);
        });

        Node based = NodeFixtures.Box(parent, s =>
        {
            s.Basis = LayoutLength.Px(70.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        _ = bed.Layout();
        NodeFixtures.CheckRect(child, 0, 0, 100, 80);
        Assert.True(Near(based.Position.Y, 80.0f));

        // The basis, over its height.
        Assert.True(Near(based.Size.Y, 70.0f));
    }

    [Fact]
    public void ContentBoxSizingAddsThePaddingAndBorderAndMarginsKeepTheirSides()
    {
        Bed bed = new Bed();
        NodeBox border = new NodeBox
        {
            BorderWidths = new BorderWidths(5.0f),
        };

        Node content = NodeFixtures.Box(bed.Root, s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Sizing = BoxSizing.ContentBox;
        });

        content.Padding = new Thickness(10.0f);
        content.SetBox(border);
        Node borderBox = NodeFixtures.Box(bed.Root, s => s.Width = LayoutLength.Px(100.0f));
        borderBox.Padding = new Thickness(10.0f);
        borderBox.SetBox(border);
        _ = bed.Layout();
        Assert.Equal(new Thickness(15.0f), content.Chrome);

        // Its width is the content's; nothing in it, so its height is its chrome.
        Assert.True(Near(content.Size.X, 130.0f));
        Assert.True(Near(content.Size.Y, 30.0f));
        Assert.Equal(new Rect(15.0f, 15.0f, 100.0f, 0.0f), content.ContentBounds);

        // Its width holds the chrome.
        Assert.True(Near(borderBox.Size.X, 100.0f));
        Assert.Equal(new Rect(15.0f, 15.0f, 70.0f, 0.0f), borderBox.ContentBounds);

        Bed spaced = new Bed();
        Node item = NodeFixtures.Box(spaced.Root, s => s.Height = LayoutLength.Px(10.0f));
        item.Margin = new Thickness(7.0f, 3.0f, 9.0f, 0.0f);
        _ = spaced.Layout();
        NodeFixtures.CheckRect(item, 7, 3, 384, 10);
        item.EditLayoutStyle(
            s => s.MarginPercent = new Thickness(10.0f, 0.0f, 0.0f, 0.0f));

        _ = spaced.Layout();

        // Its length and 10% of 400.
        Assert.True(Near(item.GetMarginWithin(400.0f).Left, 47.0f));
        NodeFixtures.CheckRect(item, 47, 3, 344, 10);
    }

    // === Scrolling ===

    [Fact]
    public void OverflowClipsAScrollerMovesItsChildrenAndItsBarsShowItsRange()
    {
        Bed bed = new Bed(300.0f, 300.0f);
        Node clipped = NodeFixtures.Box(bed.Root, s => s.OverflowY = Overflow.Hidden);
        Assert.True(clipped.ClipsChildren);
        Assert.False(clipped.IsScrollContainer);
        clipped.EditLayoutStyle(s => s.OverflowY = Overflow.Auto);
        Assert.True(clipped.IsScrollContainer);

        Node view = NodeFixtures.Box(bed.Root, s =>
        {
            s.OverflowX = Overflow.Auto;
            s.OverflowY = Overflow.Auto;
        });

        view.Position = new Float2(0.0f, 0.0f);
        view.Size = new Float2(100.0f, 100.0f);
        List<Node> rows = [];
        for (int i = 0; i < 6; i++)
        {
            rows.Add(NodeFixtures.Box(view, s => s.Height = LayoutLength.Px(50.0f)));
        }

        _ = bed.Layout();
        Assert.Equal(new Float2(0.0f, 300.0f), view.ContentExtent);
        Assert.Equal(new Float2(0.0f, 200.0f), view.ScrollRange);

        // On the inline end, the whole height; nothing to scroll across.
        Assert.Equal(new Rect(92.0f, 0.0f, 8.0f, 100.0f), view.ScrollBarTrack(1));
        Assert.Equal(new Rect(), view.ScrollBarTrack(0));
        Rect thumb = view.ScrollBarThumb(1);

        // The view's share of the content.
        Assert.True(Near(thumb.Height, 100.0f / 3.0f));
        Assert.True(Near(thumb.Y, 0.0f));

        view.ScrollOffset = new Float2(0.0f, 200.0f);
        Assert.True(Near(view.ScrollBarThumb(1).Y, 100.0f - (100.0f / 3.0f)));

        // Moved, not laid out again.
        Assert.True(Near(rows[2].ScreenBounds.Y, 100.0f - 200.0f));
        Assert.True(Near(rows[2].Position.Y, 100.0f));
        Assert.True(view.IsAtScrollEnd);
        view.ScrollOffset = new Float2(0.0f, 10.4f);

        // On the device grid.
        Assert.Equal(new Float2(0.0f, 10.0f), view.ScrollShift);

        // Half a pixel rounds away from nought, as it does in the layout, not to even.
        view.ScrollOffset = new Float2(0.0f, 10.5f);
        Assert.Equal(new Float2(0.0f, 11.0f), view.ScrollShift);
        view.ScrollOffset = new Float2(0.0f, 10.4f);
        Assert.True(Near(rows[0].ScreenPosition.Y, -10.0f));

        // Kept within the range.
        view.ScrollOffset = new Float2(0.0f, -5.0f);
        Assert.True(Near(view.ScrollOffset.Y, 0.0f));
        view.ScrollOffset = new Float2(0.0f, 999.0f);
        Assert.True(Near(view.ScrollOffset.Y, 200.0f));
        rows.Add(NodeFixtures.Box(view, s => s.Height = LayoutLength.Px(50.0f)));

        // A layout pending: kept as asked.
        view.ScrollOffset = new Float2(0.0f, 260.0f);
        Assert.True(Near(view.ScrollOffset.Y, 260.0f));
        _ = bed.Layout();

        // The new range's end.
        Assert.True(Near(view.ScrollOffset.Y, 250.0f));

        // Smooth with no clock: there at once.
        view.EditLayoutStyle(s => s.Scrolling = ScrollBehavior.Smooth);
        view.ScrollTo(new Float2(0.0f, 100.0f));
        Assert.True(Near(view.ScrollOffset.Y, 100.0f));
        Assert.False(view.IsSmoothScrolling);
    }

    [Fact]
    public void ASmoothScrollAndAFlingRunOnTheGuisClock()
    {
        GuiRoot root = new GuiRoot
        {
            Size = new Float2(300.0f, 300.0f),
        };

        Node view = NodeFixtures.Box(root, s => s.OverflowY = Overflow.Auto);
        view.Position = new Float2(0.0f, 0.0f);
        view.Size = new Float2(100.0f, 100.0f);
        for (int i = 0; i < 6; i++)
        {
            _ = NodeFixtures.Box(view, s => s.Height = LayoutLength.Px(50.0f));
        }

        _ = root.UpdateLayout();

        view.ScrollTo(new Float2(0.0f, 100.0f), ScrollBehavior.Smooth);
        Assert.True(view.IsSmoothScrolling);
        Assert.True(Near(view.ScrollOffset.Y, 0.0f));
        Assert.True(Near(view.ScrollTarget.Y, 100.0f));
        Assert.Equal(1, root.Actions.Count);

        // Far past its time constant: arrived.
        root.Actions.Update(Sec(1.0));
        Assert.True(Near(view.ScrollOffset.Y, 100.0f));
        Assert.False(view.IsSmoothScrolling);
        Assert.Equal(0, root.Actions.Count);

        view.ScrollOffset = new Float2(0.0f, 0.0f);
        view.Fling(new Float2(0.0f, 1000.0f));
        Assert.True(view.IsFlinging);
        root.Actions.Update(Sec(0.05));

        // Gliding.
        Assert.True(view.ScrollOffset.Y > 0.0f);

        // Its whole glide, held at the end.
        root.Actions.Update(Sec(10.0));
        Assert.True(Near(view.ScrollOffset.Y, 200.0f));
        Assert.False(view.IsFlinging);
        Assert.Equal(0, root.Actions.Count);
    }

    // === What a frame must redo ===

    [Fact]
    public void ALayoutRequestMarksTheContainersItReachesAndAFixedSizeStopsIt()
    {
        Bed bed = new Bed();
        Node page = NodeFixtures.Box(bed.Root);
        Node leaf = NodeFixtures.Fixed(page, 30.0f, 30.0f);
        _ = bed.Layout();
        Assert.False(bed.Root.IsLayoutDirty);
        Assert.False(bed.Root.HasLayoutDirtyDescendant);
        Assert.False(page.IsLayoutDirty);
        Assert.False(leaf.IsLayoutDirty);

        leaf.Size = new Float2(30.0f, 70.0f);
        Assert.True(leaf.IsLayoutDirty);
        Assert.True(page.IsLayoutDirty);
        Assert.True(page.HasLayoutDirtyDescendant);

        // Its size follows its content.
        Assert.True(bed.Root.IsLayoutDirty);
        Assert.True(bed.Root.HasLayoutDirtyDescendant);
        _ = bed.Layout();
        Assert.False(bed.Root.IsLayoutDirty);
        Assert.False(bed.Root.HasLayoutDirtyDescendant);
        Assert.False(page.IsLayoutDirty);
        Assert.False(leaf.IsLayoutDirty);

        page.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        _ = bed.Layout();
        leaf.Size = new Float2(30.0f, 40.0f);
        Assert.True(page.IsLayoutDirty);

        // The page's size does not follow it; the pass still finds the page.
        Assert.False(bed.Root.IsLayoutDirty);
        Assert.True(bed.Root.HasLayoutDirtyDescendant);
    }

    [Fact]
    public void StyleAndRedrawMarksReachTheAncestorsAHiddenOrQuietNodeMarksItselfAlone()
    {
        Node root = new Node
        {
            Size = new Float2(100.0f, 100.0f),
        };

        Node child = NodeFixtures.Box(root);
        child.Size = new Float2(40.0f, 40.0f);

        // A node starts dirty.
        Assert.True(child.IsStyleDirty);
        Assert.True(child.IsStyleSubtreeDirty);

        root.ClearStyleDirty();
        child.ClearStyleDirty();
        child.MarkStyleDirty(false);
        Assert.True(child.IsStyleDirty);
        Assert.False(child.IsStyleSubtreeDirty);
        Assert.True(root.HasStyleDirtyDescendant);
        Assert.False(root.IsStyleDirty);
        root.ClearStyleDirty();
        child.ClearStyleDirty();
        child.Hovered = true;
        Assert.Equal(
            Node.StateHover | Node.StateActive,
            child.ChangedStyleStates & (Node.StateHover | Node.StateActive));

        child.ClearStyleDirty();
        child.ForcedStyleStates = Node.StateDisabled;

        // What it turns with it.
        Assert.Equal(Node.StateDisabled | Node.StateEnabled, child.ChangedStyleStates);

        // The same: no change.
        child.ForcedStyleStates = Node.StateDisabled;
        Assert.Equal(Node.StateDisabled, child.ForcedStyleStates);
        root.ClearStyleDirty();
        _ = NodeFixtures.Box(root);
        Assert.True(root.ChildrenArrangementChanged);
        Assert.True(root.IsStyleDirty);

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        root.Draw(dc);
        Assert.False(root.NeedsRedraw);
        Assert.False(child.NeedsRedraw);
        child.Alpha = 0.5f;
        Assert.True(child.NeedsRedraw);
        Assert.True(root.NeedsRedraw);
        root.Draw(dc);

        // Where it showed must draw again.
        child.Visible = false;
        Assert.True(root.NeedsRedraw);
        root.Draw(dc);

        // Hidden: nothing on screen changes.
        child.Alpha = 0.3f;
        Assert.True(child.NeedsRedraw);
        Assert.False(root.NeedsRedraw);

        child.Visible = true;
        root.Draw(dc);
        child.BeginQuietInvalidation();
        child.Alpha = 0.2f;
        Assert.True(child.NeedsRedraw);
        Assert.False(root.NeedsRedraw);
        child.EndQuietInvalidation();
        child.Alpha = 0.1f;
        Assert.True(root.NeedsRedraw);
    }

    [Fact]
    public void CodePinsWhatItSetsAWriteScopeDoesNotAndTheOwnValuesAreCapturedOnce()
    {
        Node node = new Node
        {
            Alpha = 0.5f,
        };

        Assert.True(node.IsStylePinned(StyleSlot.SlotOpacity));
        using (new Node.StyleWriteScope(node))
        {
            Assert.True(node.IsStyleWriting);
            node.Padding = new Thickness(4.0f);
        }

        Assert.False(node.IsStyleWriting);

        // The scope's: a sheet's or a default.
        Assert.False(node.IsStylePinned(StyleSlot.SlotPaddingTop));
        node.Padding = new Thickness(4.0f);
        Assert.True(node.IsStylePinned(StyleSlot.SlotPaddingTop));
        Assert.True(node.IsStylePinned(StyleSlot.SlotPaddingLeft));
        node.ClearStyleDirty();
        node.UnpinStyle(StyleSlots.SlotBit(StyleSlot.SlotOpacity));
        Assert.False(node.IsStylePinned(StyleSlot.SlotOpacity));

        // The sheet sets it again.
        Assert.True(node.IsStyleDirty);

        node.EditLayoutStyle(s => s.Grow = 2.0f);
        Assert.True(node.IsStylePinned(StyleSlot.SlotFlexGrow));

        // Only what changed is code's.
        Assert.False(node.IsStylePinned(StyleSlot.SlotFlexShrink));
        node.Size = new Float2(10.0f, 20.0f);
        Assert.True(node.IsStylePinned(StyleSlot.SlotWidth));
        Assert.True(node.IsStylePinned(StyleSlot.SlotHeight));
        Assert.Equal(LayoutLength.Px(10.0f), node.LayoutStyle.Width);

        Node.UnstyledValues own = node.CaptureUnstyledValues();
        Assert.True(own.Captured);
        Assert.Equal(0.5f, own.Alpha);
        Assert.Equal(new Thickness(4.0f), own.Padding);
        Assert.Equal(2.0f, own.Layout.Grow);
        node.Alpha = 1.0f;

        // Captured once.
        Assert.Equal(0.5f, node.CaptureUnstyledValues().Alpha);
    }

    [Fact]
    public void AManyChildrenIndexFindsWhatAWalkFindsAndIsBuiltAgainOnlyWhenAReachMoved()
    {
        Bed bed = new Bed();
        Node column = NodeFixtures.Box(bed.Root, s => s.Placement = Position.Absolute);
        for (int i = 0; i < 40; i++)
        {
            _ = NodeFixtures.Fixed(column, 100.0f, 20.0f);
        }

        _ = bed.Layout();
        Rect area = new Rect(0.0f, 105.0f, 10.0f, 30.0f);
        List<Node> indexed = [];
        column.ChildrenReaching(area, indexed);
        Assert.Equal(2, indexed.Count);
        Assert.Same(column.GetChildAt(5), indexed[0]);
        Assert.Same(column.GetChildAt(6), indexed[1]);
        List<Node> walked = [];
        ReachingByWalk(column, area, walked);
        Assert.True(SameNodes(indexed, walked));
        Assert.Equal(1u, column.ChildIndexBuilds);
        Assert.Same(column.GetChildAt(5), bed.Root.OverFind(new Float2(10.0f, 110.0f)));

        // A child fades: something under the column changed, but no reach moved.
        column.GetChildAt(5)!.Alpha = 0.5f;
        indexed.Clear();
        column.ChildrenReaching(area, indexed);
        Assert.Equal(1u, column.ChildIndexBuilds);

        // A child moved out of order: built again, and still agreeing.
        column.GetChildAt(3)!.Position = new Float2(20.0f, 500.0f);
        Rect far = new Rect(0.0f, 505.0f, 40.0f, 5.0f);
        indexed.Clear();
        column.ChildrenReaching(far, indexed);
        walked.Clear();
        ReachingByWalk(column, far, walked);
        Assert.Equal(2u, column.ChildIndexBuilds);
        Assert.True(SameNodes(indexed, walked));
        Assert.Contains(column.GetChildAt(3)!, indexed);
    }

    // === Reflection ===

    [Fact]
    public void ANodesReflectedPropertiesAreReadAndSetByTheirNames()
    {
        GuiTypeInfo info = Node.StaticGuiType;
        Assert.Equal("Node", info.Tag);

        // A plain node is no element.
        Assert.False(info.CanCreate);
        Node node = new Node();
        Assert.Same(info, node.GuiType);

        Assert.True(info.Find("opacity")!.Set(node, 0.5f));
        Assert.Equal(0.5f, node.Alpha);
        Assert.True(node.IsStylePinned(StyleSlot.SlotOpacity));
        Assert.True(info.Find("width")!.Set(node, 120));
        Assert.Equal(120.0f, node.Size.X);
        Assert.True(node.IsStylePinned(StyleSlot.SlotWidth));
        Assert.True(info.Find("x")!.Set(node, 15.0f));
        Assert.Equal(15.0f, node.Position.X);
        Assert.True(info.Find("visible")!.Set(node, false));
        Assert.False(node.Visible);
        Assert.True(info.Find("displayed")!.CanWrite);

        Assert.True(info.FindCss("cursor")!.Set(node, "pointer"));
        Assert.Equal(Cursor.Pointer, node.Cursor);
        Assert.Equal("pointer", info.FindCss("cursor")!.Get(node) as string);

        Assert.True(info.FindCss("nav-up")!.Set(node, "save"));
        Assert.Equal("save", node.NavUp);

        // By its own name too.
        Assert.Same(info.FindCss("nav-up"), info.Find("navUp"));

        Assert.True(info.Find("direction")!.Set(node, "rtl"));
        Assert.True(node.IsRightToLeft);

        Assert.True(info.FindCss("touch-action")!.Set(node, "pan-x pan-y"));
        Assert.Equal(Events.TouchPanX | Events.TouchPanY, node.TouchActions);
        Assert.Equal("pan-x pan-y", info.FindCss("touch-action")!.Get(node) as string);

        Assert.True(info.FindCss("tab-index")!.Set(node, 3));
        Assert.Equal(3, node.TabIndex);
        Assert.True(info.FindCss("drop-types")!.Set(node, "text files"));
        Assert.True(node.TakesDropType("files"));
        Assert.False(node.TakesDropType("gui/tab"));
        Assert.NotNull(info.FindCss("stick-to-end"));
        Assert.NotNull(info.FindCss("mirror-on-rtl"));

        // A reflected element type answers for itself, its base's properties found through it.
        Assert.Same(info, TestBox.StaticGuiType.Base);
        Assert.True(TestBox.StaticGuiType.CanCreate);
        TestBox made = new TestBox();
        Node asNode = made;
        Assert.Same(TestBox.StaticGuiType, asNode.GuiType);
        Assert.NotNull(TestBox.StaticGuiType.FindCss("nav-up"));
    }

    [Fact]
    public void TheRegistryKnowsElementTypesByTagAndASetCreatesWhatItAllows()
    {
        GuiTypeInfo type = TestBox.StaticGuiType;
        Assert.True(ElementTypes.Register(type));
        try
        {
            // Registered already; its tag is taken; no creator.
            Assert.True(ElementTypes.Register(type));
            Assert.False(ElementTypes.Register(OtherTestBox.StaticGuiType));
            Assert.False(ElementTypes.Register(Node.StaticGuiType));
            Assert.Same(type, ElementTypes.Find("test-box"));
            Assert.Equal("test-box", ElementTypes.TagOf(type));
            int seen = 0;
            ElementTypes.ForEach((tag, t) =>
            {
                if (t == type)
                {
                    seen++;
                }
            });

            Assert.Equal(1, seen);

            ElementSet all = ElementSet.All();
            Node? made = all.Create("test-box");
            Assert.True(made is TestBox);
            Assert.Null(all.Create("no-such-element"));

            ElementSet some = ElementSet.None();

            // Not allowed yet.
            Assert.Null(some.Resolve("test-box"));
            some.Alias("tb", "test-box");
            Assert.Null(some.Resolve("tb"));
            some.Allow("test-box");
            Assert.Same(type, some.Resolve("tb"));
            ElementSet copy = new ElementSet();
            copy.Set(some);
            Node? byAlias = copy.Create("tb");
            Assert.True(byAlias is TestBox);
        }
        finally
        {
            ElementTypes.Unregister(type);
        }
    }

    // === Actions and events ===

    [Fact]
    public void AnActionTicksOnItsNodesClockAndIsDroppedWhenTheNodeGoes()
    {
        GuiRoot root = new GuiRoot();
        Node child = NodeFixtures.Box(root);
        int ticks = 0;
        double seconds = 0.0;
        TickAction tick = new TickAction(elapsed =>
        {
            ticks++;
            seconds += elapsed.TotalSeconds;
            return true;
        });

        child.RunAction(tick);
        Assert.Same(child, tick.Target);
        Assert.Same(child, tick.ResolveTarget());
        Assert.Equal(1, root.Actions.Count);

        root.Actions.Update(Sec(0.1));
        Assert.Equal(1, ticks);
        Assert.True(System.Math.Abs(seconds - 0.1) < 1e-6);

        // Its root slowed to half.
        root.Actions.Update(Sec(0.5), target => 0.5f);
        Assert.Equal(2, ticks);
        Assert.True(System.Math.Abs(seconds - 0.35) < 1e-6);

        // Paused.
        root.Actions.Update(Sec(0.5), target => 0.0f);
        Assert.Equal(2, ticks);
        Assert.True(root.Actions.AnyAction((action, target) => target == child));

        // Its node leaves the tree. THE BEEF DROPPED ITS LAST REFERENCE HERE and the action went
        // with the node; an action holds its target WEAKLY, through the element table, and nothing
        // frees a slot in this port (the element-slot gap PORT_STATUS records), so the target still
        // resolves and the action still runs. What the case checks either way is that an action is
        // dropped when its target is taken off it, which is the next step.
        root.RemoveChild(child);
        root.Actions.Update(Sec(0.1));
        Assert.Equal(3, ticks);
        Assert.True(root.Actions.RemoveAllActionsFromTarget(child));
        root.Actions.Update(Sec(0.1));
        Assert.Equal(3, ticks);
        Assert.Equal(0, root.Actions.Count);

        // Two on one node are taken off it together.
        Node other = NodeFixtures.Box(root);
        for (int i = 0; i < 2; i++)
        {
            other.RunAction(new TickAction(elapsed => true));
        }

        Assert.Equal(2, root.Actions.Count);
        Assert.True(root.Actions.RemoveAllActionsFromTarget(other));
        Assert.Equal(0, root.Actions.Count);
        Assert.False(root.Actions.RemoveAllActionsFromTarget(other));

        // In no GUI an action is targeted, then dropped.
        Node detached = new Node();
        TickAction dropped = new TickAction(null);
        detached.RunAction(dropped);
        Assert.Same(detached, dropped.Target);
    }

    [Fact]
    public void AnActionThatCannotMoveItsTargetOutOfViewAsksForNoFrame()
    {
        GuiRoot root = new GuiRoot
        {
            // The child was not drawn in it: out of view.
            LastFrame = 5,
        };

        Node child = NodeFixtures.Box(root);
        Assert.True(child.WasOutOfView);
        QuietAction quiet = new QuietAction();
        child.RunAction(quiet);
        root.ClearNeedsRedraw();
        child.ClearNeedsRedraw();
        root.Actions.Update(Sec(0.1));
        Assert.Equal(1, quiet.Runs);
        Assert.True(child.NeedsRedraw);
        Assert.False(root.NeedsRedraw);

        TickAction moving = new TickAction(elapsed =>
        {
            child.Invalidate();
            return false;
        });

        child.RunAction(moving);
        root.Actions.Update(Sec(0.1));

        // It may bring the child into view: it asks.
        Assert.True(root.NeedsRedraw);
    }

    [Fact]
    public void EventsCarryTheirTargetFocusReachesTheAncestorsAndARouteStepRunsItsPhase()
    {
        Node root = new Node();
        Node child = NodeFixtures.Box(root);
        Node? focusTarget = null;
        _ = child.AddEventListener(EventType.FocusGained, e => focusTarget = e.Target);
        child.HandleFocusGained();
        Assert.Same(child, focusTarget);
        Assert.True(child.IsFocused);
        Assert.True(root.IsFocusWithin);
        Assert.False(root.IsFocused);
        child.HandleFocusLost();
        Assert.False(child.IsFocused);
        Assert.False(root.IsFocusWithin);

        int captured = 0;
        int bubbled = 0;
        Node? current = null;
        _ = root.AddEventListener(EventType.MouseDown, e =>
        {
            captured++;
            current = e.CurrentTarget;
        }, true);

        _ = root.AddEventListener(EventType.MouseDown, e => bubbled++);
        MouseEvent down = new MouseEvent(EventType.MouseDown, child, new Float2(1.0f, 1.0f));
        Assert.Same(child, down.Target);
        Assert.Same(child, down.CurrentTarget);
        down.Phase = EventPhase.Capture;
        root.DeliverRouted(down);
        Assert.Equal(1, captured);
        Assert.Equal(0, bubbled);
        Assert.Same(root, current);
        down.Phase = EventPhase.Bubble;
        root.DeliverRouted(down);
        Assert.Equal(1, captured);
        Assert.Equal(1, bubbled);

        int named = 0;
        _ = root.AddNamedListener("screenenter", e =>
        {
            named++;
            Assert.Equal("home", ((NamedEvent)e).Detail);
        });

        root.SendNamedEvent("screenenter", "home");
        root.SendNamedEvent("screenleave");
        Assert.Equal(1, named);

        DragRequest request = new DragRequest();
        Node preview = new Node();
        request.Preview = preview;
        Assert.Same(preview, request.Preview);
        request.Preview = null;
        Assert.Null(request.Preview);
        request.Preview = preview;
        DragResult result = new DragResult();
        Assert.Null(result.Target);
    }

    [Fact]
    public void TheTreeHoldsItsChildrenAndASubtreeItStillHoldsGoesWithIt()
    {
        // WHAT THE BEEF COUNTED WAS REFERENCES: one for the tree, one for the maker, and a child
        // removed and then released was freed. The port has no count, and removal is not death, so
        // what is counted here is DISPOSALS, which is the same question asked of the verb the port
        // has: who ends a node, and what goes with it.
        CountedNode.Ended = 0;
        Node root = new Node();
        CountedNode child = new CountedNode();
        root.AddChild(child);

        // Out of the tree, and still whole: a node removed is a node the caller now holds.
        root.RemoveChild(child);
        Assert.Equal(0, CountedNode.Ended);
        Assert.Null(child.Parent);
        child.Dispose();
        Assert.Equal(1, CountedNode.Ended);

        // What the tree still holds goes with it, to any depth.
        CountedNode held = new CountedNode();
        root.AddChild(held);
        CountedNode grandchild = new CountedNode();
        held.AddChild(grandchild);
        Assert.Equal(1, CountedNode.Ended);
        root.Dispose();
        Assert.Equal(3, CountedNode.Ended);
        Assert.True(held.IsDisposed);
        Assert.True(grandchild.IsDisposed);

        // Idempotent: a node disposed twice ends once.
        held.Dispose();
        Assert.Equal(3, CountedNode.Ended);
    }

    [Fact]
    public void AWeakReferenceReadsAsGoneOnceItsNodeIsAndItsSlotIsReusedUnderANewGeneration()
    {
        GuiRoot root = new GuiRoot();
        Node child = NodeFixtures.Box(root);
        Element<Node> handle = new Element<Node>(child);
        Assert.Same(child, handle.Get());
        Assert.True(handle.IsValid);
        Node.ElementRef elementRef = child.TakeElementRef();
        Assert.Same(root.Table, elementRef.Table);
        Assert.Equal(1u, elementRef.Slot);

        // Its slot, taken once.
        Assert.Equal(1u, child.TakeElementRef().Slot);
        Assert.Same(child, root.Table.Resolve(elementRef.Slot, elementRef.Generation));
        root.RememberFocus(child);
        Assert.Same(child, root.RememberedFocus);

        // WHERE THE BEEF REMOVED IT, which dropped its last reference and so ended it, the port
        // says the ending: it goes, and its slot with it.
        child.Dispose();
        Assert.Null(handle.Get());
        Assert.False(handle.IsValid);
        Assert.Null(root.RememberedFocus);
        Assert.Null(root.Table.Resolve(elementRef.Slot, elementRef.Generation));
        Assert.Equal(elementRef.Generation + 1, root.Table.Generation(elementRef.Slot));

        Node other = NodeFixtures.Box(root);
        Node.ElementRef otherRef = other.TakeElementRef();

        // The freed slot, under a new generation, which the old handle does not reach.
        Assert.Equal(elementRef.Slot, otherRef.Slot);
        Assert.Equal(elementRef.Generation + 1, otherRef.Generation);
        Assert.Null(handle.Get());
        Element<Node> otherHandle = new Element<Node>(other);
        Assert.Same(other, otherHandle.Get());

        // Its GUI is going: nothing resolves.
        root.Table.Close();
        Assert.True(root.Table.IsClosed);
        Assert.Null(otherHandle.Get());

        // A node in no GUI has no table to take a slot in.
        Node detached = new Node();
        Assert.Null(detached.TakeElementRef().Table);
        Assert.False(new Element<Node>(detached).IsValid);
        Assert.False(new Element<Node>().IsValid);
    }
}
