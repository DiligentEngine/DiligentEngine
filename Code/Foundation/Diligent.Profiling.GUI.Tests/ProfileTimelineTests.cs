using System.Collections.Generic;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Profiling.Tests;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI.Tests;

/// The timeline: the frames chosen as lanes (each thread, then the GPU) with their scopes by depth,
/// fitted when the frames change; scopes too narrow to draw gathered into one block with their
/// count; a click choosing a scope's name (on nothing, none), the hover naming it; a double click
/// zooming to a scope or fitting again; the wheel zooming about the pointer, Shift and the wheel
/// scrolling the lanes, a drag panning; a drag on the ruler marking a span, a click there letting
/// it go; a lane folded to one row.
public class ProfileTimelineTests
{
    [Fact]
    public void ALanePerThreadThenTheGpusTheScopesByDepthFittedToTheFrames()
    {
        Bed bed = new Bed();
        Assert.True(Near(bed.Timeline.ViewBegin, 1009.9));
        Assert.True(Near(bed.Timeline.ViewEnd, 1020.1));
        IReadOnlyList<ProfileTimeline.Lane> lanes = bed.Timeline.Lanes;
        Assert.Equal(3, lanes.Count);
        Assert.Equal("Main", lanes[0].Name);
        Assert.Equal(2u, lanes[0].Depths);
        Assert.True(Near(lanes[0].Y, 42.0));
        Assert.Equal("Worker", lanes[1].Name);
        Assert.True(Near(lanes[1].Y, 84.0));
        Assert.True(lanes[2].Gpu);
        Assert.True(Near(lanes[2].Y, 108.0));

        int physics = bed.BarOf(bed.Physics);
        Assert.True(physics >= 0);
        ProfileTimeline.Bar bar = bed.Timeline.Bars[physics];
        Assert.Equal(0u, bar.LaneIndex);
        Assert.Equal(1u, bar.Depth);
        Assert.True(Near(bar.Box.X, Bed.X(1012.0), 0.5));
        Assert.True(Near(bar.Box.Y, 61.0));
        int shadows = bed.BarOf(bed.Shadows, true);
        Assert.True(shadows >= 0);
        Assert.Equal(2u, bed.Timeline.Bars[shadows].LaneIndex);

        // Frame 2's: not chosen.
        Assert.True(bed.BarOf(bed.Tiny) < 0);
    }

    [Fact]
    public void ScopesTooNarrowToDrawGatherIntoOneBlockWithTheirCount()
    {
        Bed bed = new Bed();
        bed.Focus.SetFrame(2);
        bool found = false;
        foreach (ProfileTimeline.Bar bar in bed.Timeline.Bars)
        {
            if (bar.Merged > 0)
            {
                Assert.Equal(30u, bar.Merged);
                Assert.Equal(1u, bar.Depth);
                found = true;
            }
        }

        Assert.True(found);

        // Zoomed in, they are scopes of their own again.
        Assert.True(bed.BarOf(bed.Update) >= 0);

        // Frame 2 starts at 1020.
        bed.Timeline.ZoomTo(1020.0 + 100.0, 1020.0 + 130.0);
        int tiny = 0;
        foreach (ProfileTimeline.Bar bar in bed.Timeline.Bars)
        {
            if ((bar.Name == bed.Tiny) && (bar.Merged == 0))
            {
                tiny++;
            }
        }

        Assert.Equal(30, tiny);
    }

    [Fact]
    public void AClickChoosesAScopesNameOnNothingNoneTheHoverNamesIt()
    {
        Bed bed = new Bed();

        // Physics.
        bed.Click(new Float2(Bed.X(1014.0), 69.0f));
        Assert.True(bed.Focus.Name.Is(bed.Physics, false));
        Assert.True(bed.Timeline.IsChosen(bed.Timeline.Bars[bed.BarOf(bed.Physics)]));
        Assert.False(bed.Timeline.IsChosen(bed.Timeline.Bars[bed.BarOf(bed.Update)]));
        bed.Pause();

        // The GPU's Shadows.
        bed.Click(new Float2(Bed.X(1014.0), 117.0f));
        Assert.True(bed.Focus.Name.Is(bed.Shadows, true));
        bed.Pause();

        // Under the lanes.
        bed.Click(new Float2(400.0f, 250.0f));
        Assert.False(bed.Focus.Name.Any);

        _ = bed.D.InjectMouseMove(new Float2(Bed.X(1015.0), 51.0f));
        int hovered = bed.Timeline.HoveredBar;
        Assert.True(hovered >= 0);
        Assert.Equal(bed.Update, bed.Timeline.Bars[hovered].Name);
        Assert.Equal("Update  8.000 ms", bed.Timeline.TooltipText);
    }

