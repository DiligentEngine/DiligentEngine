using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// A root 400 by 300 holding a panel at (20, 20), 300 by 200, with three tab stops in a row.
internal sealed class OverlayBed
{
    public OverlayBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Panel = new UIWidget
        {
            Tag = "panel",
            Position = new Float2(20.0f, 20.0f),
            Size = new Float2(300.0f, 200.0f),
        };

        Root.AddChild(Panel);
        for (int i = 0; i < 3; i++)
        {
            UIWidget w = new UIWidget
            {
                Tag = "stop",
                TabFocusable = true,
                Position = new Float2(10.0f + (60.0f * i), 10.0f),
                Size = new Float2(50.0f, 20.0f),
            };

            Panel.AddChild(w);
            Stops.Add(w);
        }

        _ = Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public UIWidget Panel { get; }

    public List<UIWidget> Stops { get; } = [];

    public EventDispatcher D => Root.EventDispatcher;

    /// The vertices a draw makes with `overlay` on.
    public int Draw(DebugOverlay overlay)
    {
        Root.DebugOverlay = overlay;
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        Root.DrawFrame(dc);
        VGBatch batch = canvas.GetBatch();
        return batch.Vertices.Count + batch.BoxVertices.Count;
    }
}

/// The debug overlay: what the input half reads (the tab stops in Tab's order, the focus, the node
/// under the pointer) and that it draws each part only when asked.
///
/// ALL SIX CASES OF THE BEEF SUITE.
public class DebugOverlayTests
{
    [Fact]
    public void TheTabStopsComeInTabsOrderAndTheOverlayNumbersAndJoinsThem()
    {
        OverlayBed bed = new OverlayBed();
        EventDispatcher d = bed.D;
        List<Node> stops = [];
        d.TabStops(stops);
        Assert.Equal(3, stops.Count);
        for (int i = 0; i < 3; i++)
        {
            Assert.Same(bed.Stops[i], stops[i]);
        }

        // A stop no longer: not numbered.
        bed.Stops[1].TabFocusable = false;
        stops.Clear();
        d.TabStops(stops);
        Assert.Equal(2, stops.Count);
        bed.Stops[1].TabFocusable = true;

        int none = bed.Draw(new DebugOverlay());
        DebugOverlay tabs = new DebugOverlay
        {
            TabOrder = true,
        };

        Assert.True(bed.Draw(tabs) > none);
    }

    [Fact]
    public void TheFocusPathAndThePointerDrawOnlyWithSomethingFocusedAndSomethingUnderThePointer()
    {
        OverlayBed bed = new OverlayBed();
        EventDispatcher d = bed.D;
        DebugOverlay focus = new DebugOverlay
        {
            FocusPath = true,
        };

        int none = bed.Draw(new DebugOverlay());

        // Nothing focused.
        Assert.Equal(none, bed.Draw(focus));
        d.FocusNode = bed.Stops[2];
        Assert.True(bed.Draw(focus) > none);

        DebugOverlay pointer = new DebugOverlay
        {
            Pointer = true,
        };

        Assert.Equal(none, bed.Draw(pointer));

        // Over the first stop.
        _ = d.InjectMouseMove(new Float2(45.0f, 35.0f));
        Assert.Same(bed.Stops[0], d.OverNode);
        Assert.True(bed.Draw(pointer) > none);
    }

    [Fact]
    public void TheLayoutHalfAndTheInputHalfAreSeparate()
    {
        DebugOverlay layout = DebugOverlay.Layout;
        Assert.True(layout.AnyLayout);
        Assert.False(layout.AnyInput);
        DebugOverlay input = DebugOverlay.Input;
        Assert.True(input.AnyInput);
        Assert.False(input.AnyLayout);
        Assert.False(new DebugOverlay().Any);
    }

