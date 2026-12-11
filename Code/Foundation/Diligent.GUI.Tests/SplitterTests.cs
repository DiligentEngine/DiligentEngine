using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// The Splitter: panes laid out by their weights with a handle between each two; minimums held (a
/// sheet's, never the content's), the rest shared again; when even the minimums do not fit, each
/// has its own and the end is clipped; a handle moves the two panes beside it alone, by the
/// pointer and the keys; a pane that goes gives its share to its neighbours; vertical and right to
/// left.
///
/// ALL SEVEN CASES OF THE BEEF SUITE.
public class SplitterTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    /// A new pane (of that minimum width when one is given).
    private static Panel Pane(float minWidth = -1.0f)
    {
        Panel pane = new Panel();
        if (minWidth >= 0.0f)
        {
            pane.EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(minWidth));
        }

        return pane;
    }

    [Fact]
    public void FromMarkupAndEachHandleReadAsASeparatorWithWhereItStands()
    {
        Node? loaded = MarkupFixtures.Load(
            "<Splitter axis=\"vertical\" weights=\"1 3\"><Panel/><Panel/></Splitter>");

        Assert.NotNull(loaded);
        Splitter? splitter = loaded as Splitter;
        Assert.NotNull(splitter);
        Assert.Equal(SplitterAxis.Vertical, splitter.Axis);
        Assert.Equal(2, splitter.PaneCount);
        List<float> weights = [];
        splitter.GetWeights(weights);
        Assert.True(Near(weights[1], 0.75f));

        SceneRoot root = SceneFixtures.NewScene(400.0f, 406.0f);
        splitter.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(400.0f);

            // 400 for the panes, a quarter above the handle.
            s.Height = LayoutLength.Px(406.0f);
        });

        root.AddChild(loaded);
        root.UpdateLayout();
        AccessTreeUpdate tree = root.Context.BuildAccessTree(root);
        AccessNode? separator = null;
        foreach (AccessNode n in tree.Nodes)
        {
            if (n.Role == AccessRole.Separator)
            {
                separator = n;
            }
        }

        Assert.NotNull(separator);
        Assert.True(System.Math.Abs(separator.Max - 100.0) < 1e-5);
        Assert.Equal("25", separator.Value);
        Assert.NotEqual(0u, separator.States & Accessibility.AccessFocusable);
    }

    [Fact]
    public void PanesByTheirWeightsAHandleBetweenEachTwoInThatOrder()
    {
        Bed bed = new Bed(3);
        Assert.Equal(3, bed.Splitter.PaneCount);

        // Pane, handle, pane, handle, pane.
        Assert.Equal(5, bed.Splitter.ChildCount);
        Assert.Same(bed.Panes[0], bed.Splitter.GetChildAt(0));
        Assert.IsType<SplitterHandle>(bed.Splitter.GetChildAt(1));
        Assert.Same(bed.Panes[1], bed.Splitter.GetChildAt(2));

        // 300 less two handles of 6: 96 each.
        Assert.True(Near(bed.W(0), 96.0f));
        Assert.True(Near(bed.W(1), 96.0f));
        Assert.True(Near(bed.X(1), 102.0f));
        Assert.True(Near(bed.X(2), 204.0f));
        Assert.True(Near(bed.Panes[0].Size.Y, 100.0f));

        bed.Splitter.SetWeights([1.0f, 2.0f, 1.0f]);
        bed.Lay();
        Assert.True(Near(bed.W(0), 72.0f));
        Assert.True(Near(bed.W(1), 144.0f));
        Assert.True(Near(bed.Weight(1), 0.5f));
    }

    [Fact]
    public void APaneBelowItsMinimumHoldsItAndTheOthersShareTheRestPastTheRoomEachItsOwnClipped()
    {
        Bed bed = new Bed(3);
        bed.Panes[0].EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(150.0f));
        bed.Lay();
        Assert.True(Near(bed.W(0), 150.0f));

        // (288 less 150) over 2.
        Assert.True(Near(bed.W(1), 69.0f));
        Assert.True(Near(bed.W(2), 69.0f));

        // Content wider than its share is no minimum: the user alone moves a handle (the pane wraps
        // or clips it where it stands).
        Panel wide = new Panel();
        wide.EditLayoutStyle(s => s.Width = LayoutLength.Px(120.0f));
        bed.Panes[2].AddChild(wide);
        bed.Lay();
        Assert.True(Near(bed.W(2), 69.0f));
        Assert.True(Near(bed.W(1), 69.0f));

        bed.Panes[2].EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(120.0f));
        bed.Lay();
        Assert.True(Near(bed.W(2), 120.0f));

        // What is left.
        Assert.True(Near(bed.W(1), 18.0f));

        // Minimums past the room: each has its own; what passes the end is clipped, never squeezed.
        bed.Panes[1].EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(100.0f));
        bed.Lay();
        Assert.True(Near(bed.W(0), 150.0f));
        Assert.True(Near(bed.W(1), 100.0f));
        Assert.True(Near(bed.W(2), 120.0f));
        Assert.Equal(Overflow.Hidden, bed.Splitter.LayoutStyle.OverflowX);
    }

    [Fact]
    public void AHandleMovesTheTwoPanesBesideItAloneAsFarAsTheirMinimumsLetIt()
    {
        Bed bed = new Bed(3);
        bed.Panes[1].EditLayoutStyle(s => s.MinWidth = LayoutLength.Px(40.0f));
        bed.Lay();

        int resized = 0;
        bed.Splitter.SetOnResized(() => resized++);

        // The first pane to 120.
        bed.Splitter.MoveHandleTo(0, 120.0f);
        bed.Lay();
        Assert.True(Near(bed.W(0), 120.0f));
        Assert.True(Near(bed.W(1), 72.0f));

        // Untouched.
        Assert.True(Near(bed.W(2), 96.0f));
        Assert.Equal(1, resized);

        // As far as the middle pane's minimum.
        bed.Splitter.MoveHandleTo(0, 400.0f);
        bed.Lay();
        Assert.True(Near(bed.W(1), 40.0f));
        Assert.True(Near(bed.W(0), 152.0f));
        Assert.True(Near(bed.W(2), 96.0f));
    }

    [Fact]
    public void APaneThatGoesGivesItsShareToItsNeighboursOneThatComesTakesTheOthersAverage()
    {
        Bed bed = new Bed(3);
        bed.Splitter.SetWeights([1.0f, 2.0f, 3.0f]);
        bed.Lay();

        // Its 2 goes to the 1 and the 3, a quarter and three quarters.
        bed.Panes[1].RemoveFromParent();
        bed.Lay();
        Assert.Equal(2, bed.Splitter.PaneCount);
        Assert.Equal(3, bed.Splitter.ChildCount);
        Assert.True(Near(bed.Weight(0), 1.5f / 6.0f));
        Assert.True(Near(bed.Weight(1), 4.5f / 6.0f));

        Panel more = Pane();
        bed.Splitter.AddChild(more);
        bed.Lay();
        Assert.Equal(3, bed.Splitter.PaneCount);
        Assert.Equal(5, bed.Splitter.ChildCount);

        // Before the new pane.
        Assert.IsType<SplitterHandle>(bed.Splitter.GetChildAt(3));
        Assert.Same(more, bed.Splitter.GetChildAt(4));

        // The newcomer's share is its given one (the third, 3) when it has one.
        Assert.True(Near(bed.Weight(2), 3.0f / 9.0f));
    }

    [Fact]
    public void VerticalAndRightToLeftFromTheRight()
    {
        Bed bed = new Bed(2);
        bed.Splitter.Axis = SplitterAxis.Vertical;
        bed.Lay();

        // (100 less 6) over 2.
        Assert.True(Near(bed.Panes[0].Size.Y, 47.0f));
        Assert.True(Near(bed.Panes[1].Position.Y, 53.0f));
        Assert.True(Near(bed.Panes[0].Size.X, 300.0f));
        Assert.True(bed.Splitter.GetHandle(0)!.HasClass("vertical"));

        Bed rtl = new Bed(2);
        rtl.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        rtl.Lay();

        // The first pane at the right.
        Assert.True(Near(rtl.X(0), 153.0f));
        Assert.True(Near(rtl.X(1), 0.0f));

        // The handle dragged left: the first (right) pane grows.
        rtl.Splitter.MoveHandleTo(0, 100.0f);
        rtl.Lay();
        Assert.True(Near(rtl.W(0), 194.0f));
        Assert.True(Near(rtl.W(1), 100.0f));
    }

    [Fact]
    public void AHandleMovesByTheKeysAndThePointerAndADoubleClickGivesTheSharesBack()
    {
        Bed bed = new Bed(2);
        SplitterHandle? handle = bed.Splitter.GetHandle(0);
        Assert.NotNull(handle);
        EventDispatcher d = bed.Root.EventDispatcher;
        handle.RequestFocus();

        // 147 plus 8.
        d.InjectKeyDown((uint)KeyCode.Right);
        bed.Lay();
        Assert.True(Near(bed.W(0), 155.0f));

        // Less 48.
        d.InjectKeyDown((uint)KeyCode.Left, Events.KeyModShift);
        bed.Lay();
        Assert.True(Near(bed.W(0), 107.0f));

        // As far toward the start as it goes.
        d.InjectKeyDown((uint)KeyCode.Home);
        bed.Lay();
        Assert.True(Near(bed.W(0), 0.0f));

        // A drag: pressed in its middle, moved 50 to the right of where it now is.
        Rect at = handle.ScreenBounds;
        Float2 middle = new Float2(at.X + (at.Width * 0.5f), at.Y + (at.Height * 0.5f));
        d.InjectMouseMove(middle);
        d.InjectMouseDown(middle, MouseButton.Left);
        d.InjectMouseMove(new Float2(middle.X + 50.0f, middle.Y));
        d.InjectMouseUp(new Float2(middle.X + 50.0f, middle.Y), MouseButton.Left);
        bed.Lay();
        Assert.True(Near(bed.W(0), 50.0f));

        // It keeps under the pointer through many moves, wherever the splitter stands on the
        // screen.
        bed.Root.Padding = new Thickness(40.0f, 30.0f, 0.0f, 0.0f);
        bed.Lay();
        Rect from = handle.ScreenBounds;
        Float2 pointer = new Float2(from.X + 2.0f, from.Y + 10.0f);
        d.InjectMouseMove(pointer);
        d.InjectMouseDown(pointer, MouseButton.Left);
        for (int step = 0; step < 10; step++)
        {
            pointer.X += 7.0f;
            d.InjectMouseMove(pointer);
            bed.Lay();
            Assert.True(Near(handle.ScreenBounds.X, pointer.X - 2.0f));
        }

        d.InjectMouseUp(pointer, MouseButton.Left);

        // 50 plus 70.
        Assert.True(Near(bed.W(0), 120.0f));

        // What a double click does.
        bed.Splitter.ResetWeights();
        bed.Lay();
        Assert.True(Near(bed.W(0), 147.0f));
    }

    /// A root with a splitter 300 by 100 in it, its panes added.
    private sealed class Bed
    {
        public Bed(int count, float width = 300.0f)
        {
            Root = SceneFixtures.NewScene(800.0f, 600.0f);
            Splitter = new Splitter();

            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
            Splitter.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(width);
                s.Height = LayoutLength.Px(100.0f);
            });

            for (int i = 0; i < count; i++)
            {
                Panes.Add(Pane());
                Splitter.AddChild(Panes[^1]);
            }

            Root.AddChild(Splitter);
            Lay();
        }

        public SceneRoot Root { get; }

        public Splitter Splitter { get; }

        public List<Panel> Panes { get; } = [];

        public void Lay() => Root.UpdateLayout();

        public float X(int pane) => Panes[pane].Position.X;

        public float W(int pane) => Panes[pane].Size.X;

        /// The splitter's weights now, the one at `index`.
        public float Weight(int index)
        {
            List<float> weights = [];
            Splitter.GetWeights(weights);
            return weights[index];
        }
    }
}
