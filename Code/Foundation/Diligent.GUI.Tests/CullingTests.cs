using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Xunit;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Tests;

// Culling: a node whose subtree's ink misses the clip is not drawn, and culling never changes what
// shows. The differential test draws the same tree with culling off and on and requires the same
// geometry where it can show: every triangle that lands inside its command's scissor (in a layer
// that itself shows), the same in both.

/// A long scrolled page of what reaches past its box: outer shadows, rounded clips holding more
/// than they show, rotated boxes, blurred groups, and a box half off the window.
internal sealed class CullPage
{
    public CullPage()
    {
        Styles = new StyleManager();
        CullingTests.UseSheet(
            Styles,
            "page { width: 400px; height: 300px; overflow: auto; flex-direction: column;"
            + " gap: 6px; }"
            + "row { height: 30px; flex-direction: row; gap: 8px; }"
            + "card { width: 60px; height: 24px; background-color: #336699; border-radius: 8px;"
            + "       box-shadow: 0 6px 18px rgba(0, 0, 0, 0.5); }"
            + "clip { width: 50px; height: 24px; overflow: hidden; border-radius: 10px;"
            + " background-color: #444444; }"
            + "clip > inner { width: 120px; height: 60px; background-color: #aa3344; }"
            + "spin { width: 30px; height: 10px; background-color: #66aa33;"
            + " transform: rotate(60deg); }"
            + "fx { width: 40px; height: 20px; filter: blur(3px); }"
            + "fx > dot { width: 20px; height: 20px; background-color: #ffffff; }"
            + "edge { position: absolute; left: 380px; top: 40px; width: 60px; height: 30px;"
            + " background-color: #cc9900; box-shadow: 0 0 12px 4px #000000; }");

        Root = SceneFixtures.NewScene(400.0f, 300.0f);
        Scroller = CullingTests.Add(Root, "page");
        for (int i = 0; i < 80; i++)
        {
            UIWidget row = CullingTests.Add(Scroller, "row");
            _ = CullingTests.Add(row, "card");
            UIWidget clip = CullingTests.Add(row, "clip");
            _ = CullingTests.Add(clip, "inner");
            _ = CullingTests.Add(row, "spin");
            UIWidget fx = CullingTests.Add(row, "fx");
            _ = CullingTests.Add(fx, "dot");
        }

        _ = CullingTests.Add(Root, "edge");
    }

    public SceneRoot Root { get; }

    public UIWidget Scroller { get; }

    public StyleManager Styles { get; }

    /// Styles, lays out and draws the page, culling or not, into `outGeometry`; how many nodes the
    /// frame culled.
    public uint Draw(bool culling, List<ulong> outGeometry)
    {
        Styles.ApplyTree(Root);
        _ = Root.UpdateLayout();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas)
        {
            Culling = culling,
        };

        Root.DrawFrame(dc);
        CullingTests.VisibleGeometry(canvas.GetBatch(), outGeometry);
        return Root.LastFrameStats.NodesCulled;
    }
}

/// Culling: what is out of view is not drawn, and what shows is the same either way.
///
/// ALL SEVEN CASES OF THE BEEF SUITE. Where it hashed a vertex through a pointer, this reads the
/// struct's bytes through MemoryMarshal, which is the same bytes and the same FNV-1a.
public class CullingTests
{
    private static bool Near(float a, float b) => NodeFixtures.Near(a, b);

    /// A new widget tagged `tag`, the last child of `parent`.
    internal static UIWidget Add(Node parent, ReadOnlySpan<char> tag)
    {
        ArgumentNullException.ThrowIfNull(parent);

        UIWidget w = new UIWidget
        {
            Tag = tag.ToString(),
        };

        parent.AddChild(w);
        return w;
    }

    /// `styles` styling by `css`.
    internal static void UseSheet(StyleManager styles, ReadOnlySpan<char> css)
    {
        ArgumentNullException.ThrowIfNull(styles);

        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        styles.StyleSheet = sheet;
    }

    /// What can show of a batch, into `outHashes`: a hash per triangle that lands inside its
    /// command's scissor (or in an unscissored command), in order, with what it is drawn with. A
    /// layer's commands show only when its composite does; layers count by their order among those
    /// that show (a culled node's layer shifts the others' indices), and textures by their first
    /// use among what shows (each draw has a canvas of its own, so a texture's identity is no
    /// identity across draws).
    internal static void VisibleGeometry(VGBatch batch, List<ulong> outHashes)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(outHashes);