    [Fact]
    public void ADoubleClickZoomsToAScopeOnNothingFitsFitInTheCornerFits()
    {
        Bed bed = new Bed();

        // Physics, 1012 to 1016.
        bed.DoubleClick(new Float2(Bed.X(1014.0), 69.0f));
        Assert.True(Near(bed.Timeline.ViewBegin, 1011.96));
        Assert.True(Near(bed.Timeline.ViewEnd, 1016.04));
        bed.Pause();
        bed.DoubleClick(new Float2(400.0f, 250.0f));
        Assert.True(Near(bed.Timeline.ViewBegin, 1009.9));
        bed.Timeline.ZoomTo(1012.0, 1013.0);
        bed.Pause();

        // The corner.
        bed.Click(new Float2(60.0f, 18.0f));
        Assert.True(Near(bed.Timeline.ViewEnd, 1020.1));
    }

    [Fact]
    public void TheWheelZoomsAboutThePointerShiftAndTheWheelScrollADragPans()
    {
        Bed bed = new Bed();
        float x = Bed.X(1015.0);
        _ = bed.D.InjectMouseWheel(new Float2(x, 51.0f), new Float2(0.0f, 1.0f));
        Assert.True(Near(bed.Timeline.ViewEnd - bed.Timeline.ViewBegin, 10.2 / 1.25));

        // The time under the pointer stays.
        Assert.True(Near(bed.Timeline.TickAt(x), 1015.0));

        double before = bed.Timeline.ViewBegin;

        // Right: earlier time.
        bed.Drag(new Float2(400.0f, 51.0f), new Float2(460.0f, 51.0f));
        Assert.True(bed.Timeline.ViewBegin < before);

        // A drag chooses nothing.
        Assert.False(bed.Focus.Name.Any);

        // Not enough lanes to scroll in 300 pixels: the scroll stays at the top.
        _ = bed.D.InjectMouseWheel(
            new Float2(x, 51.0f), new Float2(0.0f, -1.0f), Events.KeyModShift);
        Assert.Equal(0.0f, bed.Timeline.LaneScroll);
    }

    [Fact]
    public void ADragOnTheRulerMarksASpanAClickThereLetsItGo()
    {
        Bed bed = new Bed();
        bed.Drag(new Float2(Bed.X(1012.0), 10.0f), new Float2(Bed.X(1016.0), 10.0f));
        Assert.True(bed.Focus.Span.Any);
        Assert.Equal(1012, bed.Focus.Span.BeginTick);
        Assert.Equal(1016, bed.Focus.Span.EndTick);
        bed.Pause();
        bed.Click(new Float2(Bed.X(1018.0), 10.0f));
        Assert.False(bed.Focus.Span.Any);
    }

    [Fact]
    public void AClickOnALanesArrowFoldsItToOneRowOfItsTopScopes()
    {
        Bed bed = new Bed();

        // Main's arrow.
        bed.Click(new Float2(8.0f, 51.0f));
        Assert.True(bed.Timeline.IsFolded(0));
        IReadOnlyList<ProfileTimeline.Lane> lanes = bed.Timeline.Lanes;
        Assert.True(lanes[0].Folded);
        Assert.True(Near(lanes[0].Height, ProfileTimeline.RowHeight));
        Assert.True(Near(lanes[1].Y, 66.0));
        Assert.True(bed.BarOf(bed.Physics) < 0);
        Assert.True(bed.BarOf(bed.Update) >= 0);
        bed.Pause();
        bed.Click(new Float2(8.0f, 51.0f));
        Assert.False(bed.Timeline.IsFolded(0));
    }

