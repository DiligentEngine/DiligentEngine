using System;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Profiling.Tests;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Profiling.GUI.Tests;

/// The in-game overlay: the frame time graph plots the newest frames on its scale, the statistics,
/// top lists and counters show the source's numbers, the panel sits in its corner, and it never
/// takes the pointer from the game under it.
public class ProfilerOverlayTests
{
    [Fact]
    public void TheGraphPlotsTheNewestFramesOnItsScaleNewestAtTheRightEdge()
    {
        Bed bed = new Bed();

        // 30 ms needs 20 doubled.
        Assert.True(Near(bed.Overlay.ScaleMs, 40.0));
        Assert.True(Near(ProfilerOverlay.ScaleFor(10.0f), 20.0));
        Assert.True(Near(ProfilerOverlay.ScaleFor(100.0f), 160.0));
        Assert.Equal(11, bed.Overlay.CpuPoints.Count);
        Assert.Equal(11, bed.Overlay.GpuPoints.Count);
        float width = ProfilerOverlay.PanelWidth - (2 * ProfilerOverlay.PanelPadding);
        float step = width / (ProfilerOverlay.GraphFrames - 1);
        Assert.True(Near(bed.Overlay.CpuPoints[10].X, width, 1e-3));

        // A short history grows in from the right.
        Assert.True(Near(bed.Overlay.CpuPoints[0].X, width - (10.0f * step), 1e-3));

        // 10 ms a quarter up the 64.
        Assert.True(Near(bed.Overlay.CpuPoints[0].Y, 48.0, 1e-3));

        // 30 ms three quarters up.
        Assert.True(Near(bed.Overlay.CpuPoints[10].Y, 16.0, 1e-3));
        Assert.True(
            Near(bed.Overlay.GpuPoints[0].Y, 64.0f * (1.0f - (4.0f / 40.0f)), 1e-3));
    }

    [Fact]
    public void TheStatisticsTheTopListsAndTheCountersShowTheSourcesNumbers()
    {
        Bed bed = new Bed();
        ProfilerOverlay o = bed.Overlay;
        Assert.Equal(3, o.StatLines.Count);
        Assert.StartsWith("CPU  30.00 ms", o.StatLines[0], StringComparison.Ordinal);
        Assert.StartsWith("GPU  4.00 ms", o.StatLines[1], StringComparison.Ordinal);

        // 1000 / (130 / 11).
        Assert.StartsWith("85 fps over 11 frames", o.StatLines[2], StringComparison.Ordinal);
        Assert.Single(o.Scopes);
        Assert.Equal("Update", o.Scopes[0].Name);
        Assert.True(Near(o.Scopes[0].MsPerFrame, 6.0));
        Assert.True(Near(o.Scopes[0].Bar, 1.0));
        Assert.Single(o.Passes);
        Assert.Equal("forward", o.Passes[0].Name);
        Assert.True(Near(o.Passes[0].MsPerFrame, 4.0));
        Assert.Equal(2, o.Counters.Count);
        Assert.Equal("Draws", o.Counters[0].Name);
        Assert.Equal("120", o.Counters[0].Value);

        // What it holds: the newest.
        Assert.Equal("2.0 MiB", o.Counters[1].Value);
        Assert.True(bed.Draw() > 0);

        // A new frame: Refresh reads the source again.
        _ = bed.Source.AddFrame(50);
        o.Refresh();
        Assert.StartsWith("CPU  50.00 ms", o.StatLines[0], StringComparison.Ordinal);
        Assert.True(Near(o.ScaleMs, 80.0));
    }

    [Fact]
    public void ThePanelSitsInItsCornerAndThePointerPassesThroughToTheGame()
    {
        Bed bed = new Bed();
        Assert.False(bed.Overlay.HitTestVisible);
        Rect panel = bed.Overlay.Panel;
        Assert.True(Near(panel.Width, ProfilerOverlay.PanelWidth));
        Assert.True(Near(
            panel.X, 1280.0f - ProfilerOverlay.PanelMargin - ProfilerOverlay.PanelWidth));
        Assert.True(Near(panel.Y, ProfilerOverlay.PanelMargin));
        Assert.True(Near(panel.Height, bed.Overlay.PanelHeight));

        bed.Overlay.Corner = OverlayCorner.BottomLeft;
        panel = bed.Overlay.Panel;
        Assert.True(Near(panel.X, ProfilerOverlay.PanelMargin));
        Assert.True(Near(
            panel.Y + panel.Height, 720.0f - ProfilerOverlay.PanelMargin, 1e-3));

        // A widget under it still takes a click inside the panel.
        UIWidget under = new UIWidget();
        under.EditLayoutStyle(s =>
        {
            s.Placement = Position.Absolute;
            s.Left = LayoutLength.Px(0.0f);
            s.Top = LayoutLength.Px(0.0f);
            s.Width = LayoutLength.Px(1280.0f);
            s.Height = LayoutLength.Px(720.0f);
        });

        _ = bed.Root.AddChildAt(under, 0);
        bed.Root.UpdateLayout();
        Float2 inside = new Float2(panel.X + 20.0f, panel.Y + 20.0f);
        Assert.Same(under, bed.Root.EventDispatcher!.NodeAt(inside));
    }

    private static bool Near(double a, double b, double epsilon = 1e-4) =>
        CoreMath.Abs(a - b) <= epsilon;

    /// The overlay filling a 1280 by 720 root, over ten frames of 10 ms then one of 30 (a hitch),
    /// each with an Update scope, a forward pass and two counters.
    private sealed class Bed
    {
        public Bed()
        {
            uint update = Source.Name("Update");
            uint forward = Source.Name("forward");
            uint draws = Source.Counter("Draws", CounterUnit.Count);
            uint memory = Source.Counter("Buffer memory", CounterUnit.Bytes);
            for (int f = 0; f < 11; f++)
            {
                FrameRecord frame = Source.AddFrame((f == 10) ? 30 : 10);
                KnownSource.AddScope(frame, update, 0, 0, 6);
                KnownSource.AddPass(frame, forward, 1, 5);
                frame.Counters.Add(new CounterValue(draws, 120.0));
                frame.Counters.Add(new CounterValue(memory, 2.0 * 1024 * 1024));
            }

            Root = new SceneRoot(new GUIContext())
            {
                Size = new Float2(1280.0f, 720.0f),
            };

            Overlay.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Percent(100.0f);
                s.Height = LayoutLength.Percent(100.0f);
            });

            _ = Root.AddChild(Overlay);
            Overlay.Focus = Focus;
            Focus.SetSource(Source);
            Root.UpdateLayout();
            Overlay.Refresh();
        }

        public KnownSource Source { get; } = new KnownSource();

        public SceneRoot Root { get; }

        public ProfileFocus Focus { get; } = new ProfileFocus();

        public ProfilerOverlay Overlay { get; } = new ProfilerOverlay();

        public int Draw()
        {
            VGContext canvas = new VGContext();
            DrawContext dc = new DrawContext(canvas);
            Root.Draw(dc);
            return canvas.GetBatch().VertexCount;
        }
    }
}