        bool TriangleShows(VGCommand cmd, int first)
        {
            if (!cmd.Scissored && (cmd.ClipMode != VGClipMode.Scissor))
            {
                return true;
            }

            Float2 mn = new Float2(1e30f, 1e30f);
            Float2 mx = new Float2(-1e30f, -1e30f);
            for (int k = 0; k < 3; k++)
            {
                int at = first + k;
                Float2 p = (cmd.DrawMode == VGDrawMode.Box)
                    ? batch.BoxVertices[at].Position
                    : batch.Vertices[(int)batch.Indices[at]].Position;

                mn = new Float2(CoreMath.Min(mn.X, p.X), CoreMath.Min(mn.Y, p.Y));
                mx = new Float2(CoreMath.Max(mx.X, p.X), CoreMath.Max(mx.Y, p.Y));
            }

            Rectangle c = cmd.ClipRect;
            return (mx.X > c.X) && (mn.X < c.X + c.Width)
                && (mx.Y > c.Y) && (mn.Y < c.Y + c.Height);
        }

        static bool Colours(VGCommand cmd) =>
            (cmd.FillPhase != VGFillPhase.StencilWrite)
            && (cmd.FillPhase != VGFillPhase.ClipApply)
            && (cmd.FillPhase != VGFillPhase.ClipClear);

        // Which layers show: one whose composite has a triangle that shows, inside a layer that
        // shows.
        List<bool> layerShows = [];
        for (int l = 0; l < batch.Layers.Count; l++)
        {
            layerShows.Add(false);
        }

        // A child layer composites after its own commands.
        for (int c = batch.Commands.Count - 1; c >= 0; c--)
        {
            VGCommand cmd = batch.Commands[c];
            if (cmd.CompositeLayer < 0)
            {
                continue;
            }

            bool parentShows = (cmd.Layer < 0) || layerShows[cmd.Layer];
            for (int i = 0; parentShows && (i + 3 <= cmd.IndexCount); i += 3)
            {
                if (TriangleShows(cmd, cmd.StartIndex + i))
                {
                    layerShows[cmd.CompositeLayer] = true;
                }
            }
        }

        List<int> ordinal = [];
        int next = 0;
        for (int l = 0; l < batch.Layers.Count; l++)
        {
            ordinal.Add(layerShows[l] ? next++ : -1);
        }