    [Fact]
    public void AWidgetUnderANodeOutOfTheLayoutIsNoTabStopAndTakesNoArrowMove()
    {
        OverlayBed bed = new OverlayBed();
        EventDispatcher d = bed.D;

        // A page switched away.
        bed.Stops[1].Displayed = false;
        List<Node> stops = [];
        d.TabStops(stops);
        Assert.Equal(2, stops.Count);
        Assert.Same(bed.Stops[0], stops[0]);
        Assert.Same(bed.Stops[2], stops[1]);
        d.FocusNode = bed.Stops[0];
        Assert.True(d.MoveFocus(NavDirection.Right));

        // Past the one out of the layout.
        Assert.Same(bed.Stops[2], d.FocusNode);
        bed.Panel.Displayed = false;
        stops.Clear();
        d.TabStops(stops);
        Assert.Empty(stops);
    }

    [Fact]
    public void AnArrowMoveKeepsWhatItWeighedTheOneChosenThoseBeatenThoseBehind()
    {
        OverlayBed bed = new OverlayBed();
        EventDispatcher d = bed.D;
        Assert.False(d.LastNavigation.Any);
        d.FocusNode = bed.Stops[0];
        Assert.True(d.MoveFocus(NavDirection.Right));
        NavTrace trace = d.LastNavigation;
        Assert.True(trace.Any);
        Assert.Equal(NavDirection.Right, trace.Direction);

        // The first stop, in the world.
        Assert.True(NodeFixtures.Near(trace.From.X, 30.0f));

        // The other two.
        Assert.Equal(2, trace.Candidates.Count);
        int chosen = 0;
        int beaten = 0;
        foreach (NavCandidate c in trace.Candidates)
        {
            chosen += (c.Verdict == NavVerdict.Chosen) ? 1 : 0;
            beaten += (c.Verdict == NavVerdict.Beaten) ? 1 : 0;
            if (c.Verdict == NavVerdict.Chosen)
            {
                // The nearest, the second stop.
                Assert.True(NodeFixtures.Near(c.Bounds.X, 90.0f));
            }
        }

        Assert.Equal(1, chosen);
        Assert.Equal(1, beaten);

        // Back left from the second: the first chosen, the third behind.
        Assert.True(d.MoveFocus(NavDirection.Left));
        int behind = 0;
        foreach (NavCandidate c in d.LastNavigation.Candidates)
        {
            behind += (c.Verdict == NavVerdict.Behind) ? 1 : 0;
        }

        Assert.Equal(1, behind);

        int none = bed.Draw(new DebugOverlay());
        DebugOverlay nav = new DebugOverlay
        {
            Navigation = true,
        };

        Assert.True(bed.Draw(nav) > none);
    }

    [Fact]
    public void ANodeThatInvalidatedItselfFlashesOnceAndTheFlashesKeepFramesComingWhileTheyFade()
    {
        OverlayBed bed = new OverlayBed();
        DebugOverlay flash = new DebugOverlay
        {
            RedrawFlash = true,
        };

        // Drawn once: nothing new since.
        _ = bed.Draw(new DebugOverlay());
        Assert.Equal(0, bed.Root.RedrawFlashCount);

        // Turning it on invalidates the root, which never flashes.
        _ = bed.Draw(flash);
        Assert.Equal(0, bed.Root.RedrawFlashCount);

        // It alone, not the panel holding it.
        bed.Stops[1].Alpha = 0.5f;
        _ = bed.Draw(flash);
        Assert.Equal(1, bed.Root.RedrawFlashCount);
        Assert.True(bed.Root.NeedsFrame());
        Assert.True(bed.Root.LastFrameStats.Reasons.Overlay);

        // Nothing changed: no new flash (the old one still fades).
        _ = bed.Draw(flash);
        Assert.Equal(1, bed.Root.RedrawFlashCount);

        bed.Stops[0].Alpha = 0.5f;

        // Off: nothing recorded.
        _ = bed.Draw(new DebugOverlay());
        Assert.Equal(1, bed.Root.RedrawFlashCount);
    }
}
