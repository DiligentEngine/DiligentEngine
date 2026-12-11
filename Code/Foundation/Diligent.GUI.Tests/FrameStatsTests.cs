using System.Text;
using Diligent.Core;
using Diligent.Profiling;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// Frame stats: what a frame cost and why it was needed, written by the style, layout and draw
// passes and by NeedsFrame.

/// What a frame says it restyled, laid out and drew, and what asked for it.
///
/// ALL FOUR CASES OF THE BEEF SUITE.
public class FrameStatsTests
{
    /// A new box `id`, 40 by 20, the last child of `parent`.
    private static UIWidget Box(Node parent, string id)
    {
        UIWidget w = new UIWidget
        {
            Tag = "box",
            Id = id,
            Size = new Float2(40.0f, 20.0f),
        };

        parent.AddChild(w);
        return w;
    }

    /// A host's frame: style, tick, lay out, ask, draw.
    private static bool Frame(SceneRoot root, StyleManager styles, VGContext canvas)
    {
        styles.ApplyTree(root);
        root.Context.Update(SceneFixtures.Frame);
        _ = root.UpdateLayout();
        bool needed = root.NeedsFrame();
        canvas.Clear();
        DrawContext dc = new DrawContext(canvas);
        root.DrawFrame(dc);
        return needed;
    }

    [Fact]
    public void AFrameSaysWhatItRestyledLaidOutAndDrewAndAnIdleOneWhatAskedNothing()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        UIWidget panel = Box(root, "panel");
        panel.EditLayoutStyle(s => s.Direction = FlexDirection.Column);
        UIWidget a = Box(panel, "a");
        UIWidget b = Box(panel, "b");
        Assert.NotNull(a);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("box { background-color: #336699; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        VGContext canvas = new VGContext();

        Assert.True(Frame(root, styles, canvas));

        // The three boxes (the root is no widget).
        Assert.Equal(3u, root.LastFrameStats.Restyled);
        Assert.True(root.LastFrameStats.LaidOut >= 1);

        // The root and the boxes.
        Assert.Equal(4u, root.LastFrameStats.NodesDrawn);

        // Their backgrounds.
        Assert.True(root.LastFrameStats.Vertices > 0);
        Assert.True(root.LastFrameStats.Commands > 0);
        Assert.Equal(1ul, root.LastFrameStats.FramesDrawn);

        // What the first frame left settles.
        _ = Frame(root, styles, canvas);
        Assert.False(Frame(root, styles, canvas));
        Assert.Equal(0u, root.LastFrameStats.Restyled);
        Assert.Equal(0u, root.LastFrameStats.LaidOut);
        Assert.False(root.LastFrameStats.Reasons.Any);
        StringBuilder text = new StringBuilder();
        root.LastFrameStats.Describe(text);
        Assert.Contains("asked by: nothing", text.ToString(), System.StringComparison.OrdinalIgnoreCase);

        // Not drawn, not counted.
        b.Displayed = false;
        _ = Frame(root, styles, canvas);
        Assert.Equal(3u, root.LastFrameStats.NodesDrawn);
    }

    [Fact]
    public void AnAnimationThatKeepsAGUIDrawingIsNamedAChangeSaysRedraw()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        ProgressBar bar = new ProgressBar
        {
            Id = "busy",
            Size = new Float2(100.0f, 10.0f),
        };

        root.AddChild(bar);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse("progressbar { opacity: 1; }", sheet);
        StyleManager styles = new StyleManager(sheet);
        VGContext canvas = new VGContext();
        bar.Indeterminate = true;
        _ = Frame(root, styles, canvas);
        _ = Frame(root, styles, canvas);
        Assert.True(Frame(root, styles, canvas));
        FrameStats stats = root.LastFrameStats;
        Assert.True(stats.Reasons.Animation);
        Assert.Equal("ProgressBar #busy", stats.AnimatedNode);
        StringBuilder text = new StringBuilder();
        stats.Describe(text);
        Assert.Contains(
            "animation (ProgressBar #busy)",
            text.ToString(),
            System.StringComparison.OrdinalIgnoreCase);

        bar.Indeterminate = false;
        _ = Frame(root, styles, canvas);
        _ = Frame(root, styles, canvas);
        Assert.False(Frame(root, styles, canvas));
        bar.Value = 0.5;
        _ = root.UpdateLayout();
        Assert.True(root.NeedsFrame());
        Assert.True(stats.Reasons.Redraw);
        Assert.False(stats.Reasons.Animation);
    }

    [Fact]
    public void AProfiledFrameTimesTheDrawsPhasesApartTheBoxTheWidgetsOwnDrawing()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
            UIWidget filled = Box(root, "filled");
            Assert.NotNull(filled);
            StyleManager styles = new StyleManager();
            VGContext canvas = new VGContext();
            profiler.BeginFrame();
            _ = Frame(root, styles, canvas);
            profiler.EndFrame();
            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            uint draws = 0;
            uint boxes = 0;
            uint widgets = 0;
            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent scopeEvent in thread.Scopes)
                {
                    string name = profiler.NameOf(scopeEvent.Name);
                    draws += (name == "GUI.Draw") ? 1u : 0u;
                    boxes += (name == "GUI.Draw.Box") ? 1u : 0u;
                    widgets += (name == "GUI.Draw.Widget") ? 1u : 0u;
                }
            }

            profiler.Disarm();
            Assert.Equal(1u, draws);
            Assert.True(boxes == 2, "the root's and the box's");
            Assert.Equal(2u, widgets);
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    [Fact]
    public void AtADisplayScaleTheWindowsClipIsTheRootsDevicePixelsSoTheWholeWindowIsDrawn()
    {
        SceneRoot root = SceneFixtures.NewScene();
        root.DisplayScale = 1.75f;

        // Device pixels: 800 by 600 laid out.
        root.ViewportSize = new Float2(1400.0f, 1050.0f);
        _ = root.UpdateLayout();
        Assert.True(CoreMath.Abs(root.Size.X - 800.0f) < 0.01f);
        UIWidget filled = Box(root, "filled");

        // Something drawn.
        filled.SetInlineStyle("background-color", "red");
        StyleManager styles = new StyleManager();
        VGContext canvas = new VGContext();
        _ = Frame(root, styles, canvas);
        VGBatch batch = canvas.GetBatch();
        Assert.NotEmpty(batch.Commands);
        foreach (VGCommand command in batch.Commands)
        {
            Assert.True(
                command.ClipRect.Width >= 1400.0f - 0.5f, "never the 800 of its layout");

            Assert.True(command.ClipRect.Height >= 1050.0f - 0.5f);
        }
    }
}
