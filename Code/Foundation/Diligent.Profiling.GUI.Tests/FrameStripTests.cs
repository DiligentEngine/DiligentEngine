using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Profiling.Tests;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI.Tests;

/// The frame strip and the counters' plots on one frame axis: the axis fitting the source and
/// following it until a zoom or a pan; a column a frame, or the frames sharing a pixel as one
/// showing the longest; the budget's scale; a click choosing a frame, a drag a range, a double
/// click fitting again; the name chosen drawn as its share of each frame; a counter's value each
/// frame; and each frame's totals taken once and kept.
public class FrameStripTests
{
    [Fact]
    public void TheAxisFitsTheSourceAndFollowsItUntilAZoomOrAPanKeptOverTheFrames()
    {
        Bed bed = new Bed();
        Assert.True(bed.Axis.Fits);
        Assert.Equal(0.0, bed.Axis.First);
        Assert.Equal(40.0, bed.Axis.Count);

        for (int i = 0; i < 10; i++)
        {
            _ = bed.Source.AddFrame(10);
        }

        bed.Focus.SourceGrew();

        // Fitting: it follows.
        Assert.Equal(50.0, bed.Axis.Count);

        bed.Axis.ZoomAbout(25.0, 2.0);
        Assert.False(bed.Axis.Fits);
        Assert.Equal(25.0, bed.Axis.Count);

        // Frame 25 stays halfway.
        Assert.True(Near(bed.Axis.First, 12.5));
        _ = bed.Source.AddFrame(10);
        bed.Focus.SourceGrew();

        // Not fitting: it stays.
        Assert.Equal(25.0, bed.Axis.Count);

        bed.Axis.ZoomAbout(25.0, 1000.0);
        Assert.Equal(FrameAxis.MinFrames, bed.Axis.Count);
        bed.Axis.ZoomAbout(25.0, 0.0001);

        // Never more than every frame.
        Assert.Equal(51.0, bed.Axis.Count);
        bed.Axis.PanBy(-100.0);

        // Kept over the frames.
        Assert.Equal(0.0, bed.Axis.First);
    }

    [Fact]
    public void AColumnAFrameOrTheFramesSharingAPixelAsOneShowingTheLongest()
    {
        Bed bed = new Bed();
        List<FrameColumn> columns = [];
        bed.Strip.GetColumns(columns);
        Assert.Equal(40, columns.Count);
        Assert.Equal(7u, columns[7].First);
        Assert.True(Near(columns[7].X, 70.0));
        Assert.True(Near(columns[7].Width, 10.0));

        // Two thousand frames over 400 pixels: five a column; the hitch shows in its column.
        KnownSource many = new KnownSource();
        for (int n = 0; n < 2000; n++)
        {
            _ = many.AddFrame((n == 1003) ? 40 : 10);
        }

        bed.Focus.SetSource(many);
        bed.Strip.GetColumns(columns);
        Assert.Equal(400, columns.Count);
        Assert.Equal(1000u, columns[200].First);
        Assert.Equal(1004u, columns[200].Last);
        List<FrameColumnTimes> times = [];
        bed.Strip.GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);
        Assert.True(Near(times[200].CpuMs, 40.0));
        Assert.True(Near(times[199].CpuMs, 10.0));