    private static bool Near(double a, double b, double epsilon = 1e-3) =>
        CoreMath.Abs(a - b) <= epsilon;

    /// A timeline 728 by 300 (names 128, the plot 600), frame 1 chosen: ticks 1010 to 1020 shown as
    /// 1009.9 to 1020.1, a tick 600 / 10.2 pixels. Lanes: Main at 42 (two rows), Worker at 84, GPU
    /// at 108.
    private sealed class Bed
    {
        public Bed()
        {
            Update = Source.Name("Update");
            Physics = Source.Name("Physics");
            Render = Source.Name("Render");
            Job = Source.Name("Job");
            Shadows = Source.Name("Shadows");
            Lighting = Source.Name("Lighting");
            Tiny = Source.Name("Tiny");
            uint worker = Source.Thread("Worker");
            FrameRecord f0 = Source.AddFrame(10);
            KnownSource.AddScope(f0, Update, 0, 0, 8);
            FrameRecord f1 = Source.AddFrame(10);
            KnownSource.AddScope(f1, Physics, 1, 2, 6);
            KnownSource.AddScope(f1, Render, 1, 6, 8);
            KnownSource.AddScope(f1, Update, 0, 1, 9);
            KnownSource.AddScopeOn(f1, worker, Job, 0, 2, 7);
            KnownSource.AddPass(f1, Shadows, 3, 5);
            KnownSource.AddPass(f1, Lighting, 5, 9);

            // Frame 2, a second long: thirty scopes of a tick under one, too narrow to draw apart.
            FrameRecord f2 = Source.AddFrame(1000);
            for (long i = 0; i < 30; i++)
            {
                KnownSource.AddScope(f2, Tiny, 1, 100 + i, 101 + i);
            }

            KnownSource.AddScope(f2, Update, 0, 0, 900);

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(800.0f, 400.0f),
            };

            Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
            Timeline.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(728.0f);
                s.Height = LayoutLength.Px(300.0f);
            });

            _ = Root.AddChild(Timeline);
            Timeline.Focus = Focus;
            Focus.SetSource(Source);
            Focus.SetFrame(1);
            Root.UpdateLayout();

            // Laid out now: the frames fill the plot.
            Timeline.FitView();
        }

        public KnownSource Source { get; } = new KnownSource();

        public SceneRoot Root { get; }

        public ProfileFocus Focus { get; } = new ProfileFocus();

        public ProfileTimeline Timeline { get; } = new ProfileTimeline();

        public uint Update { get; }

        public uint Physics { get; }

        public uint Render { get; }

        public uint Job { get; }

        public uint Shadows { get; }

        public uint Lighting { get; }

        public uint Tiny { get; }

        public EventDispatcher D => Root.EventDispatcher!;

        public static float X(double tick) =>
            128.0f + (float)((tick - 1009.9) / 10.2 * 600.0);

        public void Click(Float2 at, uint modifiers = 0)
        {
            _ = D.InjectMouseMove(at, modifiers);
            _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
            _ = D.InjectMouseUp(at, MouseButton.Left, modifiers);
        }

        public void DoubleClick(Float2 at)
        {
            Click(at);
            _ = D.InjectMouseDown(at, MouseButton.Left);
            _ = D.InjectMouseUp(at, MouseButton.Left);
        }

        public void Drag(Float2 from, Float2 to)
        {
            _ = D.InjectMouseMove(from);
            _ = D.InjectMouseDown(from, MouseButton.Left);
            _ = D.InjectMouseMove(
                new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f));
            _ = D.InjectMouseMove(to);
            _ = D.InjectMouseUp(to, MouseButton.Left);
        }

        public void Pause() => Click(new Float2(790.0f, 390.0f));

        /// The bar of `name` (not a block), its index in Bars; -1: none.
        public int BarOf(uint name, bool gpu = false)
        {
            IReadOnlyList<ProfileTimeline.Bar> bars = Timeline.Bars;
            for (int i = 0; i < bars.Count; i++)
            {
                if ((bars[i].Name == name) && (bars[i].Gpu == gpu) && (bars[i].Merged == 0))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
