using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;
using Xunit;

using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

/// Measure and arrange: a node asks for a size within constraints and its container places it; the
/// display kinds (flex by CSS's rules, grid, stack, dock) and the out-of-flow children; sizes in
/// lengths, percentages and auto, min and max, the box sizing; visibility against display; and what
/// a change lays out again.
///
/// ALL FORTY ONE CASES OF THE BEEF SUITE.
public class LayoutEngineTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A panel styled by `style`, the last child of `parent`, which holds it.
    private static Panel PanelBox(Node parent, Action<LayoutStyle> style)
    {
        Panel panel = new Panel();
        panel.EditLayoutStyle(style);
        parent.AddChild(panel);
        return panel;
    }

    /// A panel `w` by `h` pixels, the last child of `parent`.
    private static Panel PanelFixed(Node parent, float w, float h) => PanelBox(parent, s =>
    {
        s.Width = LayoutLength.Px(w);
        s.Height = LayoutLength.Px(h);
    });

    /// A leaf that counts how often layout asks what it holds.
    private sealed class CountingLeaf : Node
    {
        public int Measures { get; set; }

        public override Float2 MeasureContent(Float2 available)
        {
            Measures++;
            return new Float2(50.0f, 20.0f);
        }
    }

    [Fact]
    public void APlainContainerIsAFlexColumnItsChildrenStackAndStretchAcross()
    {
        Bed bed = new Bed();
        Node page = NodeFixtures.Box(bed.Root);
        page.Padding = new Thickness(10.0f);
        Node a = NodeFixtures.Box(page, s => s.Height = LayoutLength.Px(30.0f));
        Node b = NodeFixtures.Box(page, s => s.Height = LayoutLength.Px(50.0f));
        _ = bed.Layout();

        // Stretched across the root; as tall as what it holds.
        NodeFixtures.CheckRect(page, 0, 0, 400, 100);
        NodeFixtures.CheckRect(a, 10, 10, 380, 30);
        NodeFixtures.CheckRect(b, 10, 40, 380, 50);
    }

    [Fact]
    public void AnAutoSizedContainerIsAsBigAsItsChildrenAndItsChrome()
    {
        Bed bed = new Bed();
        Node holder = NodeFixtures.Box(bed.Root, s =>
        {
            // Out of flow: sized by its content, not stretched.
            s.Placement = Position.Absolute;
            s.Direction = FlexDirection.Row;
            s.ColumnGap = 5.0f;
        });

        holder.Padding = new Thickness(4.0f);
        _ = NodeFixtures.Fixed(holder, 40.0f, 20.0f);
        _ = NodeFixtures.Fixed(holder, 60.0f, 30.0f);
        _ = bed.Layout();
        Assert.True(Near(holder.Size.X, 4 + 40 + 5 + 60 + 4));
        Assert.True(Near(holder.Size.Y, 4 + 30 + 4));
    }

    /// The x of a and b, then their y, in a 100-high row justified and aligned so.
    private static float[] Row(Justify justify, Align align)
    {
        Bed bed = new Bed();
        Node line = NodeFixtures.Box(bed.Root, s =>
        {
            s.Height = LayoutLength.Px(100.0f);
            s.Direction = FlexDirection.Row;
            s.JustifyContent = justify;
            s.AlignItems = align;
        });

        Node a = NodeFixtures.Fixed(line, 100.0f, 20.0f);
        Node b = NodeFixtures.Fixed(line, 100.0f, 40.0f);
        _ = bed.Layout();
        return [a.Position.X, b.Position.X, a.Position.Y, b.Position.Y];
    }

    [Fact]
    public void FlexRowsJustifyAndAlignTheirItems()
    {
        float[] start = Row(Justify.Start, Align.Start);
        Assert.True(Near(start[0], 0.0f));
        Assert.True(Near(start[1], 100.0f));
        float[] between = Row(Justify.SpaceBetween, Align.Center);
        Assert.True(Near(between[1], 300.0f));

        // (100 - 20) / 2.
        Assert.True(Near(between[2], 40.0f));
        Assert.True(Near(between[3], 30.0f));
        float[] end = Row(Justify.End, Align.End);
        Assert.True(Near(end[0], 200.0f));
        Assert.True(Near(end[2], 80.0f));
        float[] evenly = Row(Justify.SpaceEvenly, Align.Start);

        // A third of 200, on the pixel grid.
        Assert.True(Near(evenly[0], 67.0f));
        float[] center = Row(Justify.Center, Align.Start);
        Assert.True(Near(center[0], 100.0f));
    }

    [Fact]
    public void GrowSharesFreeSpaceShrinkTakesAnOverflowStoppingAtAMinimum()
    {
        Bed bed = new Bed();
        Node line = NodeFixtures.Box(bed.Root, s =>
        {
            s.Height = LayoutLength.Px(40.0f);
            s.Direction = FlexDirection.Row;
        });

        Node a = NodeFixtures.Box(line, s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Grow = 1.0f;
        });

        Node b = NodeFixtures.Box(line, s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Grow = 3.0f;
        });

        _ = bed.Layout();

        // 200 free: a quarter.
        Assert.True(Near(a.Size.X, 150.0f));
        Assert.True(Near(b.Size.X, 250.0f));

        a.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Grow = 0.0f;
            s.MinWidth = LayoutLength.Px(280.0f);
        });

        b.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Grow = 0.0f;
        });

        _ = bed.Layout();

        // Its share would take it to 200.
        Assert.True(Near(a.Size.X, 280.0f));
        Assert.True(Near(b.Size.X, 120.0f));
        b.EditLayoutStyle(s => s.Shrink = 0.0f);
        _ = bed.Layout();

        // Does not shrink: the line overflows.
        Assert.True(Near(b.Size.X, 300.0f));
    }

    [Fact]
    public void AWidthOfItsOwnHoldsWithNoRoomAnItemShrinksNoNarrowerThanAFixedChild()
    {
        // Measured with no room (its min-content), a node with a width keeps it: the room limits an
        // auto size, not one its style gives, unless the container fixes the size exactly.
        Node lone = new Node();
        lone.EditLayoutStyle(s => s.Width = LayoutLength.Px(120.0f));
        LayoutConstraints none = new LayoutConstraints
        {
            Min = new Float2(0.0f, 0.0f),
            Max = new Float2(0.0f, LayoutConstraints.Unbounded),
        };

        Assert.True(Near(lone.Measure(none).X, 120.0f));
        Assert.True(Near(
            lone.Measure(LayoutConstraints.Tight(
                new Float2(50.0f, 20.0f), new Float2(-1.0f, -1.0f))).X,
            50.0f));

        Bed bed = new Bed();
        Node line = NodeFixtures.Box(bed.Root, s =>
        {
            s.Height = LayoutLength.Px(40.0f);
            s.Direction = FlexDirection.Row;
        });

        // Auto width: its content's.
        Node a = NodeFixtures.Box(line);
        _ = NodeFixtures.Fixed(a, 150.0f, 20.0f);
        Node b = NodeFixtures.Box(line, s => s.Width = LayoutLength.Px(400.0f));
        _ = bed.Layout();

        // Its automatic minimum: the fixed child; the overflow all b's.
        Assert.True(Near(a.Size.X, 150.0f));
        Assert.True(Near(b.Size.X, 250.0f));
    }

    [Fact]
    public void FlexWrapsIntoLinesReverseAndOrderChangeTheSequence()
    {
        Bed bed = new Bed();
        Node flow = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Wrap = FlexWrap.Wrap;
            s.ColumnGap = 10.0f;
            s.RowGap = 10.0f;
            s.AlignContent = Justify.Start;
        });

        List<Node> cells = [];
        for (int i = 0; i < 5; i++)
        {
            cells.Add(NodeFixtures.Fixed(flow, 120.0f, 30.0f));
        }

        _ = bed.Layout();

        // Three fit in 400 with the gaps.
        NodeFixtures.CheckRect(cells[2], 260, 0, 120, 30);
        NodeFixtures.CheckRect(cells[3], 0, 40, 120, 30);

        Bed second = new Bed();
        Node row = NodeFixtures.Box(second.Root, s =>
        {
            s.Direction = FlexDirection.RowReverse;
            s.Height = LayoutLength.Px(30.0f);
        });

        Node first = NodeFixtures.Fixed(row, 50.0f, 30.0f);
        Node last = NodeFixtures.Fixed(row, 50.0f, 30.0f);
        _ = second.Layout();
        Assert.True(Near(first.Position.X, 350.0f));
        Assert.True(Near(last.Position.X, 300.0f));

        // After the other, so first from the end... last.
        first.EditLayoutStyle(s => s.Order = 1);
        _ = second.Layout();
        Assert.True(Near(first.Position.X, 300.0f));
    }

    [Fact]
    public void MarginsPercentagesMinAndMaxAndTheBoxSizing()
    {
        Bed bed = new Bed();
        Node page = NodeFixtures.Box(bed.Root, s => s.AlignItems = Align.Start);
        Node half = NodeFixtures.Box(page, s =>
        {
            s.Width = LayoutLength.Percent(50.0f);
            s.Height = LayoutLength.Px(20.0f);
            s.Margin = new Thickness(5.0f, 6.0f, 0.0f, 4.0f);
        });

        Node capped = NodeFixtures.Box(page, s =>
        {
            s.Width = LayoutLength.Percent(100.0f);
            s.MaxWidth = LayoutLength.Px(150.0f);
            s.Height = LayoutLength.Px(10.0f);
        });

        Node content = NodeFixtures.Box(page, s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(10.0f);
            s.Sizing = BoxSizing.ContentBox;
        });

        content.Padding = new Thickness(10.0f);
        _ = bed.Layout();
        NodeFixtures.CheckRect(half, 5, 6, 200, 20);
        Assert.True(Near(capped.Position.Y, 6 + 20 + 4));
        Assert.True(Near(capped.Size.X, 150.0f));

        // Its width is the content's: padding outside.
        Assert.True(Near(content.Size.X, 120.0f));
        Assert.True(Near(content.Size.Y, 30.0f));
    }

    [Fact]
    public void GridTracksOfLengthsFrAndAutoItemsFlowSpanAndSitWhereTold()
    {
        Bed bed = new Bed();
        Node grid = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Grid;
            s.Columns.Add(GridTrack.Fixed(100.0f));
            s.Columns.Add(GridTrack.Flex(1.0f));
            s.Columns.Add(GridTrack.Flex(2.0f));
            s.ColumnGap = 10.0f;
            s.RowGap = 5.0f;
            s.AlignItems = Align.Start;
        });

        Node a = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(20.0f));
        Node b = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(30.0f));
        Node c = NodeFixtures.Box(grid, s => s.Height = LayoutLength.Px(20.0f));
        Node wide = NodeFixtures.Box(grid, s =>
        {
            s.Height = LayoutLength.Px(10.0f);
            s.Column.Span = 2;
        });

        Node placed = NodeFixtures.Box(grid, s =>
        {
            s.Height = LayoutLength.Px(10.0f);
            s.Column.Start = 1;
            s.Row.Start = 3;
        });

        _ = bed.Layout();

        // 400 - 100 - 20 gaps = 280 for 3fr: 93.33 and 186.67, edges on whole pixels.
        NodeFixtures.CheckRect(a, 0, 0, 100, 20);
        Assert.True(Near(b.Position.X, 110.0f));

        // 110 to 203.33.
        Assert.True(Near(b.Size.X, 93.0f));
        Assert.True(Near(c.Position.X, 213.0f));

        // The first row as tall as its tallest.
        Assert.True(Near(wide.Position.Y, 30.0f + 5.0f));
        Assert.True(Near(wide.Size.X, 203.0f));
        Assert.True(Near(placed.Position.X, 0.0f));
        Assert.True(Near(placed.Position.Y, 35.0f + 10.0f + 5.0f));
    }

    [Fact]
    public void AStackLaysItsChildrenOverEachOtherEachAlignedOnItsOwn()
    {
        Bed bed = new Bed();
        Node stack = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Stack;
            s.Height = LayoutLength.Px(200.0f);
        });

        Node fill = NodeFixtures.Box(stack);
        Node corner = NodeFixtures.Box(stack, s =>
        {
            s.Width = LayoutLength.Px(50.0f);
            s.Height = LayoutLength.Px(20.0f);
            s.JustifySelf = Align.End;
            s.AlignSelf = Align.End;
        });

        Node middle = NodeFixtures.Box(stack, s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(40.0f);
            s.JustifySelf = Align.Center;
            s.AlignSelf = Align.Center;
        });

        _ = bed.Layout();
        NodeFixtures.CheckRect(fill, 0, 0, 400, 200);
        NodeFixtures.CheckRect(corner, 350, 180, 50, 20);
        NodeFixtures.CheckRect(middle, 150, 80, 100, 40);
    }

    [Fact]
    public void DockPutsChildrenToTheSidesInOrderAndTheFillTakesTheRest()
    {
        Bed bed = new Bed();
        Node dock = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Dock;
            s.Height = LayoutLength.Px(300.0f);
        });

        Node top = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Top;
            s.Height = LayoutLength.Px(30.0f);
        });

        Node left = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Left;
            s.Width = LayoutLength.Px(80.0f);
        });

        Node bottom = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Bottom;
            s.Height = LayoutLength.Px(20.0f);
        });

        Node right = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Right;
            s.Width = LayoutLength.Px(40.0f);
        });

        Node fill = NodeFixtures.Box(dock);
        _ = bed.Layout();
        NodeFixtures.CheckRect(top, 0, 0, 400, 30);
        NodeFixtures.CheckRect(left, 0, 30, 80, 270);
        NodeFixtures.CheckRect(bottom, 80, 280, 320, 20);
        NodeFixtures.CheckRect(right, 360, 30, 40, 250);
        NodeFixtures.CheckRect(fill, 80, 30, 280, 250);
    }

    [Fact]
    public void OutOfFlowByItsInsetsPlacedFromCodeRelativeMovesItAlone()
    {
        Bed bed = new Bed();
        Node page = NodeFixtures.Box(bed.Root, s => s.Height = LayoutLength.Px(300.0f));
        Node first = NodeFixtures.Box(page, s => s.Height = LayoutLength.Px(30.0f));
        Node banner = NodeFixtures.Box(page, s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(20.0f);
            s.Right = LayoutLength.Px(20.0f);
            s.Bottom = LayoutLength.Px(10.0f);
            s.Height = LayoutLength.Px(40.0f);
        });

        Node second = NodeFixtures.Box(page, s =>
        {
            s.Height = LayoutLength.Px(30.0f);
            s.Placement = Position.Relative;
            s.Left = LayoutLength.Px(15.0f);
        });

        Node third = NodeFixtures.Box(page, s => s.Height = LayoutLength.Px(30.0f));
        _ = bed.Layout();

        // Left and right stretch it; bottom places it.
        NodeFixtures.CheckRect(banner, 20, 250, 360, 40);

        // The banner takes no space.
        Assert.True(Near(second.Position.Y, 30.0f));
        Assert.True(Near(second.Position.X, 15.0f));

        // Its sibling where it was.
        Assert.True(Near(third.Position.X, 0.0f));
        Assert.True(Near(third.Position.Y, 60.0f));

        // From code: out of the flow, at that place.
        first.Position = new Float2(200.0f, 100.0f);
        _ = bed.Layout();
        Assert.True(Near(first.Position.X, 200.0f));

        // The others closed the gap.
        Assert.True(Near(second.Position.Y, 0.0f));
    }

    [Fact]
    public void HiddenKeepsItsPlaceNotDisplayedTakesNoneAndComesBackAsItWas()
    {
        Bed bed = new Bed();
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Grid;
            s.Columns.Add(GridTrack.Fixed(50.0f));
            s.Columns.Add(GridTrack.Fixed(50.0f));
        });

        Node a = NodeFixtures.Fixed(row, 50.0f, 20.0f);
        Node b = NodeFixtures.Fixed(row, 50.0f, 20.0f);
        Node c = NodeFixtures.Fixed(row, 50.0f, 20.0f);
        a.Visible = false;
        _ = bed.Layout();

        // a still holds the first cell.
        Assert.True(Near(b.Position.X, 50.0f));
        a.Displayed = false;
        _ = bed.Layout();
        Assert.True(Near(b.Position.X, 0.0f));
        Assert.True(Near(c.Position.X, 50.0f));
        row.Displayed = false;
        row.Displayed = true;
        Assert.Equal(Display.Grid, row.LayoutStyle.Kind);
    }

    [Fact]
    public void AChangeLaysOutWhatItAffectsAFixedSizeBoxStopsIt()
    {
        Bed bed = new Bed();
        Node outer = NodeFixtures.Box(bed.Root, s => s.Placement = Position.Absolute);
        Node inner = NodeFixtures.Box(outer);
        Node leaf = NodeFixtures.Fixed(inner, 30.0f, 30.0f);
        _ = bed.Layout();
        Assert.True(Near(outer.Size.Y, 30.0f));
        leaf.Size = new Float2(30.0f, 70.0f);
        _ = bed.Layout();

        // Up through the auto-sized containers.
        Assert.True(Near(outer.Size.Y, 70.0f));
        inner.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        _ = bed.Layout();
        leaf.Size = new Float2(30.0f, 40.0f);
        uint count = bed.Layout();

        // inner's size held: outer untouched.
        Assert.True(Near(outer.Size.Y, 100.0f));

        // inner, and the leaf at its new size.
        Assert.True(count <= 2);

        // Nothing waiting: nothing laid out.
        Assert.Equal(0u, bed.Layout());
    }

    /// Three equal items across a 100-unit row at `scale`: every edge whole in device pixels.
    private static void CheckEdgesAtScale(float scale)
    {
        Bed bed = new Bed(400.0f, 300.0f);
        bed.Root.SetDisplayScale(scale);
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(10.3f);
        });

        row.Padding = new Thickness(0.3f, 0.0f, 0.0f, 0.0f);
        Node[] cells = new Node[3];
        for (int i = 0; i < 3; i++)
        {
            cells[i] = NodeFixtures.Box(row, s => s.Grow = 1.0f);
        }

        _ = bed.Layout();
        bool Whole(float v) => Near(CoreMath.Round(v * scale), v * scale);
        float x = cells[0].Position.X;
        foreach (Node cell in cells)
        {
            Assert.True(Whole(cell.Position.X), $"scale {scale}");
            Assert.True(Whole(cell.Size.X), $"scale {scale}");
            Assert.True(Whole(cell.Size.Y), $"scale {scale}");

            // Meets its neighbour.
            Assert.True(Near(cell.Position.X, x), $"scale {scale}");
            x += cell.Size.X;
        }

        Assert.True(Whole(row.Size.Y), $"scale {scale}");
        Assert.True(Near(row.PixelScale, scale), $"scale {scale}");
    }

    [Fact]
    public void ArrangedEdgesRoundToTheDeviceGridAtScales1And125And2()
    {
        // Three equal items across 100 units: edges at 33.33 and 66.67. Each edge rounds on its
        // own, so neighbours still meet and the widths add up; in device pixels every edge is
        // whole.
        float[] scales = [1.0f, 1.25f, 2.0f];
        foreach (float scale in scales)
        {
            CheckEdgesAtScale(scale);
        }
    }

    [Fact]
    public void ANewDisplayScaleLaysTheWholeTreeOutAgainOnItsGrid()
    {
        Bed bed = new Bed(400.0f, 300.0f);
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Width = LayoutLength.Px(100.0f);
        });

        Node inner = NodeFixtures.Box(row, s =>
        {
            s.Width = LayoutLength.Px(50.0f);
            s.Height = LayoutLength.Px(10.0f);
        });

        Node leaf = NodeFixtures.Box(inner, s =>
        {
            s.Width = LayoutLength.Px(10.3f);
            s.Height = LayoutLength.Px(4.0f);
        });

        _ = bed.Layout();
        Assert.True(Near(leaf.Size.X, 10.0f));
        bed.Root.SetDisplayScale(2.0f);
        _ = bed.Layout();
        Assert.True(Near(leaf.PixelScale, 2.0f));

        // 20.6 device pixels round to 21.
        Assert.True(Near(leaf.Size.X, 10.5f));
    }

    [Fact]
    public void ARowsItemThatDoesNotStretchIsAsTallAsItsContentOverflowingAShortRow()
    {
        Bed bed = new Bed();
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Height = LayoutLength.Px(50.0f);
            s.AlignItems = Align.Start;
        });

        Node column = NodeFixtures.Box(row);
        _ = NodeFixtures.Fixed(column, 40.0f, 30.0f);
        _ = NodeFixtures.Fixed(column, 40.0f, 30.0f);
        Node c = NodeFixtures.Fixed(column, 40.0f, 30.0f);
        _ = bed.Layout();

        // Not squeezed into the row's 50.
        Assert.True(Near(column.Size.Y, 90.0f));
        Assert.True(Near(c.Position.Y, 60.0f));
        Assert.True(Near(c.Size.Y, 30.0f));

        // Stretched, it is the row's height.
        row.EditLayoutStyle(s => s.AlignItems = Align.Stretch);
        _ = bed.Layout();
        Assert.True(Near(column.Size.Y, 50.0f));
    }

    [Fact]
    public void DeepNestingMeasuresEachNodeABoundedNumberOfTimesNotTwicePerLevel()
    {
        // Each flex level measures its item for the base size and again at the size resolved; with
        // a one-entry measure cache that doubled per level (30 levels: about a billion measures).
        Bed bed = new Bed();
        Node at = bed.Root;
        for (int i = 0; i < 30; i++)
        {
            Node level = NodeFixtures.Box(at);
            level.Padding = new Thickness(1.0f);
            at = level;
        }

        CountingLeaf leaf = new CountingLeaf();
        at.AddChild(leaf);
        _ = bed.Layout();
        Assert.True(leaf.Measures <= 8);

        // Stretched across each level.
        Assert.True(Near(leaf.Size.X, 400.0f - (2.0f * 30.0f)));
        Assert.True(Near(leaf.Size.Y, 20.0f));
    }

    [Fact]
    public void AWrappingRowInAColumnIsAsTallAsItsLinesAtTheWidthItGets()
    {
        // Six items of 80 in a row 300 wide wrap to two lines (three on each): the row is two lines
        // tall, and what follows it in the column comes after both.
        Bed bed = new Bed(300.0f, 400.0f);
        Node column = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Column;
            s.Width = LayoutLength.Px(300.0f);
        });

        Node row = NodeFixtures.Box(column, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Wrap = FlexWrap.Wrap;
        });

        for (int i = 0; i < 6; i++)
        {
            _ = NodeFixtures.Fixed(row, 80.0f, 20.0f);
        }

        Node after = NodeFixtures.Fixed(column, 50.0f, 10.0f);
        _ = bed.Layout();
        Assert.True(Near(row.Size.Y, 40.0f));
        Assert.True(Near(after.Position.Y, 40.0f));
    }

    [Fact]
    public void AWrappingRowWhoseItemsGrowAfterALayoutWrapsAndGrowsWithThem()
    {
        // The inspector's toggles get their font after they are first laid out: narrow first (one
        // line), then 447 in all in 440 (two lines). The row must grow to both lines.
        Bed bed = new Bed(600.0f, 600.0f);
        Node scroller = NodeFixtures.Box(bed.Root, s =>
        {
            s.Width = LayoutLength.Px(448.0f);
            s.Height = LayoutLength.Px(300.0f);
            s.OverflowX = Overflow.Hidden;
            s.OverflowY = Overflow.Auto;
        });

        Node column = NodeFixtures.Box(scroller, s => s.Direction = FlexDirection.Column);
        column.Padding = new Thickness(4.0f);
        Node row = NodeFixtures.Box(column, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Wrap = FlexWrap.Wrap;
            s.ColumnGap = 8.0f;
            s.RowGap = 8.0f;
        });

        List<Node> items = [];
        for (int i = 0; i < 6; i++)
        {
            items.Add(NodeFixtures.Fixed(row, 30.0f, 48.0f));
        }

        Node after = NodeFixtures.Fixed(column, 50.0f, 10.0f);
        _ = bed.Layout();
        Assert.True(Near(row.Size.Y, 48.0f));
        float[] widths = [57.0f, 58.0f, 57.0f, 93.0f, 71.0f, 71.0f];
        for (int i = 0; i < 6; i++)
        {
            items[i].Size = new Float2(widths[i], 48.0f);
        }

        _ = bed.Layout();
        Assert.True(Near(row.Size.Y, 48.0f + 8.0f + 48.0f));
        Assert.True(Near(after.Position.Y, 4.0f + 104.0f));
    }

    [Fact]
    public void EachLineOfAWrappingRowIsAsTallAsItsOwnItemsNotAsTheWholeRow()
    {
        // Two lines of items 20 tall with a gap of 8: the row is 48 tall; the second line starts at
        // 28 and stretched items are 20 tall (CSS gives a line the container's whole cross size
        // only when the container is single-line).
        Bed bed = new Bed(600.0f, 600.0f);
        Node row = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Wrap = FlexWrap.Wrap;
            s.ColumnGap = 8.0f;
            s.RowGap = 8.0f;
            s.Width = LayoutLength.Px(100.0f);
        });

        List<Node> items = [];
        for (int i = 0; i < 4; i++)
        {
            items.Add(NodeFixtures.Box(row, s =>
            {
                s.Width = LayoutLength.Px(40.0f);
                s.MinHeight = LayoutLength.Px(20.0f);
            }));
        }

        _ = bed.Layout();
        Assert.True(Near(row.Size.Y, 48.0f));
        Assert.True(Near(items[0].Size.Y, 20.0f));
        Assert.True(Near(items[2].Position.Y, 28.0f));
        Assert.True(Near(items[2].Size.Y, 20.0f));
    }

    [Fact]
    public void ASingleLineRowMeasuredUnderAHeightLimitIsAsTallAsItsContentNotTheLimit()
    {
        // A checkbox is such a row (its box and its label): asked its height with room for 48 it
        // said 48, so a wrapping row of them made each line 48 tall and the second line fell out.
        Bed bed = new Bed(600.0f, 600.0f);
        Node row = NodeFixtures.Box(bed.Root, s => s.Direction = FlexDirection.Row);
        _ = NodeFixtures.Fixed(row, 20.0f, 20.0f);
        _ = NodeFixtures.Fixed(row, 30.0f, 13.0f);
        LayoutConstraints limit = new LayoutConstraints
        {
            Max = new Float2(100.0f, 48.0f),
        };

        Assert.True(Near(row.Measure(limit).Y, 20.0f));

        // Told its height exactly, it takes it.
        Assert.True(Near(
            row.Measure(LayoutConstraints.Tight(
                new Float2(100.0f, 48.0f), new Float2(-1.0f, -1.0f))).Y,
            48.0f));
    }

    [Fact]
    public void ADocksFillTakesWhatEverySideLeftWhereverItStandsAmongThem()
    {
        Bed bed = new Bed();
        Node dock = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Dock;
            s.Height = LayoutLength.Px(300.0f);
        });

        // First, though it fills.
        Node fill = NodeFixtures.Box(dock);
        Node left = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Left;
            s.Width = LayoutLength.Px(80.0f);
        });

        Node top = NodeFixtures.Box(dock, s =>
        {
            s.DockSide = Dock.Top;
            s.Height = LayoutLength.Px(30.0f);
        });

        _ = bed.Layout();
        NodeFixtures.CheckRect(left, 0, 0, 80, 300);
        NodeFixtures.CheckRect(top, 80, 0, 320, 30);

        // Not under the sides.
        NodeFixtures.CheckRect(fill, 80, 30, 320, 270);
    }

    [Fact]
    public void ASheetsInsetsAreFromInsideTheBorderAPositionCodeGivesIsInTheBox()
    {
        Bed bed = new Bed();
        Node holder = NodeFixtures.Box(bed.Root, s =>
        {
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        NodeBox box5 = new NodeBox
        {
            BorderWidths = new BorderWidths(5.0f),
        };

        holder.SetBox(box5);
        Node styled = NodeFixtures.Box(holder, s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(10.0f);
            s.Top = LayoutLength.Px(10.0f);
            s.Width = LayoutLength.Px(20.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        Node placed = NodeFixtures.Fixed(holder, 20.0f, 20.0f);
        placed.Position = new Float2(10.0f, 10.0f);
        _ = bed.Layout();

        // 10 inside the 5-wide border, then where code put it.
        NodeFixtures.CheckRect(styled, 15, 15, 20, 20);
        NodeFixtures.CheckRect(placed, 10, 10, 20, 20);
    }

    /// A position that is not a number (a projection before the screen has a size) is no place:
    /// written once, the node keeps where it was, its size and its children's stay numbers, and
    /// the next sane position lays it out as if the bad one had never come.
    [Fact]
    public void ANonFinitePositionLeavesTheLayoutWhole()
    {
        Bed bed = new Bed();
        Node holder = NodeFixtures.Box(bed.Root, s =>
        {
            s.Width = LayoutLength.Px(300.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        Node placed = NodeFixtures.Box(holder, s => s.Width = LayoutLength.Px(40.0f));
        Node inner = NodeFixtures.Fixed(placed, 30.0f, 12.0f);
        placed.Position = new Float2(10.0f, 10.0f);
        _ = bed.Layout();
        NodeFixtures.CheckRect(placed, 10, 10, 40, 12);

        placed.Position = new Float2(float.NaN, 5.0f);
        _ = bed.Layout();
        NodeFixtures.CheckRect(placed, 10, 10, 40, 12);
        placed.Position = new Float2(float.PositiveInfinity, float.NaN);
        _ = bed.Layout();
        NodeFixtures.CheckRect(placed, 10, 10, 40, 12);
        Assert.True(float.IsFinite(inner.Size.X) && float.IsFinite(inner.Size.Y));

        placed.Position = new Float2(20.0f, 30.0f);
        _ = bed.Layout();
        NodeFixtures.CheckRect(placed, 20, 30, 40, 12);
        NodeFixtures.CheckRect(inner, 0, 0, 30, 12);
    }

    /// A rectangle a layout hands down with a coordinate that is not a number places nothing
    /// there: the node takes no size of NaN, which would never compare equal and lay its children
    /// out wrong every frame after.
    [Fact]
    public void ANonFiniteRectangleArrangesToNoSize()
    {
        Bed bed = new Bed();
        Node node = NodeFixtures.Fixed(bed.Root, 30.0f, 12.0f);
        _ = bed.Layout();
        node.Arrange(new Rect(float.NaN, 0.0f, 30.0f, float.NaN));
        Assert.True(float.IsFinite(node.Position.X) && float.IsFinite(node.Position.Y));
        Assert.True(float.IsFinite(node.Size.X) && float.IsFinite(node.Size.Y));
    }

    [Fact]
    public void FitContentIsAsWideAsWhatItHoldsNotStretchedAcross()
    {
        Bed bed = new Bed();

        // A column stretches its children across.
        Node column = NodeFixtures.Box(bed.Root);
        Node fit = NodeFixtures.Box(column,
            s => s.Width = new LayoutLength(LayoutLengthKind.FitContent, 0.0f));

        _ = NodeFixtures.Fixed(fit, 60.0f, 20.0f);
        _ = bed.Layout();
        Assert.True(Near(fit.Size.X, 60.0f));
    }

    [Fact]
    public void ZIndexOrdersSiblingsForDrawingAndThePointerElseTheyStandAsTheyAre()
    {
        Bed bed = new Bed();
        Node stack = NodeFixtures.Box(bed.Root, s =>
        {
            s.Kind = Display.Stack;
            s.Width = LayoutLength.Px(100.0f);
            s.Height = LayoutLength.Px(100.0f);
        });

        Node under = NodeFixtures.Fixed(stack, 100.0f, 100.0f);
        Node over = NodeFixtures.Fixed(stack, 100.0f, 100.0f);
        _ = bed.Layout();

        // The later stands on top.
        Assert.Same(over, bed.Root.OverFind(new Float2(50.0f, 50.0f)));
        under.EditLayoutStyle(s => s.ZIndex = 1);
        _ = bed.Layout();

        // Raised above its sibling.
        Assert.Same(under, bed.Root.OverFind(new Float2(50.0f, 50.0f)));
        List<Node> order = [];
        stack.ChildrenInPaintOrder(order);
        Assert.Equal(2, order.Count);

        // Drawn last.
        Assert.Same(under, order[1]);
    }

    [Fact]
    public void ASheetsDisplayFlexGridAndSizePropertiesReachTheLayout()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel grid = new Panel();
        grid.AddClass("cards");
        root.AddChild(grid);
        List<Panel> cards = [];
        for (int i = 0; i < 4; i++)
        {
            Panel card = new Panel();
            card.AddClass("card");
            grid.AddChild(card);
            cards.Add(card);
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: grid; grid-template-columns: repeat(2, 1fr); gap: 10px 20px;"
            + " padding: 10px; }.card { height: 40px; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal(Display.Grid, grid.LayoutStyle.Kind);
        Assert.Equal(2, grid.LayoutStyle.Columns.Count);

        // (380 - 20) / 2 a column.
        Assert.True(Near(cards[1].Position.X, 10.0f + 180.0f + 20.0f));
        Assert.True(Near(cards[1].Position.Y, 10.0f));
        Assert.True(Near(cards[2].Position.X, 10.0f));
        Assert.True(Near(cards[2].Position.Y, 10.0f + 40.0f + 10.0f));

        StyleSheet flexSheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: flex; flex-flow: row wrap; }"
            + " .card { flex: 1; width: 25%; min-width: 50px; }", flexSheet);

        StyleManager flex = new StyleManager(flexSheet);
        flex.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal(FlexDirection.Row, grid.LayoutStyle.Direction);
        Assert.Equal(FlexWrap.Wrap, grid.LayoutStyle.Wrap);
        Assert.True(Near(cards[0].LayoutStyle.Grow, 1.0f));
        Assert.Equal(LayoutLengthKind.Percent, cards[0].LayoutStyle.Width.Kind);
    }

    [Fact]
    public void RepeatAutoFillMakesAsManyColumnsAsTheWidthHoldsWhichShareWhatIsLeft()
    {
        // The grid's content is 380 inside its padding.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel grid = new Panel();
        grid.AddClass("cards");
        root.AddChild(grid);
        List<Panel> cards = [];
        for (int i = 0; i < 5; i++)
        {
            Panel card = new Panel();
            card.AddClass("card");
            grid.AddChild(card);
            cards.Add(card);
        }

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(100px, 1fr));"
            + " gap: 10px; padding: 10px; }.card { height: 40px; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal(0, grid.LayoutStyle.ColumnsRepeatAt);
        Assert.Equal(1, grid.LayoutStyle.ColumnsRepeatSize);

        // Three columns of at least 100 and two gaps of 10 fit in 380, four do not; the three share
        // the rest: (380 - 20) / 3 each.
        float column = (380.0f - 20.0f) / 3.0f;
        Assert.True(Near(cards[0].Size.X, column));
        Assert.True(Near(cards[2].Position.X, 10.0f + (2.0f * (column + 10.0f))));

        // The last row starts at the first column, its cards as wide as the rows above.
        Assert.True(Near(cards[3].Position.X, 10.0f));
        Assert.True(Near(cards[3].Position.Y, 10.0f + 40.0f + 10.0f));
        Assert.True(Near(cards[4].Size.X, column));

        // Narrower, fewer columns; never fewer than one. 230 inside: two of 100 and a gap.
        root.Size = new Float2(250.0f, 300.0f);
        _ = root.UpdateLayout();
        Assert.True(Near(cards[1].Position.Y, 10.0f));
        Assert.True(Near(cards[2].Position.Y, 60.0f));
        root.Size = new Float2(60.0f, 300.0f);
        _ = root.UpdateLayout();
        Assert.True(Near(cards[1].Position.X, 10.0f), "one column, under the first");

        // Fixed tracks beside the repeat count against the width; a size to count with is required,
        // and rows take no auto repeat.
        StyleSheet mixedSheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: grid; grid-template-columns: 60px repeat(auto-fill, 50px); gap: 0;"
            + " padding: 0; }", mixedSheet);

        StyleManager mixed = new StyleManager(mixedSheet);
        root.Size = new Float2(400.0f, 300.0f);
        mixed.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal(1, grid.LayoutStyle.ColumnsRepeatAt);
        Assert.True(Near(cards[4].Position.X, 60.0f + (3.0f * 50.0f)),
            "60 + 6 x 50 = 360 fit, a seventh does not");

        StyleSheet refusedSheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { grid-template-columns: repeat(auto-fill, 1fr);"
            + " grid-template-rows: repeat(auto-fill, 40px); }", refusedSheet);

        StyleManager refused = new StyleManager(refusedSheet);
        refused.ApplyTree(root);
        Assert.Equal(-1, grid.LayoutStyle.ColumnsRepeatAt);
        Assert.Empty(grid.LayoutStyle.Columns);
        Assert.Empty(grid.LayoutStyle.Rows);
    }

    [Fact]
    public void AspectRatioGivesTheAutoSideFromTheOtherStretchedOrGiven()
    {
        // A column 400 wide: its children stretch across, with room to stand at their sizes.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 800.0f);
        static Panel Add(Node parent, string cls)
        {
            Panel panel = new Panel();
            panel.AddClass(cls);
            parent.AddChild(panel);
            return panel;
        }

        Panel column = Add(root, "column");
        Panel stretched = Add(column, "wide");
        Panel sized = Add(column, "sized");
        Panel row = Add(column, "row");
        Panel tall = Add(row, "tall");
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".column { width: 400px; } .wide { aspect-ratio: 16 / 9; }"
            + " .sized { width: 160px; aspect-ratio: 16/9; align-self: start; }"
            + ".row { flex-direction: row; align-items: start; }"
            + " .tall { height: 90px; aspect-ratio: 2; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(stretched.LayoutStyle.AspectRatio, 16.0f / 9.0f));
        Assert.True(Near(stretched.Size.X, 400.0f));
        Assert.True(Near(stretched.Size.Y, 225.0f), "the stretch's width, at 16:9");
        Assert.True(Near(sized.Size.Y, 90.0f));
        Assert.True(Near(tall.Size.X, 180.0f), "the height given, twice as wide");

        // The ratio of the content box when the sizing says so: 16 + 9 inside 8px of padding a
        // side.
        StyleSheet contentSheet = new StyleSheet();
        CSSParser.Parse(
            ".column { width: 400px; } .sized { width: 176px; padding: 8px;"
            + " box-sizing: content-box; aspect-ratio: 16 / 9; align-self: start; }", contentSheet);

        StyleManager content = new StyleManager(contentSheet);
        content.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(sized.Size.X, 192.0f));
        Assert.True(Near(sized.Size.Y, 99.0f + 16.0f));

        StyleSheet noneSheet = new StyleSheet();
        CSSParser.Parse(
            ".wide { aspect-ratio: auto; } .sized { aspect-ratio: 0 / 1; }"
            + " .tall { aspect-ratio: -2; }", noneSheet);

        StyleManager none = new StyleManager(noneSheet);
        none.ApplyTree(root);
        Assert.Equal(0.0f, stretched.LayoutStyle.AspectRatio);
        Assert.Equal(0.0f, sized.LayoutStyle.AspectRatio);
        Assert.Equal(0.0f, tall.LayoutStyle.AspectRatio);
    }

    [Fact]
    public void PercentageMarginsPaddingAndGapsAreOfTheContainersContentSizeAsCSSs()
    {
        // 400 wide.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel row = PanelBox(root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Start;
        });

        Panel a = PanelFixed(row, 50.0f, 20.0f);
        Panel b = PanelFixed(row, 50.0f, 20.0f);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".row { column-gap: 10%; padding-left: 5%; } .a { margin-left: 25%; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        row.AddClass("row");
        a.AddClass("a");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();

        // 5% of the root's 400.
        Assert.True(Near(row.Padding.Left, 20.0f));

        // a starts after the padding (20) and its margin (25% of the row's content width, 380: 95).
        Assert.True(Near(a.Position.X, 20.0f + 95.0f));

        // The gap: 10% of 380.
        Assert.True(Near(b.Position.X, 20.0f + 95.0f + 50.0f + 38.0f));
    }

    [Fact]
    public void CalcMixesPixelsAndPercentagesWherePercentagesResolve()
    {
        // 400 wide.
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel row = PanelBox(root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Start;
        });

        // Their heights from code; their widths the sheet's.
        Panel a = PanelBox(row, s => s.Height = LayoutLength.Px(20.0f));
        Panel b = PanelBox(row, s => s.Height = LayoutLength.Px(20.0f));
        row.AddClass("row");
        a.AddClass("a");
        b.AddClass("b");
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".row { padding-left: calc(10% - 20px); column-gap: calc(10px + 5%); }"
            + ".a { width: calc(50% - 2 * 10px); margin-left: calc((10% + 4px) / 2); }"
            + ".b { width: calc(1em + 4px); }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.Equal(LayoutLengthKind.Calc, a.LayoutStyle.Width.Kind);

        // 10% of 400, less 20.
        Assert.True(Near(row.Padding.Left, 20.0f));

        // The row's content is 380 wide: a is half of it less 20, after its margin (5% of 380, and
        // 2).
        Assert.True(Near(a.Size.X, 170.0f));
        Assert.True(Near(a.Position.X, 20.0f + 21.0f));

        // No percent part: plain pixels.
        Assert.Equal(LayoutLengthKind.Px, b.LayoutStyle.Width.Kind);

        // 1em of 16, and 4.
        Assert.True(Near(b.Size.X, 20.0f));

        // The gap: 10 and 5% of 380.
        Assert.True(Near(b.Position.X, 41.0f + 170.0f + 29.0f));
    }

    [Fact]
    public void AWrappingLabelWrapsToTheWidthItIsGivenAndShrinksNoNarrowerThanItsLongestWord()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel column = PanelBox(root, s => s.Width = LayoutLength.Px(100.0f));
        Label text = new Label
        {
            Font = font,
            WhiteSpace = TextWhiteSpace.Normal,

            // Words of 24, a space 6: four words take 114.
            Text = "aaaa bbbb cccc dddd",
        };

        column.AddChild(text);
        _ = root.UpdateLayout();

        // Stretched across, two lines at 100 wide.
        Assert.True(Near(text.Size.X, 100.0f));
        Assert.True(Near(text.Size.Y, 24.0f));

        Panel row = PanelBox(root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.Width = LayoutLength.Px(60.0f);
            s.AlignItems = Align.Start;
        });

        Label squeezed = new Label
        {
            Font = font,
            WhiteSpace = TextWhiteSpace.Normal,
            Text = "aaaaaaaa bb",
        };

        row.AddChild(squeezed);
        _ = PanelFixed(row, 50.0f, 10.0f);
        _ = root.UpdateLayout();

        // Its longest word: the sibling overflows.
        Assert.True(Near(squeezed.Size.X, 48.0f));
        Assert.True(Near(squeezed.Size.Y, 24.0f));
    }

    [Fact]
    public void ALabelsBaselineFollowsItsVerticalAlignmentAndItsWrapping()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        Label label = new Label
        {
            Font = font,
            Text = "aaaa bbbb",
            Padding = new Thickness(2.0f),
        };

        // A 36 tall content box from 2.
        Float2 size = new Float2(100.0f, 40.0f);
        label.SetTextAlignment(TextHAlign.Left, TextVAlign.Top);
        Assert.True(Near(label.BaselineAt(size), 2.0f + 10.0f));
        label.SetTextAlignment(TextHAlign.Left, TextVAlign.Middle);
        Assert.True(Near(label.BaselineAt(size), 2.0f + 12.0f + 10.0f));
        label.SetTextAlignment(TextHAlign.Left, TextVAlign.Bottom);

        // The descent above the bottom.
        Assert.True(Near(label.BaselineAt(size), 38.0f - 2.0f));

        // Wrapped to two lines in 30 wide, centred: the block of 24 starts 6 down, its first line's
        // baseline 10 below that.
        label.WhiteSpace = TextWhiteSpace.Normal;
        label.SetTextAlignment(TextHAlign.Left, TextVAlign.Middle);
        Assert.True(Near(label.BaselineAt(new Float2(34.0f, 40.0f)), 2.0f + 6.0f + 10.0f));

        // Any other node: the bottom of its content box.
        Panel panel = new Panel
        {
            Padding = new Thickness(0.0f, 0.0f, 0.0f, 5.0f),
        };

        Assert.True(Near(panel.BaselineAt(new Float2(50.0f, 30.0f)), 25.0f));
    }

    /// The box the vertices of one colour cover (by its red, green and blue), and how many.
    private struct Extent
    {
        public int Count;
        public Float2 Min = new Float2(1.0e9f, 1.0e9f);
        public Float2 Max = new Float2(-1.0e9f, -1.0e9f);

        public Extent()
        {
        }
    }

    private static Extent ExtentOf(VGContext vg, Color color)
    {
        Extent e = new Extent();
        foreach (VGVertex v in vg.GetBatch().Vertices)
        {
            if ((CoreMath.Abs(v.Color.R - color.R) < 0.01f)
                && (CoreMath.Abs(v.Color.G - color.G) < 0.01f)
                && (CoreMath.Abs(v.Color.B - color.B) < 0.01f))
            {
                ++e.Count;
                e.Min = new Float2(
                    CoreMath.Min(e.Min.X, v.Position.X),
                    CoreMath.Min(e.Min.Y, v.Position.Y));

                e.Max = new Float2(
                    CoreMath.Max(e.Max.X, v.Position.X),
                    CoreMath.Max(e.Max.Y, v.Position.Y));
            }
        }

        return e;
    }

    /// `root` drawn with `overlay` into `vg`.
    private static void DrawWith(SceneRoot root, DebugOverlay overlay, VGContext vg)
    {
        root.DebugOverlay = overlay;
        DrawContext dc = new DrawContext(vg);
        root.Draw(dc);
    }

    [Fact]
    public void TheOverlayDrawsMarginsPaddingBoundsAndTextBaselinesWhereLayoutPutThem()
    {
        CachedFont font = new CachedFont(new MockFont(), null!);
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Panel column = PanelBox(root, s => s.AlignItems = Align.Start);
        Panel framed = PanelFixed(column, 100.0f, 40.0f);
        framed.Margin = new Thickness(10.0f);
        framed.Padding = new Thickness(5.0f);
        Label label = new Label
        {
            Font = font,
            Text = "Hi",
        };

        // At y 60, 12 tall, baseline 10 down.
        column.AddChild(label);
        _ = root.UpdateLayout();

        Color margin = new Color(1.0f, 0.6f, 0.2f, 1.0f);
        Color padding = new Color(0.3f, 0.85f, 0.4f, 1.0f);
        Color baseline = new Color(1.0f, 0.2f, 0.9f, 1.0f);
        {
            VGContext vg = new VGContext();
            DrawWith(root, new DebugOverlay(), vg);
            Assert.Equal(0, ExtentOf(vg, margin).Count);
            Assert.Equal(0, ExtentOf(vg, baseline).Count);
        }

        {
            VGContext vg = new VGContext();
            DebugOverlay overlay = new DebugOverlay
            {
                Margin = true,
            };

            DrawWith(root, overlay, vg);

            // The box's margin box: 0,0 to 120,60.
            Extent m = ExtentOf(vg, margin);
            Assert.True(m.Count > 0);
            Assert.True(Near(m.Min.X, 0.0f));
            Assert.True(Near(m.Min.Y, 0.0f));
            Assert.True(Near(m.Max.X, 120.0f));
            Assert.True(Near(m.Max.Y, 60.0f));
            Assert.Equal(0, ExtentOf(vg, padding).Count);
        }

        {
            VGContext vg = new VGContext();
            DebugOverlay overlay = new DebugOverlay
            {
                Padding = true,
            };

            DrawWith(root, overlay, vg);

            // Within its border box: 10,10 to 110,50.
            Extent p = ExtentOf(vg, padding);
            Assert.True(p.Count > 0);
            Assert.True(Near(p.Min.X, 10.0f));
            Assert.True(Near(p.Max.Y, 50.0f));
        }

        {
            VGContext vg = new VGContext();
            DebugOverlay overlay = new DebugOverlay
            {
                Baselines = true,
            };

            DrawWith(root, overlay, vg);

            // The label's alone, about y 70.
            Extent b = ExtentOf(vg, baseline);
            Assert.True(b.Count > 0);

            // A hairline, with its edge fringe.
            Assert.True(b.Min.Y > 68.5f);
            Assert.True(b.Max.Y < 71.5f);
            Assert.True(CoreMath.Abs(b.Min.X) < 0.02f);
        }
    }

    [Fact]
    public void ALabelAndAButtonSizeToTheirTextAndFollowIt()
    {
        // 6px a byte, 12px a line.
        CachedFont font = new CachedFont(new MockFont(), null!);
        Bed bed = new Bed();
        Panel row = PanelBox(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Start;
            s.ColumnGap = 10.0f;
        });

        Label label = new Label
        {
            Font = font,
            Text = "Score",
            Padding = new Thickness(4.0f),
        };

        row.AddChild(label);
        Button button = new Button
        {
            Font = font,
            Text = "Play",
            Padding = new Thickness(10.0f, 6.0f),
        };

        row.AddChild(button);
        CheckBox area = new CheckBox();
        row.AddChild(area);
        _ = bed.Layout();
        NodeFixtures.CheckRect(label, 0, 0, (5 * 6) + 8, 12 + 8);
        NodeFixtures.CheckRect(button, 38 + 10, 0, (4 * 6) + 20, 12 + 12);
        Assert.True(Near(area.Size.X, 20.0f));
        label.Text = "Score: 120";
        _ = bed.Layout();
        Assert.True(Near(label.Size.X, (10 * 6) + 8));

        // Moved along with it.
        Assert.True(Near(button.Position.X, 68.0f + 10.0f));
    }

    [Fact]
    public void ACentredChildsHalfPixelEdgesRoundAwayFromNoughtOntoTheGrid()
    {
        Bed bed = new Bed();

        // A 15 px child centred in a 30 px row with 9 px above and below: its edges fall at 7.5
        // and 22.5, and land on 8 and 23, keeping its 15. Rounding half to even put them on 8 and
        // 22, a pixel short, which moved every centred label of a 30 px button half a pixel up.
        Panel row = PanelBox(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.Height = LayoutLength.Px(30.0f);
        });
        row.Padding = new Thickness(0.0f, 9.0f, 0.0f, 9.0f);
        Panel label = PanelFixed(row, 161.0f, 15.0f);

        // A 58 px child centred in a 60 px panel that gives its bottom pixel to a border: its top
        // falls at 0.5 and lands on 1.
        Panel header = PanelBox(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Center;
            s.Height = LayoutLength.Px(60.0f);
        });
        header.Padding = new Thickness(0.0f, 0.0f, 0.0f, 1.0f);
        Panel title = PanelFixed(header, 200.0f, 58.0f);
        _ = bed.Layout();

        Assert.Equal(8.0f, label.Position.Y, 3);
        Assert.Equal(15.0f, label.Size.Y, 3);
        Assert.Equal(1.0f, title.Position.Y, 3);
        Assert.Equal(58.0f, title.Size.Y, 3);
    }

    [Fact]
    public void AButtonsTextThatDoesNotFitKeepsItsStartAtThePaddingAsCssTextAlignDoes()
    {
        // 6px a byte, so twenty bytes are 120 wide, in 88 of room.
        CachedFont font = new CachedFont(new MockFont(), null!);
        Bed bed = new Bed();
        Panel column = PanelBox(bed.Root, s => s.AlignItems = Align.Start);
        Button button = new Button
        {
            Font = font,
            Text = "aaaaaaaaaaaaaaaaaaaa",
            Padding = new Thickness(12.0f, 0.0f, 0.0f, 0.0f),
        };
        button.EditLayoutStyle(s => s.Width = LayoutLength.Px(100.0f));
        button.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        column.AddChild(button);
        _ = bed.Layout();

        // The button centres its content, but the text part fills the room and its own alignment
        // places the text; centred, the overflow would spill past the start padding as well.
        Assert.NotNull(button.TextPart);
        Assert.Equal(12.0f, button.TextPart.Position.X, 3);
        Assert.Equal(88.0f, button.TextPart.Size.X, 3);
        Assert.Equal(100.0f, button.Size.X, 3);
    }

    [Fact]
    public void ARowAlignedByBaselineLinesUpItsItemsTextAndGrowsToHoldThem()
    {
        // The mock font's ascent is 10 on a 12 line. A label's baseline is its padding plus the
        // ascent (its line fills its content box); a button's the same; a plain box's the bottom of
        // its content box.
        CachedFont font = new CachedFont(new MockFont(), null!);
        Bed bed = new Bed();
        Panel row = PanelBox(bed.Root, s =>
        {
            s.Direction = FlexDirection.Row;
            s.AlignItems = Align.Baseline;
        });

        Label label = new Label
        {
            Font = font,
            Text = "Name",

            // 20 tall, baseline 14.
            Padding = new Thickness(4.0f),
        };

        row.AddChild(label);
        Button button = new Button
        {
            Font = font,
            Text = "Go",

            // 24 tall, baseline 16.
            Padding = new Thickness(10.0f, 6.0f),
        };

        row.AddChild(button);

        // Baseline 30.
        Panel area = PanelFixed(row, 40.0f, 30.0f);
        Label pushed = new Label
        {
            Font = font,
            Text = "x",
            Padding = new Thickness(4.0f),

            // Its margin box's baseline at 20.
            Margin = new Thickness(0.0f, 6.0f, 0.0f, 0.0f),
        };

        row.AddChild(pushed);
        _ = bed.Layout();

        // The baselines meet at 30, the deepest above it; each item sits so its baseline is there.
        Assert.True(Near(label.Position.Y, 16.0f));
        Assert.True(Near(button.Position.Y, 14.0f));
        Assert.True(Near(area.Position.Y, 0.0f));

        // 10 down, then its margin.
        Assert.True(Near(pushed.Position.Y, 16.0f));
        Assert.True(Near(label.Position.Y + label.Baseline, 30.0f));
        Assert.True(Near(button.Position.Y + button.Baseline, 30.0f));

        // The row holds what reaches furthest below the baseline too: the button's 8.
        Assert.True(Near(row.Size.Y, 38.0f));

        // In a column, baseline places as start.
        row.EditLayoutStyle(s => s.Direction = FlexDirection.Column);
        _ = bed.Layout();
        Assert.True(Near(label.Position.X, 0.0f));
        Assert.True(Near(area.Position.X, 0.0f));
    }

    /// A leaf whose content is off the device grid, as shaped text is.
    private sealed class FractionalLeaf : Node
    {
        public override Float2 MeasureContent(Float2 available) => new Float2(29.06f, 15.2f);
    }

    [Fact]
    public void AContentSizeRoundsUpToTheDeviceGridSoABoxKeepsAllOfItsContent()
    {
        // Each edge rounds to the grid on its own: a label 29.06 wide placed off the grid was 29
        // wide, and its text ended in an ellipsis. Measured up to the grid, it is 30 wherever it
        // lands.
        float[] scales = [1.0f, 2.0f];
        foreach (float scale in scales)
        {
            Bed bed = new Bed();
            bed.Root.SetDisplayScale(scale);
            Node row = NodeFixtures.Box(bed.Root, s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Start;
            });

            // The leaf lands off the grid.
            row.Padding = new Thickness(7.3f, 0.0f, 7.3f, 0.0f);
            FractionalLeaf leaf = new FractionalLeaf();
            leaf.EditLayoutStyle(s =>
            {
                s.Shrink = 1.0f;
                s.MinWidth = LayoutLength.Px(0.0f);
            });

            row.AddChild(leaf);
            _ = bed.Layout();
            float wide = CoreMath.Ceil(29.06f * scale) / scale;
            float tall = CoreMath.Ceil(15.2f * scale) / scale;
            Assert.True(Near(leaf.Size.X, wide));
            Assert.True(Near(leaf.Size.Y, tall));
            Assert.True(leaf.Size.X >= 29.06f);
        }
    }

    [Fact]
    public void ARowWhoseItemsGrowIsAsWideAsItsItemsWhenMeasuredNotTheSpaceOffered()
    {
        // A button's text grows to fill the button. Centred in a column 300 wide, the button was
        // measured 300 wide (its text grown into all of it), so it filled the column; as in CSS, a
        // row's content is its items before they grow, and they grow in the size it is given.
        Bed bed = new Bed();
        Node column = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Column;
            s.Width = LayoutLength.Px(300.0f);
            s.AlignItems = Align.Center;
        });

        Node button = NodeFixtures.Box(column, s => s.Direction = FlexDirection.Row);

        // Its icon.
        _ = NodeFixtures.Fixed(button, 16.0f, 16.0f);
        Node text = NodeFixtures.Box(button, s =>
        {
            s.Grow = 1.0f;
            s.Width = LayoutLength.Px(40.0f);
            s.Height = LayoutLength.Px(16.0f);
        });

        _ = bed.Layout();
        Assert.True(Near(button.Size.X, 56.0f));
        Assert.True(Near(button.Position.X, (300.0f - 56.0f) * 0.5f));
        Assert.True(Near(text.Size.X, 40.0f));

        // Stretched across the column, it is the column's width and its text grows into it.
        column.EditLayoutStyle(s => s.AlignItems = Align.Stretch);
        _ = bed.Layout();
        Assert.True(Near(button.Size.X, 300.0f));
        Assert.True(Near(text.Size.X, 284.0f));
    }

    [Fact]
    public void AScrollerInAColumnHasNoAutomaticMinimumOnTheAxisItScrollsItsContentScrollsInsideIt()
    {
        // The model first: the view unregisters from it when the tree lets the view go.
        string[] rows = new string[200];
        for (int i = 0; i < rows.Length; ++i)
        {
            rows[i] = "row";
        }

        StringListModel model = new StringListModel(rows);
        Bed bed = new Bed();
        Node column = NodeFixtures.Box(bed.Root, s =>
        {
            s.Direction = FlexDirection.Column;
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        // A virtualised list whose rows are all one height: it realises the rows its height shows.
        ListView list = new ListView
        {
            RowHeight = 20.0f,
        };

        list.EditLayoutStyle(s => s.Grow = 1.0f);
        column.AddChild(list);
        list.Model = model;
        for (int pass = 0; pass < 5; ++pass)
        {
            _ = bed.Layout();

            // Again, as a frame's new line does.
            list.RequestLayout();
        }

        _ = bed.Layout();

        // Not the rows it realised, nor all of them.
        Assert.True(Near(list.Size.Y, 200.0f));
        Assert.True(Near(list.ScrollRange.Y, (200.0f * 20.0f) - 200.0f));
    }

    /// A grid item on a row line past the explicit rows widens them. In a column flow such a line
    /// never fitted, and the search for a free place never ended; with a column line too, the item
    /// was written past the taken cells.
    [Fact]
    public void AGridRowLinePastTheTemplateWidensTheRows()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel grid = new Panel();
        grid.AddClass("cards");
        root.AddChild(grid);
        Panel low = new Panel();
        low.AddClass("low");
        grid.AddChild(low);
        Panel corner = new Panel();
        corner.AddClass("corner");
        grid.AddChild(corner);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: grid; grid-auto-flow: column; grid-template-rows: 40px 40px;"
            + " grid-auto-rows: 40px; grid-template-columns: 50px 50px; gap: 0; padding: 0; }"
            + ".low { grid-row: 5; } .corner { grid-row: 4; grid-column: 2; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(low.Position.Y, 160.0f));
        Assert.True(Near(corner.Position.X, 50.0f));
        Assert.True(Near(corner.Position.Y, 120.0f));
    }

    /// A grid line or span past the limit is clamped: each line is a track, and span 100000000
    /// allocated a grid that size.
    [Fact]
    public void AGridLineOrSpanPastTheLimitIsClamped()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel grid = new Panel();
        grid.AddClass("cards");
        root.AddChild(grid);
        Panel wide = new Panel();
        wide.AddClass("wide");
        grid.AddChild(wide);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            ".cards { display: grid; }"
            + " .wide { grid-column: span 100000000; grid-row: 2000000000; }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        Assert.Equal(1000, wide.LayoutStyle.Column.Span);
        Assert.Equal(1000, wide.LayoutStyle.Row.Start);
        _ = root.UpdateLayout();
    }

    /// A node with a percent width and height counted as fixed in size, so the relayout walk from a
    /// change inside it stopped there. Where the percent is of an axis with no limit (inside an
    /// auto-height column) it resolves to nothing and the node follows its content, so the column
    /// above it kept its old height.
    [Fact]
    public void APercentHeightOfAnAxisWithNoLimitFollowsItsContentAndSoDoItsAncestors()
    {
        Bed bed = new Bed();
        bed.Root.EditLayoutStyle(s => s.AlignItems = Align.Start);

        // Auto height.
        Node column = NodeFixtures.Box(bed.Root, s => s.Height = new LayoutLength());
        Node percent = NodeFixtures.Box(column, s =>
        {
            s.Width = LayoutLength.Px(100.0f);

            // Of the column's auto height: no limit.
            s.Height = LayoutLength.Percent(50.0f);
        });

        Node inner = NodeFixtures.Box(percent);
        _ = NodeFixtures.Fixed(inner, 50.0f, 20.0f);
        _ = bed.Layout();

        // Its content's height, the percent of nothing.
        Assert.True(Near(column.Size.Y, 20.0f), $"{column.Size.Y}");

        // A child added deep inside.
        _ = NodeFixtures.Fixed(inner, 50.0f, 100.0f);
        _ = bed.Layout();

        // The walk went past the percent node.
        Assert.True(Near(column.Size.Y, 120.0f), $"{column.Size.Y}");
    }
}
