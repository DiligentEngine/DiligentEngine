using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Scrolling: the ScrollBar control, and any node that scrolls (overflow: scroll or auto): its
/// range over the laid-out content, the content moving without a new layout, the wheel, the keys
/// while focused, its bars (drag, page, over the content), a descendant brought into view, the
/// extent following the content, the end it sticks to, smooth scrolls, a finger's pan and fling,
/// and a pad's stick.
///
/// ALL THIRTY TWO CASES OF THE BEEF SUITE.
public class ScrollTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static bool Near(double a, double b) =>
        System.Math.Abs(a - b)
            < 1.2e-5 * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// A new scroll bar.
    private static ScrollBar NewBar(Orientation orientation, float w, float h, double max,
        double page)
    {
        ScrollBar bar = new ScrollBar
        {
            Orientation = orientation,
            Size = new Float2(w, h),
            Max = max,
            Page = page,
        };

        return bar;
    }

    /// A new panel styled by `style`, the last child of `parent`.
    private static Panel NewPanel(Node parent, Action<LayoutStyle> style)
    {
        Panel panel = new Panel();
        panel.EditLayoutStyle(style);
        parent.AddChild(panel);
        return panel;
    }

    [Fact]
    public void TheExtentFollowsTheContentAsItGrowsAndShrinksTheOffsetStaysInRange()
    {
        Scroller s = new Scroller(2);
        Assert.True(Near(s.View.ScrollRange.Y, 0.0f));

        // A child styled taller later.
        s.Rows[1].EditLayoutStyle(st => st.Height = LayoutLength.Px(250.0f));
        s.Root.UpdateLayout();
        Assert.True(Near(s.View.ScrollRange.Y, 200.0f));

        s.View.ScrollOffset = new Float2(0.0f, 200.0f);
        s.Rows[1].Displayed = false;
        s.Root.UpdateLayout();
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));
    }

    [Fact]
    public void AScrollReportsToTheScrollersOwnListenersOncePerMove()
    {
        Scroller s = new Scroller();
        int scrolls = 0;
        _ = s.View.AddEventListener(EventType.Scroll, e => scrolls++);
        s.View.ScrollOffset = new Float2(0.0f, 40.0f);
        Assert.Equal(1, scrolls);

        // No move.
        s.View.ScrollOffset = new Float2(0.0f, 40.0f);
        Assert.Equal(1, scrolls);

        // To the end, clamped.
        s.View.ScrollBy(new Float2(0.0f, 1000.0f));
        Assert.Equal(2, scrolls);
        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));
    }

    [Fact]
    public void TheHandleScrollsToAnOffsetToTheEndAndADescendantToAnAlignment()
    {
        // 500 tall in a 100 view: a range of 400.
        Scroller s = new Scroller(10);
        s.View.ScrollToEnd();
        Assert.True(Near(s.View.ScrollOffset.Y, 400.0f));

        s.View.ScrollTo(new Float2(0.0f, 0.0f));

        // Row 4 at 200.
        s.View.ScrollIntoView(s.Rows[4], ScrollAlign.Start);
        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));
        s.Root.UpdateLayout();

        // Its bottom (250) at the view's.
        s.View.ScrollIntoView(s.Rows[4], ScrollAlign.End);
        Assert.True(Near(s.View.ScrollOffset.Y, 150.0f));
        s.Root.UpdateLayout();

        // Its middle (225) at the view's.
        s.View.ScrollIntoView(s.Rows[4], ScrollAlign.Center);
        Assert.True(Near(s.View.ScrollOffset.Y, 175.0f));
        s.Root.UpdateLayout();

        // Already shown: no move.
        s.View.ScrollIntoView(s.Rows[4]);
        Assert.True(Near(s.View.ScrollOffset.Y, 175.0f));
    }

    [Fact]
    public void StuckToItsEndItFollowsTheContentScrolledAwayItLetsGoAndBackItHoldsAgain()
    {
        // 50 of content in a 100 view: at its end.
        Scroller s = new Scroller(1);
        s.View.StickToEnd = true;
        Assert.True(s.View.IsLatchedToEnd);

        void AddRows(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _ = s.AddRow();
            }

            s.Root.UpdateLayout();
        }

        // 200 of content: the end is 100.
        AddRows(3);
        Assert.True(Near(s.View.ScrollOffset.Y, 100.0f));
        AddRows(1);
        Assert.True(Near(s.View.ScrollOffset.Y, 150.0f));

        // Away: it lets go.
        s.View.ScrollBy(new Float2(0.0f, -60.0f));
        Assert.False(s.View.IsLatchedToEnd);
        AddRows(1);
        Assert.True(Near(s.View.ScrollOffset.Y, 90.0f));

        // Back: it holds again.
        s.View.ScrollToEnd();
        Assert.True(s.View.IsLatchedToEnd);
        AddRows(2);
        Assert.True(Near(s.View.ScrollOffset.Y, 300.0f));
    }

    [Fact]
    public void ContentClippedAwayTakesNoPressARowBelowTheViewIsNotHitBeneathIt()
    {
        // A 100 by 100 view of six 50-high rows: rows 2 to 5 lie below it, clipped.
        Scroller s = new Scroller();
        s.WidenRows();
        Node? hit = s.Root.OverFind(new Float2(20.0f, 150.0f));
        Assert.NotSame(s.Rows[3], hit);

        // What lies beyond the view there: the root.
        Assert.Same(s.Root, hit);

        // Inside, the row.
        Assert.Same(s.Rows[0], s.Root.OverFind(new Float2(20.0f, 20.0f)));
    }

    [Fact]
    public void ASelectorMayAskForAPartsOwnStateAfterIt()
    {
        StyleSelector plain = new StyleSelector("scrollview::scrollbar-thumb");
        StyleSelector hovered = new StyleSelector("scrollview::scrollbar-thumb:hover");
        StyleSelector held = new StyleSelector("::scrollbar-thumb:active");
        Assert.Equal("scrollbar-thumb", hovered.PseudoElement);
        Assert.Equal(Pseudo.Hover, hovered.PartPseudoClasses);
        Assert.Equal(Pseudo.Active, held.PartPseudoClasses);
        Assert.Equal(0u, plain.PartPseudoClasses);
        Assert.True(hovered.Specificity > plain.Specificity);

        // A state a part does not have matches nothing.
        StyleSelector focused = new StyleSelector("::scrollbar-thumb:focus");
        Assert.True(focused.RuleAt(0).IsNever);
    }

    [Fact]
    public void ScrollBarItsValueIsAnOffsetKeptWithinTheRangeLessThePageTheThumbIsThePagesShare()
    {
        ScrollBar sb = new ScrollBar
        {
            Max = 400.0,

            // A quarter shows.
            Page = 100.0,
        };

        Assert.True(Near(sb.ThumbProportion, 0.25f));
        sb.Value = 120.0;
        Assert.True(Near(sb.Value, 120.0));
        sb.Value = 500.0;

        // The maximum less the page.
        Assert.True(Near(sb.Value, 300.0));

        sb.Page = 1000.0;
        Assert.True(Near(sb.ThumbProportion, 1.0f));

        // Nothing to scroll.
        Assert.True(Near(sb.Value, 0.0));
    }

    [Fact]
    public void ScrollBarDragKeepsTrackingAfterTheCursorLeavesItCaptureAndHoverLeave()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 400.0f);

        // Track 200, thumb 100, so the travel is 100.
        ScrollBar sb = NewBar(Orientation.Vertical, 16.0f, 200.0f, 200.0, 100.0);
        int inputs = 0;
        int changes = 0;
        sb.SetOnValueChanging(value => inputs++);
        sb.SetOnValueChanged(value => changes++);
        root.AddChild(sb);
        EventDispatcher d = root.EventDispatcher;

        // Hover first (so a leave will fire when the drag goes off), then press near the top.
        d.InjectMouseMove(new Float2(8.0f, 10.0f));
        Assert.True(sb.Hovered);
        d.InjectMouseDown(new Float2(8.0f, 10.0f), MouseButton.Left);

        // Well past the bottom edge: the value saturates at the end, still tracking after the
        // leave.
        d.InjectMouseMove(new Float2(8.0f, 500.0f));
        Assert.False(sb.Hovered);
        Assert.True(Near(sb.Value, 100.0));
        Assert.Equal(1, inputs);

        // Committed on release.
        Assert.Equal(0, changes);

        // The release ends the drag.
        d.InjectMouseUp(new Float2(8.0f, 500.0f), MouseButton.Left);
        Assert.Equal(1, changes);
        d.InjectMouseMove(new Float2(8.0f, 10.0f));
        Assert.True(Near(sb.Value, 100.0));
    }

    [Fact]
    public void ScrollBarDrawsTrackAndThumb()
    {
        ScrollBar sb = new ScrollBar
        {
            Size = new Float2(16.0f, 120.0f),
            Max = 100.0,
            Page = 30.0,
            Value = 35.0,
        };

        Assert.True(WidgetFixtures.DrawnVertices(sb) > 0);
    }

    [Fact]
    public void ScrollBarClickingTheTrackPagesTowardTheClick()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 400.0f);

        // Thumb 50, so at value 0 it occupies [0, 50].
        ScrollBar sb = NewBar(Orientation.Vertical, 16.0f, 200.0f, 200.0, 50.0);
        root.AddChild(sb);
        EventDispatcher d = root.EventDispatcher;

        // A click below the thumb (y = 150) pages down by one page.
        d.InjectMouseDown(new Float2(8.0f, 150.0f), MouseButton.Left);
        Assert.True(Near(sb.Value, 50.0));
        d.InjectMouseUp(new Float2(8.0f, 150.0f), MouseButton.Left);
    }

    [Fact]
    public void ScrollBarGrabbingTheThumbDragsByCursorDeltaNoJumpToCenter()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 400.0f);

        // Thumb 100, so the travel is 100 and at value 0 it occupies [0, 100].
        ScrollBar sb = NewBar(Orientation.Vertical, 16.0f, 200.0f, 200.0, 100.0);
        root.AddChild(sb);
        EventDispatcher d = root.EventDispatcher;

        // Grab the thumb at y = 40 (inside [0, 100]); pressing there must NOT move the value.
        d.InjectMouseDown(new Float2(8.0f, 40.0f), MouseButton.Left);
        Assert.True(Near(sb.Value, 0.0));

        // Down 20 pixels: the thumb moves 20, a fifth of the travel, so 20 of the 100 it can go.
        d.InjectMouseMove(new Float2(8.0f, 60.0f));
        Assert.True(Near(sb.Value, 20.0));
    }

    [Fact]
    public void ANodeThatOverflowsScrollsOverItsLaidOutContentTheContentMovingWithNoLayout()
    {
        Scroller s = new Scroller();
        Assert.True(s.View.IsScrollContainer);
        Assert.True(Near(s.View.ContentExtent.Y, 300.0f));

        // Nothing wider than it.
        Assert.True(Near(s.View.ScrollRange.X, 0.0f));
        Assert.True(Near(s.View.ScrollRange.Y, 200.0f));

        s.View.ScrollOffset = new Float2(0.0f, 500.0f);
        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));
        s.View.ScrollOffset = new Float2(0.0f, 60.0f);
        s.Root.UpdateLayout();

        // Scrolling lays nothing out.
        Assert.Equal(0u, s.Root.LastLayoutCount);

        // Where the layout put it.
        Assert.True(Near(s.Rows[2].Position.Y, 100.0f));

        // Where it shows.
        Assert.True(Near(s.Rows[2].ScreenBounds.Y, 40.0f));
        Assert.True(s.D.IsPointerOver(new Float2(10.0f, 45.0f)));
    }

    [Fact]
    public void TheWheelScrollsItFromTheContentKeysScrollItOnlyWhileItIsFocused()
    {
        Scroller s = new Scroller();
        Assert.True(s.D.InjectMouseWheel(new Float2(20.0f, 20.0f), new Float2(0.0f, -1.0f)));
        Assert.True(Near(s.View.ScrollOffset.Y, s.View.ScrollStep));

        s.D.FocusNode = s.Rows[0];
        float before = s.View.ScrollOffset.Y;
        s.D.InjectKeyDown((uint)KeyCode.PageDown);

        // The row's key, left to navigation.
        Assert.True(Near(s.View.ScrollOffset.Y, before));

        s.D.FocusNode = s.View;
        Assert.True(s.D.InjectKeyDown((uint)KeyCode.End));
        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));

        // Already at the end.
        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));
    }

    [Fact]
    public void TheWheelOverADisabledControlInsideScrollsItsScrollerStepAfterStep()
    {
        Scroller s = new Scroller();

        // Under the pointer, so the wheel starts at a disabled row.
        s.WidenRows();

        // A list of cards, these disabled.
        foreach (Panel row in s.Rows)
        {
            row.Enabled = false;
        }

        Assert.True(s.D.InjectMouseWheel(new Float2(20.0f, 20.0f), new Float2(0.0f, -1.0f)));
        Assert.True(Near(s.View.ScrollOffset.Y, s.View.ScrollStep));
        Assert.True(s.D.InjectMouseWheel(new Float2(20.0f, 20.0f), new Float2(0.0f, -1.0f)));
        Assert.True(Near(s.View.ScrollOffset.Y, 2.0f * s.View.ScrollStep));
    }

    [Fact]
    public void OneWhoseKeysAreItsOwnDoesNotScrollByThemTheWheelStillDoes()
    {
        Scroller s = new Scroller();
        s.View.ScrollsByKeys = false;
        s.D.FocusNode = s.View;
        s.D.InjectKeyDown((uint)KeyCode.End);
        s.D.InjectKeyDown((uint)KeyCode.PageDown);
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));
        Assert.True(s.D.InjectMouseWheel(new Float2(20.0f, 20.0f), new Float2(0.0f, -1.0f)));
        Assert.True(Near(s.View.ScrollOffset.Y, s.View.ScrollStep));
    }

    [Fact]
    public void ItsBarLiesOverTheContentTheThumbDragsTheTrackPages()
    {
        Scroller s = new Scroller();
        Rect track = s.View.ScrollBarTrack(1);
        Assert.True(track.Height > 0.0f);

        // Over the right edge, on top of the rows.
        Assert.True(Near(track.X, 92.0f));

        Rect thumb = s.View.ScrollBarThumb(1);
        Assert.True(Near(thumb.Height, 100.0f * 100.0f / 300.0f));

        int rowPresses = 0;
        _ = s.Rows[0].AddEventListener(EventType.MouseDown, e => rowPresses++);
        Float2 grab = new Float2(96.0f, thumb.Y + 5.0f);
        s.D.InjectMouseDown(grab, MouseButton.Left);

        // The bar's, not the row's under it.
        Assert.Equal(0, rowPresses);
        Assert.Same(s.View, s.D.PointerCapture);

        s.D.InjectMouseMove(new Float2(96.0f, grab.Y + ((100.0f - thumb.Height) * 0.5f)));

        // Half the travel: half the range.
        Assert.True(Near(s.View.ScrollOffset.Y, 100.0f));
        s.D.InjectMouseUp(new Float2(96.0f, 90.0f), MouseButton.Left);

        s.View.ScrollOffset = new Float2(0.0f, 0.0f);

        // The track below the thumb.
        s.D.InjectMouseDown(new Float2(96.0f, 90.0f), MouseButton.Left);

        // A page down.
        Assert.True(Near(s.View.ScrollOffset.Y, 100.0f));
        s.D.InjectMouseUp(new Float2(96.0f, 90.0f), MouseButton.Left);
    }

    /// Its bars were handled only when the widget left the event unhandled, so a widget taking
    /// presses and moves as its content's left them undraggable, their hover unlit and the
    /// content's cursor over them.
    [Fact]
    public void AWidgetThatTakesEveryPressStillLetsItsBarsBeDraggedWithTheArrowOverThem()
    {
        Scroller s = new Scroller(0);
        PressTakingView view = new PressTakingView
        {
            Position = new Float2(150.0f, 0.0f),
            Size = new Float2(100.0f, 100.0f),
        };

        s.Root.AddChild(view);
        for (int i = 0; i < 6; i++)
        {
            _ = NewPanel(view, st => st.Height = LayoutLength.Px(50.0f));
        }

        // Its content takes text, as the code editor's does.
        view.Cursor = Cursor.Text;
        s.Root.UpdateLayout();

        Rect thumb = view.ScrollBarThumb(1);
        Assert.True(thumb.Height > 0.0f);
        Float2 grab = new Float2(150.0f + 96.0f, thumb.Y + 5.0f);
        s.D.InjectMouseMove(new Float2(160.0f, 50.0f));
        Assert.Equal(Cursor.Text, s.D.Cursor);
        Assert.Equal(1, view.Moves);

        s.D.InjectMouseMove(grab);

        // The arrow over a bar.
        Assert.Equal(Cursor.Default, s.D.Cursor);

        // A move over the bar is the bar's.
        Assert.Equal(1, view.Moves);

        view.Moves = 0;
        s.D.InjectMouseDown(grab, MouseButton.Left);

        // The bar's press, not the content's.
        Assert.Equal(0, view.Presses);

        s.D.InjectMouseMove(new Float2(grab.X, grab.Y + ((100.0f - thumb.Height) * 0.5f)));
        Assert.True(Near(view.ScrollOffset.Y, 100.0f));
        Assert.Equal(0, view.Moves);

        // The thumb's drag keeps the arrow.
        Assert.Equal(Cursor.Default, s.D.Cursor);

        s.D.InjectMouseUp(new Float2(grab.X, 90.0f), MouseButton.Left);

        // Back over the content.
        s.D.InjectMouseMove(new Float2(160.0f, 50.0f));
        Assert.Equal(Cursor.Text, s.D.Cursor);
        s.D.InjectMouseDown(new Float2(160.0f, 50.0f), MouseButton.Left);
        Assert.Equal(1, view.Presses);
        s.D.InjectMouseUp(new Float2(160.0f, 50.0f), MouseButton.Left);
    }

    [Fact]
    public void AFocusedDescendantComesIntoViewByTheLeastThatShowsIt()
    {
        Scroller s = new Scroller();

        // y 200 to 250.
        s.D.FocusNode = s.Rows[4];
        Assert.True(Near(s.View.ScrollOffset.Y, 150.0f));

        // y 50 to 100: above the view now.
        s.D.FocusNode = s.Rows[1];
        Assert.True(Near(s.View.ScrollOffset.Y, 50.0f));
    }

    [Fact]
    public void OverflowFromASheetMakesAnyNodeScrollHiddenClipsWithoutScrolling()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        Panel panel = NewPanel(root, st => { });
        panel.AddClass("list");
        _ = NewPanel(panel, st =>
        {
            st.Height = LayoutLength.Px(500.0f);
            st.Shrink = 0.0f;
        });

        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles, ".list { height: 120px; overflow-y: auto; }");
        styles.ApplyTree(root);
        root.UpdateLayout();
        Assert.True(panel.IsScrollContainer);
        Assert.True(panel.ClipsChildren);
        Assert.True(Near(panel.ScrollRange.Y, 380.0f));

        StyleManager hidden = new StyleManager();
        WidgetFixtures.UseSheet(hidden, ".list { overflow: hidden; }");
        hidden.ApplyTree(root);
        root.UpdateLayout();
        Assert.False(panel.IsScrollContainer);
        Assert.True(panel.ClipsChildren);
    }

    [Fact]
    public void ASmoothScrollEasesThereOnTheGUIsClockAndWheelNotchesAddUp()
    {
        Scroller s = new Scroller(10);
        GUIContext gui = s.Root.Context;
        s.View.ScrollTo(new Float2(0.0f, 200.0f), ScrollBehavior.Smooth);
        Assert.True(s.View.IsSmoothScrolling);
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));
        Assert.True(Near(s.View.ScrollTarget.Y, 200.0f));

        // One time constant: about 63% of the way.
        gui.Update(SceneFixtures.Seconds(0.06));
        float expected = 200.0f * (1.0f - 0.3679f);
        Assert.True(MathF.Abs(s.View.ScrollOffset.Y - expected)
            < 0.01f * (1.0f + MathF.Max(MathF.Abs(s.View.ScrollOffset.Y), expected)));

        for (int i = 0; i < 20; i++)
        {
            gui.Update(SceneFixtures.Seconds(0.05));
        }

        Assert.True(Near(s.View.ScrollOffset.Y, 200.0f));
        Assert.False(s.View.IsSmoothScrolling);

        // `scroll-behavior: smooth` makes the wheel ease; two notches go twice as far.
        s.View.ScrollOffset = new Float2(0.0f, 0.0f);
        s.View.EditLayoutStyle(st => st.Scrolling = ScrollBehavior.Smooth);
        s.Root.UpdateLayout();
        s.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -1.0f));
        s.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -1.0f));
        Assert.True(Near(s.View.ScrollTarget.Y, 80.0f));
        Assert.True(s.View.ScrollOffset.Y < 80.0f);

        // An instant scroll ends the easing where it puts it.
        s.View.ScrollOffset = new Float2(0.0f, 10.0f);
        Assert.False(s.View.IsSmoothScrolling);
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(s.View.ScrollOffset.Y, 10.0f));
    }

    [Fact]
    public void ShiftTurnsTheWheelAcrossAndAScrollerThatOnlyScrollsAcrossTakesIt()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        Panel strip = NewPanel(root, st =>
        {
            st.Direction = FlexDirection.Row;
            st.OverflowX = Overflow.Auto;
        });

        strip.Size = new Float2(100.0f, 60.0f);
        for (int i = 0; i < 4; i++)
        {
            _ = NewPanel(strip, st =>
            {
                st.Width = LayoutLength.Px(80.0f);
                st.Shrink = 0.0f;
            });
        }

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        // A vertical notch.
        d.InjectMouseWheel(new Float2(50.0f, 20.0f), new Float2(0.0f, -1.0f));
        Assert.True(Near(strip.ScrollOffset.X, 40.0f));

        // Both axes may scroll; Shift and a vertical notch go across, and there is no room.
        Scroller s = new Scroller();
        s.View.EditLayoutStyle(st => st.OverflowX = Overflow.Auto);
        _ = NewPanel(s.View, st =>
        {
            st.Width = LayoutLength.Px(300.0f);
            st.Height = LayoutLength.Px(10.0f);
        });

        s.Root.UpdateLayout();
        s.D.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -1.0f), Events.KeyModShift);
        Assert.True(Near(s.View.ScrollOffset.X, 40.0f));
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));
    }

    [Fact]
    public void AtItsEndAScrollerPassesTheWheelOnUnlessItContainsItsOverscroll()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ScrollView outer = new ScrollView
        {
            Size = new Float2(200.0f, 200.0f),
        };

        root.AddChild(outer);

        ScrollView inner = new ScrollView();
        inner.EditLayoutStyle(st =>
        {
            // A scroller on both axes leaves its children their own width.
            st.Width = LayoutLength.Px(150.0f);
            st.Height = LayoutLength.Px(100.0f);
            st.Shrink = 0.0f;
        });

        outer.AddChild(inner);
        _ = NewPanel(inner, st => st.Height = LayoutLength.Px(150.0f));
        _ = NewPanel(outer, st =>
        {
            st.Height = LayoutLength.Px(400.0f);
            st.Shrink = 0.0f;
        });

        root.UpdateLayout();
        EventDispatcher d = root.EventDispatcher;

        // At its end.
        inner.ScrollOffset = new Float2(0.0f, 50.0f);
        d.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -1.0f));

        // Passed on.
        Assert.True(Near(outer.ScrollOffset.Y, 40.0f));

        outer.ScrollOffset = new Float2(0.0f, 0.0f);
        inner.EditLayoutStyle(st => st.Overscroll = OverscrollBehavior.Contain);
        root.UpdateLayout();
        Assert.True(d.InjectMouseWheel(new Float2(50.0f, 50.0f), new Float2(0.0f, -1.0f)));

        // Kept.
        Assert.True(Near(outer.ScrollOffset.Y, 0.0f));
    }

    [Fact]
    public void ASheetSetsScrollBehaviorAndOverscrollBehavior()
    {
        Scroller s = new Scroller();
        s.View.AddClass("soft");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles,
            ".soft { scroll-behavior: smooth; overscroll-behavior: contain; }");

        styles.ApplyTree(s.Root);
        Assert.Equal(ScrollBehavior.Smooth, s.View.LayoutStyle.Scrolling);
        Assert.Equal(OverscrollBehavior.Contain, s.View.LayoutStyle.Overscroll);
    }

    [Fact]
    public void TheBarsAreScrollbarAndScrollbarThumbStyledPerTheirOwnHoverAndDrag()
    {
        Scroller s = new Scroller();
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles,
            "scrollview::scrollbar { background-color: #101010; }"
            + "scrollview::scrollbar-thumb { background-color: #202020; }"
            + "scrollview::scrollbar-thumb:hover { background-color: #303030; }"
            + "scrollview::scrollbar-thumb:active { background-color: #404040; }");

        styles.ApplyTree(s.Root);

        Color Thumb() => s.View.FindPartStyle("scrollbar-thumb")!.Box.BackgroundColor;

        Assert.NotNull(s.View.FindPartStyle("scrollbar"));
        Assert.Equal(CSSValues.ParseColor("#101010")!.Value,
            s.View.FindPartStyle("scrollbar")!.Box.BackgroundColor);
        Assert.Equal(CSSValues.ParseColor("#202020")!.Value, Thumb());

        Rect bar = s.View.ScrollBarThumb(1);
        Float2 onThumb = new Float2(bar.X + (bar.Width * 0.5f), bar.Y + 5.0f);
        s.D.InjectMouseMove(onThumb);
        Assert.NotEqual(0u, s.View.GetPartStates("scrollbar-thumb") & Node.StateHover);
        styles.ApplyTree(s.Root);
        Assert.Equal(CSSValues.ParseColor("#303030")!.Value, Thumb());

        s.D.InjectMouseDown(onThumb, MouseButton.Left);
        styles.ApplyTree(s.Root);
        Assert.Equal(CSSValues.ParseColor("#404040")!.Value, Thumb());
        s.D.InjectMouseUp(onThumb, MouseButton.Left);

        // Over the content, off the bar.
        s.D.InjectMouseMove(new Float2(20.0f, 20.0f));
        Assert.Equal(0u, s.View.GetPartStates("scrollbar-thumb"));
        styles.ApplyTree(s.Root);
        Assert.Equal(CSSValues.ParseColor("#202020")!.Value, Thumb());
    }

    [Fact]
    public void ScrollbarWidthThinsOrHidesTheBarsHiddenItStillScrolls()
    {
        Scroller s = new Scroller();
        Assert.True(Near(s.View.ScrollBarTrack(1).Width, 8.0f));
        s.View.EditLayoutStyle(st => st.BarWidth = ScrollbarWidth.Thin);
        Assert.True(Near(s.View.ScrollBarTrack(1).Width, 5.0f));
        s.View.EditLayoutStyle(st => st.BarWidth = ScrollbarWidth.None);
        Assert.True(Near(s.View.ScrollBarTrack(1).Width, 0.0f));
        s.Root.UpdateLayout();
        s.D.InjectMouseWheel(new Float2(95.0f, 50.0f), new Float2(0.0f, -1.0f));
        Assert.True(Near(s.View.ScrollOffset.Y, 40.0f));
    }

    [Fact]
    public void OverlayBarsShowWhileItScrollsOrIsHoveredThenFade()
    {
        Scroller s = new Scroller();
        s.View.EditLayoutStyle(st => st.BarVisibility = ScrollbarVisibility.Overlay);
        s.Root.UpdateLayout();
        GUIContext gui = s.Root.Context;
        Assert.True(Near(s.View.ScrollbarOpacity, 0.0f));
        s.View.ScrollBy(new Float2(0.0f, 30.0f));
        Assert.True(Near(s.View.ScrollbarOpacity, 1.0f));

        // Lingering.
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(s.View.ScrollbarOpacity, 1.0f));

        // Past the linger, fading.
        gui.Update(SceneFixtures.Seconds(0.45));
        Assert.True(s.View.ScrollbarOpacity < 1.0f);
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(s.View.ScrollbarOpacity, 0.0f));

        // Hovered, it shows and stays.
        s.D.InjectMouseMove(new Float2(50.0f, 50.0f));
        gui.Update(SceneFixtures.Seconds(2.0));
        Assert.True(Near(s.View.ScrollbarOpacity, 1.0f));

        // A sheet chooses it, and the width.
        Scroller t = new Scroller();
        t.View.AddClass("slim");
        StyleManager styles = new StyleManager();
        WidgetFixtures.UseSheet(styles,
            ".slim { scrollbar-width: thin; scrollbar-visibility: overlay; }");

        styles.ApplyTree(t.Root);
        Assert.Equal(ScrollbarWidth.Thin, t.View.LayoutStyle.BarWidth);
        Assert.Equal(ScrollbarVisibility.Overlay, t.View.LayoutStyle.BarVisibility);
    }

    [Fact]
    public void AFingerThatStaysPutTapsOneThatMovesPansCancellingThePress()
    {
        Scroller s = new Scroller(10);
        s.WidenRows();
        int clicks = 0;
        int cancels = 0;
        _ = s.Rows[1].AddEventListener(EventType.MouseClick, e => clicks++);
        _ = s.Rows[1].AddEventListener(EventType.PointerCancel, e => cancels++);
        EventDispatcher d = s.D;

        // Row 1 (50 to 100).
        d.InjectTouchDown(1, new Float2(40.0f, 70.0f));

        // Within the slop.
        d.InjectTouchMove(1, new Float2(42.0f, 74.0f));
        d.InjectTouchUp(1, new Float2(42.0f, 74.0f));
        Assert.Equal(1, clicks);
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));

        d.InjectTouchDown(1, new Float2(40.0f, 90.0f));

        // Past the slop: a pan.
        d.InjectTouchMove(1, new Float2(40.0f, 75.0f));
        Assert.True(d.IsPanning);
        Assert.Equal(1, cancels);

        // The content keeps to the finger.
        Assert.True(Near(s.View.ScrollOffset.Y, 15.0f));
        d.InjectTouchMove(1, new Float2(40.0f, 50.0f));
        Assert.True(Near(s.View.ScrollOffset.Y, 40.0f));

        // Let go still: no fling, no click.
        d.InjectTouchUp(1, new Float2(40.0f, 50.0f));
        Assert.False(d.IsPanning);
        Assert.False(s.View.IsFlinging);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ThePanSlopIsInDIPsAFingersTwelvePixelWobbleTapsOnADisplayOfScaleTwoAndPansAtOne()
    {
        {
            Scroller s = new Scroller(10);
            s.WidenRows();

            // Device pixels twice the root's units: row 1 is 100 to 200 down.
            s.Root.DisplayScale = 2.0f;
            s.Root.UpdateLayout();
            int clicks = 0;
            _ = s.Rows[1].AddEventListener(EventType.MouseClick, e => clicks++);
            EventDispatcher d = s.D;
            d.InjectTouchDown(1, new Float2(80.0f, 140.0f));

            // 6 DIPs: within the 8.
            d.InjectTouchMove(1, new Float2(80.0f, 152.0f));
            Assert.False(d.IsPanning);
            d.InjectTouchUp(1, new Float2(80.0f, 152.0f));
            Assert.Equal(1, clicks);
        }

        {
            Scroller s = new Scroller(10);
            s.WidenRows();
            EventDispatcher d = s.D;
            d.InjectTouchDown(1, new Float2(40.0f, 70.0f));

            // 12 DIPs: past it.
            d.InjectTouchMove(1, new Float2(40.0f, 82.0f));
            Assert.True(d.IsPanning);
            d.InjectTouchUp(1, new Float2(40.0f, 82.0f));
        }
    }

    [Fact]
    public void LetGoMovingAPanFlingsOnSlowingAndANewFingerCatchesIt()
    {
        // 2000 tall: room to glide.
        Scroller s = new Scroller(40);
        s.WidenRows();
        GUIContext gui = s.Root.Context;
        EventDispatcher d = s.D;
        int clicks = 0;
        foreach (Panel row in s.Rows)
        {
            _ = row.AddEventListener(EventType.MouseClick, e => clicks++);
        }

        d.InjectTouchDown(1, new Float2(40.0f, 95.0f));

        // 15 pixels a step at 60 Hz: 900 pixels a second upward.
        for (int i = 1; i <= 5; i++)
        {
            gui.Update(SceneFixtures.Seconds(1.0 / 60.0));
            d.InjectTouchMove(1, new Float2(40.0f, 95.0f - (15.0f * i)));
        }

        d.InjectTouchUp(1, new Float2(40.0f, 20.0f));
        Assert.True(s.View.IsFlinging);
        float released = s.View.ScrollOffset.Y;
        Assert.True(Near(released, 75.0f));
        gui.Update(SceneFixtures.Seconds(0.1));
        float early = s.View.ScrollOffset.Y - released;
        gui.Update(SceneFixtures.Seconds(0.1));
        float later = s.View.ScrollOffset.Y - released - early;
        Assert.True(early > 0.0f);

        // Slowing.
        Assert.True(later < early);

        // Caught.
        d.InjectTouchDown(2, new Float2(40.0f, 50.0f));
        Assert.False(s.View.IsFlinging);
        float caughtAt = s.View.ScrollOffset.Y;
        d.InjectTouchUp(2, new Float2(40.0f, 50.0f));
        gui.Update(SceneFixtures.Seconds(0.5));
        Assert.True(Near(s.View.ScrollOffset.Y, caughtAt));

        // Neither the pan nor the catch clicked a row.
        Assert.Equal(0, clicks);

        // Left alone, a fling stops by itself (or at the end).
        d.InjectTouchDown(3, new Float2(40.0f, 95.0f));
        for (int i = 1; i <= 5; i++)
        {
            gui.Update(SceneFixtures.Seconds(1.0 / 60.0));
            d.InjectTouchMove(3, new Float2(40.0f, 95.0f - (15.0f * i)));
        }

        d.InjectTouchUp(3, new Float2(40.0f, 20.0f));
        for (int i = 0; (i < 200) && s.View.IsFlinging; i++)
        {
            gui.Update(SceneFixtures.Seconds(1.0 / 60.0));
        }

        Assert.False(s.View.IsFlinging);
    }

    [Fact]
    public void OnlyAFingerPansASidewaysFingerOverAScrollerThatCannotMoveAcrossPressesOn()
    {
        Scroller s = new Scroller(10);
        s.WidenRows();
        EventDispatcher d = s.D;
        d.InjectMouseDown(new Float2(40.0f, 90.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(40.0f, 40.0f));
        d.InjectMouseUp(new Float2(40.0f, 40.0f), MouseButton.Left);
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));

        int cancels = 0;
        _ = s.Rows[1].AddEventListener(EventType.PointerCancel, e => cancels++);
        d.InjectTouchDown(1, new Float2(20.0f, 70.0f));

        // Across: nothing scrolls that way.
        d.InjectTouchMove(1, new Float2(60.0f, 72.0f));
        Assert.False(d.IsPanning);
        Assert.Equal(0, cancels);
        d.InjectTouchUp(1, new Float2(60.0f, 72.0f));
    }

    [Fact]
    public void APadsRightStickScrollsTheNearestScrollerAroundTheFocus()
    {
        Scroller s = new Scroller(40);
        GUIContext gui = s.Root.Context;
        EventDispatcher d = s.D;
        d.FocusNode = s.Rows[0];

        // Within the dead zone.
        d.ScrollStick = new Float2(0.0f, 0.15f);
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.True(Near(s.View.ScrollOffset.Y, 0.0f));

        // All the way: 1400 pixels a second.
        d.ScrollStick = new Float2(0.0f, 1.0f);
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.True(Near(s.View.ScrollOffset.Y, 140.0f));

        // Half way past the dead zone, squared: a quarter.
        d.ScrollStick = new Float2(0.0f, -0.6f);
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.True(Near(s.View.ScrollOffset.Y, 140.0f - 35.0f));

        // Let go.
        d.ScrollStick = new Float2(0.0f, 0.0f);
        gui.Update(SceneFixtures.Seconds(0.1));
        Assert.True(Near(s.View.ScrollOffset.Y, 105.0f));

        // With no focus, the scroller under the pointer.
        d.FocusNode = null;
        d.InjectMouseMove(new Float2(40.0f, 40.0f));
        d.ScrollStick = new Float2(0.0f, 1.0f);
        gui.Update(SceneFixtures.Seconds(0.05));
        Assert.True(Near(s.View.ScrollOffset.Y, 175.0f));
    }

    [Fact]
    public void APanMovesTheContentWithTheFingerAtADisplayScaleInTheViewsOwnUnits()
    {
        Scroller s = new Scroller(10);
        s.WidenRows();

        // A finger moves in device pixels, twice the view's units.
        s.Root.DisplayScale = 2.0f;
        s.Root.UpdateLayout();
        EventDispatcher d = s.D;
        d.InjectTouchDown(1, new Float2(80.0f, 180.0f));

        // 30 device pixels up: 15 of the view's.
        d.InjectTouchMove(1, new Float2(80.0f, 150.0f));
        Assert.True(d.IsPanning);
        Assert.True(Near(s.View.ScrollOffset.Y, 15.0f));
        d.InjectTouchUp(1, new Float2(80.0f, 150.0f));
    }

    /// A 100 by 100 scroll view at the root's corner holding `count` 50-high rows (panels, each a
    /// tab stop).
    private sealed class Scroller
    {
        public Scroller(int count = 6)
        {
            Root = SceneFixtures.NewScene();
            Root.Size = new Float2(300.0f, 300.0f);
            View = new ScrollView
            {
                Position = new Float2(0.0f, 0.0f),
                Size = new Float2(100.0f, 100.0f),
            };

            Root.AddChild(View);
            for (int i = 0; i < count; i++)
            {
                _ = AddRow();
            }

            Root.UpdateLayout();
        }

        public SceneRoot Root { get; }

        public ScrollView View { get; }

        public List<Panel> Rows { get; } = [];

        public EventDispatcher D => Root.EventDispatcher;

        public Panel AddRow()
        {
            Panel row = new Panel();
            row.EditLayoutStyle(s => s.Height = LayoutLength.Px(50.0f));
            row.TabFocusable = true;
            View.AddChild(row);
            Rows.Add(row);
            return row;
        }

        /// The rows are their content's width (none) in a scroller on both axes; a finger test
        /// needs them under it.
        public void WidenRows()
        {
            foreach (Panel row in Rows)
            {
                row.EditLayoutStyle(s => s.Width = LayoutLength.Px(80.0f));
            }

            Root.UpdateLayout();
        }
    }

    /// A view that takes every press and move as its content's, as the code editor places its
    /// caret.
    private sealed class PressTakingView : ScrollView
    {
        public int Presses { get; set; }

        public int Moves { get; set; }

        protected override void OnMouseDown(MouseEvent e)
        {
            ArgumentNullException.ThrowIfNull(e);

            Presses++;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEvent e)
        {
            ArgumentNullException.ThrowIfNull(e);

            Moves++;
            e.Handled = true;
        }
    }
}