        // By first use.
        List<ImageData> textures = [];
        foreach (VGCommand cmd in batch.Commands)
        {
            if (!Colours(cmd) || ((cmd.Layer >= 0) && !layerShows[cmd.Layer]))
            {
                continue;
            }

            ImageData? image = (cmd.TextureIndex >= 0) ? batch.Textures[cmd.TextureIndex] : null;
            int texture = -1;
            for (int t = 0; (t < textures.Count) && (image != null); t++)
            {
                if (ReferenceEquals(textures[t], image))
                {
                    texture = t;
                }
            }

            if ((texture < 0) && (image != null))
            {
                texture = textures.Count;
                textures.Add(image);
            }

            int[] state =
            [
                (int)cmd.DrawMode, (int)cmd.BlendMode, (int)cmd.FillPhase,
                (cmd.Layer >= 0) ? ordinal[cmd.Layer] : -1,
                (cmd.CompositeLayer >= 0) ? ordinal[cmd.CompositeLayer] : -1,
                cmd.Backdrop ? 1 : 0,
            ];

            ulong stateHash = Hashing.HashBytes(MemoryMarshal.AsBytes<int>(state));
            stateHash = Hashing.HashBytes(
                MemoryMarshal.AsBytes<int>([texture]), stateHash);

            for (int i = 0; i + 3 <= cmd.IndexCount; i += 3)
            {
                int first = cmd.StartIndex + i;
                if (!TriangleShows(cmd, first))
                {
                    continue;
                }

                ulong h = stateHash;
                for (int k = 0; k < 3; k++)
                {
                    int at = first + k;
                    if (cmd.DrawMode == VGDrawMode.Box)
                    {
                        VGBoxVertex v = batch.BoxVertices[at];
                        h = Hashing.HashBytes(
                            MemoryMarshal.AsBytes(new ReadOnlySpan<VGBoxVertex>(in v)), h);
                    }
                    else
                    {
                        VGVertex v = batch.Vertices[(int)batch.Indices[at]];
                        h = Hashing.HashBytes(
                            MemoryMarshal.AsBytes(new ReadOnlySpan<VGVertex>(in v)), h);
                    }
                }

                outHashes.Add(h);
            }
        }
    }

    [Fact]
    public void TheSameGeometryShowsWithCullingOnAsOffAtTheTopScrolledAndAtTheEnd()
    {
        CullPage page = new CullPage();
        float[] scrolls = [0.0f, 731.0f, 100000.0f];
        foreach (float scroll in scrolls)
        {
            _ = page.Root.UpdateLayout();
            page.Scroller.ScrollOffset = new Float2(0.0f, scroll);
            List<ulong> reference = [];
            List<ulong> culled = [];
            uint culledOff = page.Draw(false, reference);
            uint culledOn = page.Draw(true, culled);
            Assert.True(culledOff == 0, $"scroll {scroll}");

            // The 80 rows out of view are skipped by the scroller's index, not visited.
            Assert.True(culledOn < 20, $"scroll {scroll}");
            Assert.True(reference.Count == culled.Count, $"scroll {scroll}");
            bool same = true;
            for (int i = 0; i < reference.Count; i++)
            {
                same = same && (reference[i] == culled[i]);
            }

            Assert.True(same, $"scroll {scroll}");
            Assert.True(reference.Count > 0, $"scroll {scroll}");
        }
    }

    [Fact]
    public void ANodesInkReachesItsOuterShadowAndItsFilterAndItsSubtreesPastItsBox()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget shadowed = Add(root, "box");
        StyleManager styles = new StyleManager();
        UseSheet(
            styles,
            "box { position: absolute; left: 10px; top: 10px; width: 100px; height: 50px;"
            + " box-shadow: 4px 6px 10px 2px #000000, inset 0 0 40px #ffffff; }"
            + "box > far { position: absolute; left: 150px; top: 0px; width: 10px;"
            + " height: 10px; }"
            + "blurred { width: 20px; height: 20px; filter: blur(2px); }");

        styles.ApplyTree(root);
        _ = root.UpdateLayout();

        // The outer shadow: 2 of spread and 15 of blur (three sigma of a CSS blur of 10) past the
        // offset; the inset one adds nothing.
        Rect ink = shadowed.InkBounds;
        Assert.True(Near(ink.X, 4.0f - 17.0f));
        Assert.True(Near(ink.Y, 6.0f - 17.0f));
        Assert.True(Near(ink.Right, 100.0f + 4.0f + 17.0f));
        Assert.True(Near(ink.Bottom, 50.0f + 6.0f + 17.0f));

        // A child placed past the box widens the subtree's ink, and moving it changes the ink kept.
        UIWidget far = Add(shadowed, "far");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(shadowed.SubtreeInk.Right, 160.0f));
        far.Position = new Float2(300.0f, 0.0f);
        Assert.True(Near(shadowed.SubtreeInk.Right, 310.0f));

        // A filter's blur widens it all by three sigma.
        UIWidget blurred = Add(root, "blurred");
        styles.ApplyTree(root);
        _ = root.UpdateLayout();
        Assert.True(Near(blurred.SubtreeInk.X, -6.0f));
        Assert.True(Near(blurred.SubtreeInk.Width, 32.0f));
    }

    /// A host's frame: style, tick, lay out, ask, draw; what it asked.
    private static bool HostFrame(SceneRoot root, StyleManager styles)
    {
        styles.ApplyTree(root);
        root.Context.Update(SceneFixtures.Frame);
        _ = root.UpdateLayout();
        bool needed = root.NeedsFrame();
        VGContext canvas = new VGContext();
        DrawContext dc = new DrawContext(canvas);
        root.DrawFrame(dc);
        return needed;
    }

    [Fact]
    public void AFadingBoxOutOfViewAsksForNoFramesScrolledIntoViewItDoesATurningOneAlwaysDoes()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget page = Add(root, "page");
        _ = Add(page, "spacer");
        UIWidget fading = Add(page, "fading");
        StyleManager styles = new StyleManager();
        UseSheet(
            styles,
            "page { width: 400px; height: 300px; overflow: auto; flex-direction: column; }"
            + "spacer { height: 2000px; }"
            + "fading { width: 40px; height: 40px; background-color: #ffffff;"
            + " animation: fade 1s infinite alternate; }"
            + "turning { width: 40px; height: 40px; background-color: #ffffff;"
            + " animation: turn 1s infinite; }"
            + "@keyframes fade { from { opacity: 0.2; } to { opacity: 1; } }"
            + "@keyframes turn { from { transform: rotate(0deg); } to"
            + " { transform: rotate(360deg); } }");

        // The first frame.
        Assert.True(HostFrame(root, styles));

        // Culled: below the page's view.
        Assert.Equal(0u, fading.DrawnFrame);
        Assert.False(HostFrame(root, styles));
        Assert.Equal(0, root.LastFrameStats.AnimatedNode.Length);

        // Into view: a redraw, which draws it.
        page.ScrollOffset = new Float2(0.0f, 1900.0f);
        Assert.True(HostFrame(root, styles));
        Assert.NotEqual(0u, fading.DrawnFrame);

        // Now its animation asks.
        Assert.True(HostFrame(root, styles));
        Assert.True(root.LastFrameStats.Reasons.Animation);

        page.ScrollOffset = new Float2(0.0f, 0.0f);
        Assert.True(HostFrame(root, styles));

        // Out of view again: quiet.
        Assert.False(HostFrame(root, styles));

        // A turning box could swing into view: out of view, it still asks.
        UIWidget turning = Add(page, "turning");
        Assert.True(HostFrame(root, styles));
        Assert.True(HostFrame(root, styles));
        Assert.Equal(0u, turning.DrawnFrame);
        Assert.True(HostFrame(root, styles));
        Assert.True(root.LastFrameStats.Reasons.Animation);
    }

    [Fact]
    public void ABoxInViewFadingInFromNothingKeepsAskingForFrames()
    {
        SceneRoot root = SceneFixtures.NewScene(400.0f, 300.0f);
        UIWidget fading = Add(root, "fading");
        StyleManager styles = new StyleManager();
        UseSheet(
            styles,
            "fading { width: 40px; height: 40px; background-color: #ffffff;"
            + " animation: rise 1s infinite alternate; }"
            + "@keyframes rise { from { opacity: 0; } to { opacity: 1; } }");

        // The first frame, at opacity 0.
        Assert.True(HostFrame(root, styles));

        // In view, though nothing of it shows.
        Assert.NotEqual(0u, fading.DrawnFrame);

        // Its fade asks: it is no quiet animation out of sight.
        Assert.True(HostFrame(root, styles));
        Assert.True(root.LastFrameStats.Reasons.Animation);
    }

    /// What the index must give: every child whose transformed subtree ink meets `area`, in order,
    /// into `outNodes`.
    private static void ReachingByWalk(Node parent, Rect area, List<Node> outNodes)
    {
        for (int i = 0; i < parent.ChildCount; i++)
        {
            Node c = parent.GetChildAt(i)!;
            Rect r = c.Transform.TransformRect(c.SubtreeInk);
            if ((r.X <= area.Right) && (area.X <= r.Right)
                && (r.Y <= area.Bottom) && (area.Y <= r.Bottom))
            {
                outNodes.Add(c);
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
            if (!ReferenceEquals(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// Whether `scroller`'s index of its children agrees with a walk, over points, rows and views
    /// down the page.
    private static bool IndexAgrees(Node scroller)
    {
        // A point, a row, a view.
        float[] heights = [0.0f, 40.0f, 300.0f];
        bool all = true;
        List<Node> indexed = [];
        List<Node> walked = [];
        for (float y = -100.0f; y < 3200.0f; y += 97.0f)
        {
            foreach (float h in heights)
            {
                Rect area = new Rect(10.0f, y, 200.0f, h);
                indexed.Clear();
                walked.Clear();
                scroller.ChildrenReaching(area, indexed);
                ReachingByWalk(scroller, area, walked);
                all = all && SameNodes(indexed, walked);
            }
        }

        return all;
    }

    [Fact]
    public void ANodesIndexOfItsChildrenAgreesWithAWalkMovedScatteredAndPainted()
    {
        CullPage page = new CullPage();
        List<ulong> geometry = [];
        _ = page.Draw(true, geometry);
        UIWidget scroller = page.Scroller;
        Assert.True(IndexAgrees(scroller));
        uint builds = scroller.ChildIndexBuilds;
        Assert.True(builds >= 1);

        // A card fades in a row: something under the scroller changed, but no reach moved.
        scroller.GetChildAt(5)!.GetChildAt(0)!.Alpha = 0.5f;
        geometry.Clear();
        _ = page.Draw(true, geometry);
        Assert.True(IndexAgrees(scroller));
        Assert.Equal(builds, scroller.ChildIndexBuilds);

        // Rows moved and scattered out of order: built again, and still agreeing.
        scroller.GetChildAt(3)!.Position = new Float2(20.0f, 2500.0f);
        scroller.GetChildAt(70)!.Position = new Float2(0.0f, 10.0f);
        geometry.Clear();
        _ = page.Draw(true, geometry);
        Assert.True(scroller.ChildIndexBuilds > builds);
        Assert.True(IndexAgrees(scroller));

        // A child taken away and one added: the index is of the children it has.
        scroller.RemoveChild(scroller.GetChildAt(10)!);
        _ = Add(scroller, "row");
        geometry.Clear();
        _ = page.Draw(true, geometry);
        Assert.True(IndexAgrees(scroller));
    }

    [Fact]
    public void APointFindsThroughTheIndexWhatItFindsByTryingEachChild()
    {
        CullPage page = new CullPage();
        List<ulong> geometry = [];
        _ = page.Draw(true, geometry);
        page.Scroller.ScrollOffset = new Float2(0.0f, 731.0f);
        geometry.Clear();
        _ = page.Draw(true, geometry);
        UIWidget scroller = page.Scroller;
        bool same = true;
        int found = 0;
        for (float y = 2.0f; y < 300.0f; y += 7.0f)
        {
            // Short of the box placed over the page's edge.
            for (float x = 2.0f; x < 370.0f; x += 13.0f)
            {
                Float2 p = new Float2(x, y);
                Node? expected = null;
                for (int i = scroller.ChildCount - 1; (i >= 0) && (expected == null); i--)
                {
                    expected = scroller.GetChildAt(i)!.OverFind(p);
                }

                if ((expected == null) && scroller.PointInside(p))
                {
                    expected = scroller;
                }

                Node? hit = page.Root.OverFind(p);
                if (ReferenceEquals(hit, page.Root))
                {
                    // The root's own box: what the walk above does not try.
                    hit = null;
                }

                same = same && ReferenceEquals(hit, expected);
                found += (hit != null) ? 1 : 0;
            }
        }

        Assert.True(same);
        Assert.True(found > 100);
    }

    /// A node under a hidden one returned from Invalidate before telling its ancestors, so the
    /// index of the node above the hidden one kept the reach it had when it hid.
    [Fact]
    public void AReachThatMovesWhileAnAncestorIsHiddenIsRightOnceItShows()
    {
        CullPage page = new CullPage();
        List<ulong> geometry = [];
        _ = page.Draw(true, geometry);
        UIWidget scroller = page.Scroller;
        Node row = scroller.GetChildAt(5)!;
        List<Node> indexed = [];
        List<Node> walked = [];
        bool AgreeAt(float y)
        {
            Rect area = new Rect(0.0f, y, 400.0f, 60.0f);
            indexed.Clear();
            walked.Clear();
            scroller.ChildrenReaching(area, indexed);
            ReachingByWalk(scroller, area, walked);
            return SameNodes(indexed, walked);
        }

        // visibility: hidden, its place kept.
        row.Visible = false;
        geometry.Clear();
        _ = page.Draw(true, geometry);

        // Under it, a card moves far down.
        row.GetChildAt(0)!.Position = new Float2(0.0f, 2600.0f);
        geometry.Clear();
        _ = page.Draw(true, geometry);
        Assert.True(AgreeAt(row.Position.Y + 2600.0f));
        row.Visible = true;
        geometry.Clear();
        _ = page.Draw(true, geometry);
        Assert.True(AgreeAt(row.Position.Y + 2600.0f));
    }
}