        // Before `many` goes.
        bed.Focus.SetSource(bed.Source);
    }

    [Fact]
    public void TheScaleIsTwiceTheBudgetOrWithoutOneTheLongestShownRoundedUp()
    {
        Bed bed = new Bed();
        List<FrameColumn> columns = [];
        bed.Strip.GetColumns(columns);
        List<FrameColumnTimes> times = [];
        bed.Strip.GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);

        // The 50 ms frame, already round.
        Assert.True(Near(bed.Strip.ScaleMs(CollectionsMarshal.AsSpan(times)), 50.0));
        bed.Strip.BudgetMs = 16.0f;
        Assert.True(Near(bed.Strip.ScaleMs(CollectionsMarshal.AsSpan(times)), 32.0));
        bed.Strip.BudgetMs = 0.0f;
        FrameColumnTimes longer = times[20];
        longer.CpuMs = 61.0f;
        times[20] = longer;
        Assert.True(Near(bed.Strip.ScaleMs(CollectionsMarshal.AsSpan(times)), 100.0));
    }

    [Fact]
    public void AClickChoosesAFrameADragARangeADoubleClickFitsAgain()
    {
        Bed bed = new Bed();
        bed.Click(Bed.At(7));
        Assert.False(bed.Focus.Frames.Empty);
        Assert.Equal(7u, bed.Focus.Frames.First);
        Assert.Equal(7u, bed.Focus.Frames.Last);
        Assert.Equal(1, bed.Picked);

        bed.Pause();
        _ = bed.D.InjectMouseMove(Bed.At(12));
        _ = bed.D.InjectMouseDown(Bed.At(12), MouseButton.Left);
        _ = bed.D.InjectMouseMove(Bed.At(10));
        _ = bed.D.InjectMouseMove(Bed.At(9));
        _ = bed.D.InjectMouseUp(Bed.At(9), MouseButton.Left);
        Assert.Equal(9u, bed.Focus.Frames.First);
        Assert.Equal(12u, bed.Focus.Frames.Last);

        // The chosen frames' columns say so.
        List<FrameColumn> columns = [];
        bed.Strip.GetColumns(columns);
        List<FrameColumnTimes> times = [];
        bed.Strip.GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);
        Assert.True(times[10].Chosen);
        Assert.False(times[13].Chosen);

        // The wheel zooms (and stops fitting); a double click fits again.
        bed.Pause();
        _ = bed.D.InjectMouseWheel(Bed.At(20), new Float2(0.0f, 1.0f));
        Assert.False(bed.Axis.Fits);
        Assert.True(bed.Axis.Count < 40.0);
        bed.Pause();
        _ = bed.D.InjectMouseMove(Bed.At(5));
        _ = bed.D.InjectMouseDown(Bed.At(5), MouseButton.Left);
        _ = bed.D.InjectMouseUp(Bed.At(5), MouseButton.Left);
        _ = bed.D.InjectMouseDown(Bed.At(5), MouseButton.Left);
        _ = bed.D.InjectMouseUp(Bed.At(5), MouseButton.Left);
        Assert.True(bed.Axis.Fits);
        Assert.Equal(40.0, bed.Axis.Count);
    }

    [Fact]
    public void TheNameChosenIsItsShareOfEachFrameTheHoverNamesTheFrame()
    {
        Bed bed = new Bed();
        List<FrameColumn> columns = [];
        bed.Strip.GetColumns(columns);
        List<FrameColumnTimes> times = [];
        bed.Strip.GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);
        Assert.Equal(0.0f, times[20].ChosenMs);
        bed.Focus.ChooseName(bed.Update, false);
        bed.Strip.GetColumnTimes(CollectionsMarshal.AsSpan(columns), times);
        Assert.True(Near(times[20].ChosenMs, 30.0));
        Assert.True(Near(times[3].ChosenMs, 4.0));

        _ = bed.D.InjectMouseMove(Bed.At(20));
        Assert.Equal("Frame 20: 50.00 ms, Update 30.00 ms", bed.Strip.TooltipText);
    }

    [Fact]
    public void ACountersValueEachFrameTheMostOfAColumnsTheHoverNamesIt()
    {
        Bed bed = new Bed();
        bed.Plot.Counter = bed.Draws;
        FrameColumn column = new FrameColumn
        {
            First = 3,
            Last = 6,
        };

        Assert.True(bed.Plot.ColumnValue(column, out double value));
        Assert.Equal(106.0, value);

        // No such counter: nothing set.
        bed.Plot.Counter = 5;
        Assert.False(bed.Plot.ColumnValue(column, out value));

        bed.Plot.Counter = bed.Draws;
        Float2 over = new Float2(Bed.At(3).X, 64.0f + 13.0f);
        _ = bed.D.InjectMouseMove(over);
        Assert.Equal("Draw calls at frame 3: 103", bed.Plot.TooltipText);

        // A click on the plot chooses as the strip's does.
        bed.Click(over);
        Assert.Equal(3u, bed.Focus.Frames.First);

        // The mean over the frames chosen, printed after the range.
        FrameRange chosen = new FrameRange
        {
            First = 3,
            Last = 6,
            Empty = false,
        };

        bed.Focus.SetFrames(chosen);
        Assert.True(bed.Plot.ChosenMean(out double mean));
        Assert.True(CoreMath.Abs(mean - 104.5) < 0.0001);
        Assert.Contains(", mean ", bed.Plot.RangeText(100.0, 110.0), StringComparison.Ordinal);
        bed.Plot.Counter = 5;
        Assert.False(bed.Plot.ChosenMean(out mean));
    }

    [Fact]
    public void ProfilerGuisSheetReachesThePartsEveryViewNamesANamesHuesAmongThem()
    {
        Bed bed = new Bed();
        ProfileTimeline timeline = new ProfileTimeline();
        ScopeTable table = new ScopeTable();
        ScopeDetail detail = new ScopeDetail();
        ProfilerWidget[] views = [timeline, table, detail];
        foreach (ProfilerWidget view in views)
        {
            _ = bed.Root.AddChild(view);
        }

        StyleManager styles = new StyleManager();
        StyleSheet sheet = new StyleSheet();

        // Its tokens under it, as in the editor.
        string theme = string.Create(
            CultureInfo.InvariantCulture,
            $"{Theme.DefaultThemeCSS}\n{ProfilerViews.ProfilerSheetCSS()}");
        CSSParser.Parse(theme, sheet);
        styles.UserAgentSheet = sheet;
        styles.ApplyTree(bed.Root);
        Assert.True(bed.Strip.GetPartStyle("on-time").HasBackground);
        Assert.True(bed.Strip.GetPartStyle("far-over").HasBackground);
        Assert.True(bed.Plot.GetPartStyle("bar").HasBackground);
        Assert.True(timeline.GetPartStyle("bar").HasColor);
        Assert.True(timeline.GetPartStyle("hatch").HasBackground);
        Assert.True(table.GetPartStyle("heading").HasBackground);
        Assert.True(detail.GetPartStyle("lit").HasBackground);

        // A name's hue: each of the eight, on every view.
        string[] hues = ["hue-0", "hue-3", "hue-7"];
        foreach (string hue in hues)
        {
            Assert.True(timeline.GetPartStyle(hue).HasBackground);
            Assert.True(table.GetPartStyle(hue).HasBackground);
            Assert.True(detail.GetPartStyle(hue).HasBackground);
        }
    }

    private static bool Near(double a, double b, double epsilon = 1e-4) =>
        CoreMath.Abs(a - b) <= epsilon;

    /// A strip 528 by 64 and a counter plot under it, both a 128 gutter and a 400 plot, over 40
    /// frames of 10 ms (frame 7 of 30, frame 20 of 50): frame n's column at 128 + 10 n.
    /// What the strip and the plots draw of a frame is taken from its records once and kept, so a
    /// draw does not go through every scope of every frame again: a change to a kept frame's scopes
    /// is not read, until another name is chosen; GPU times are taken until they arrive; a record of
    /// other ticks under the same number (a capture cleared or reloaded) is read afresh.
    [Fact]
    public void AFramesTotalsAreTakenFromItsRecordsOnceAndKept()
    {
        Bed bed = new Bed();
        FrameTotals totals = bed.Axis.Totals;
        ChosenName update = new ChosenName(bed.Update, false);
        Assert.True(totals.Of(bed.Source, 20, update, out FrameTotals.Totals first));
        Assert.True(Near(first.CpuMs, 50.0) && Near(first.ChosenMs, 30.0) && !first.Gpu);
        Assert.False(totals.Of(bed.Source, 40, update, out _), "no such frame");

        // Kept: the frame's scopes change in place and the kept time stands.
        FrameRecord? frame = bed.Source.Frame(20);
        Assert.NotNull(frame);
        frame.Threads[0].Scopes.Clear();
        Assert.True(totals.Of(bed.Source, 20, update, out FrameTotals.Totals kept)
            && Near(kept.ChosenMs, 30.0));

        // Another name chosen: taken again, from the records as they are now.
        ChosenName render = new ChosenName(bed.Source.Name("Render"), false);
        KnownSource.AddScope(frame, render.Name, 0, 0, 12);
        Assert.True(totals.Of(bed.Source, 20, render, out FrameTotals.Totals rendered)
            && Near(rendered.ChosenMs, 12.0));
        Assert.True(totals.Of(bed.Source, 20, update, out FrameTotals.Totals again)
            && (again.ChosenMs == 0.0f));

        // The frame's GPU times arrive after it: taken once they have.
        KnownSource.AddPass(frame, bed.Source.Name("forward"), 2, 9);
        Assert.True(totals.Of(bed.Source, 20, update, out FrameTotals.Totals gpu)
            && gpu.Gpu && Near(gpu.GpuMs, 7.0));

        Assert.True(totals.CounterOf(bed.Source, 3, bed.Draws, out double value)
            && (value == 103.0));
        Assert.False(totals.CounterOf(bed.Source, 3, 5, out _));

        // Another record under the same number: read afresh.
        frame.EndTick += 10;
        Assert.True(totals.Of(bed.Source, 20, update, out FrameTotals.Totals fresh)
            && Near(fresh.CpuMs, 60.0));
    }

    private sealed class Bed
    {
        public Bed()
        {
            Update = Source.Name("Update");
            Draws = Source.Counter("Draw calls", CounterUnit.Count);
            for (int n = 0; n < 40; n++)
            {
                FrameRecord frame = Source.AddFrame((n == 7) ? 30 : ((n == 20) ? 50 : 10));
                KnownSource.AddScope(frame, Update, 0, 0, (n == 20) ? 30 : 4);
                frame.Counters.Add(new CounterValue(Draws, 100.0 + n));
            }

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(600.0f, 200.0f),
            };

            Root.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.AlignItems = Align.Start;
            });

            FrameAxisView[] views = [Strip, Plot];
            foreach (FrameAxisView view in views)
            {
                view.EditLayoutStyle(s => s.Width = LayoutLength.Px(528.0f));
                _ = Root.AddChild(view);
                view.Focus = Focus;
                view.Axis = Axis;
            }

            Strip.SetOnFramesPicked(() => Picked++);
            Focus.SetSource(Source);
            Root.UpdateLayout();
        }

        public KnownSource Source { get; } = new KnownSource();

        public SceneRoot Root { get; }

        public ProfileFocus Focus { get; } = new ProfileFocus();

        public FrameAxis Axis { get; } = new FrameAxis();

        public FrameStrip Strip { get; } = new FrameStrip();

        public CounterPlot Plot { get; } = new CounterPlot();

        public uint Update { get; }

        public uint Draws { get; }

        public int Picked { get; private set; }

        public EventDispatcher D => Root.EventDispatcher!;

        public static Float2 At(float frame) =>
            new Float2(128.0f + (10.0f * frame) + 5.0f, 30.0f);

        public void Click(Float2 at)
        {
            _ = D.InjectMouseMove(at);
            _ = D.InjectMouseDown(at, MouseButton.Left);
            _ = D.InjectMouseUp(at, MouseButton.Left);
        }

        public void Pause() => Click(new Float2(590.0f, 190.0f));
    }
}
