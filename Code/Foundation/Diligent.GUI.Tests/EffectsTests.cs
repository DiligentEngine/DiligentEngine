using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

// Effects through VG: filter and backdrop-filter blurs, mix-blend-mode, group opacity through
// layers, and overflow clipping to rounded corners; each parsed, applied, animated where it moves,
// and drawn.

/// A widget that records the text effects its draw sees.
internal sealed class EffectProbe : UIWidget
{
    public TextEffects Seen { get; set; }

    public override void OnDraw(DrawContext ctx, Rect localBounds) => Seen = ctx.VG.TextEffects;
}

/// A picture that fills its rectangle with one colour; 100 by 50.
internal sealed class SolidProbeDrawable : Drawable
{
    public override Float2? IntrinsicSize => new Float2(100.0f, 50.0f);

    public override void Draw(DrawContext ctx, Rect dest) =>
        ctx.VG.FillRect(dest.ToRectangle(), Color.White);
}

/// Filters, backdrop filters, blend modes, group opacity, rounded clipping and text effects.
///
/// ALL TWELVE CASES OF THE BEEF SUITE.
public class EffectsTests
{
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        NodeFixtures.Near(a, b, epsilon);

    /// A 100 x 50 widget tagged `tag`.
    private static UIWidget Box(string tag)
    {
        UIWidget w = StyleFixtures.Widget(tag);
        w.Size = new Float2(100.0f, 50.0f);
        return w;
    }

    private static void Apply(UIWidget w, string css)
    {
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(css, sheet);
        ResolvedStyle rs = new ResolvedStyle();
        sheet.Resolve(w, rs);
        StyleApplier.ApplyStyle(w, rs);
    }

    /// `node` drawn into a canvas with layers (and, when asked, stencil fills) on.
    private static void DrawWith(Node node, VGContext canvas, bool stencil = false)
    {
        canvas.SetLayers(true);
        canvas.SetStencilFills(stencil);
        DrawContext dc = new DrawContext(canvas);
        node.Draw(dc);
    }

    [Fact]
    public void FilterListsParseBlurAndRefuseWhatVgCannotDraw()
    {
        List<FilterFunction> parsed = [];
        Assert.True(StyleValues.ParseFilters("blur(4px) blur(3px)", parsed));
        Assert.Equal(2, parsed.Count);
        Assert.True(Near(parsed[0].Amount.Value, 4.0f));
        List<FilterFunction> none = [];
        Assert.True(StyleValues.ParseFilters("none", none));
        Assert.Empty(none);
        List<FilterFunction> empty = [];
        Assert.True(StyleValues.ParseFilters("blur()", empty));
        Assert.True(Near(empty[0].Amount.Value, 0.0f));
        Assert.False(StyleValues.ParseFilters("blur(-1px)", []));
        Assert.False(StyleValues.ParseFilters("blur(10%)", []));
        Assert.False(StyleValues.ParseFilters("brightness(2)", []));
        Assert.False(StyleValues.ParseFilters("blur(2px) sepia(1)", []));
    }

    [Fact]
    public void FiltersInterpolateFromNoneThroughBlurZero()
    {
        StyleValue none = new StyleValue();
        StyleValue blur = new StyleValue();
        Assert.True(StyleProperties.ParseStyleValue(StyleGrammar.Filters, "none", none));
        Assert.True(StyleProperties.ParseStyleValue(StyleGrammar.Filters, "blur(8px)", blur));
        StyleValue half = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(none, blur, 0.5f, half);
        Assert.Single(half.Filters);
        Assert.True(Near(half.Filters[0].Amount.Value, 4.0f));

        // An overshooting easing does not take a blur below zero.
        StyleValue under = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(none, blur, -0.25f, under);
        Assert.True(Near(under.Filters[0].Amount.Value, 0.0f));
        Assert.True(StyleMotion.IsTransitionable("filter"));
        Assert.True(StyleMotion.IsTransitionable("backdrop-filter"));
    }

    [Fact]
    public void TheSheetsFilterBackdropFilterAndBlendBecomeTheBoxs()
    {
        UIWidget w = Box("card");
        Apply(
            w,
            "card { filter: blur(3px) blur(4px); backdrop-filter: blur(6px);"
            + " mix-blend-mode: screen; }");

        NodeBox area = w.Box;

        // Two blurs: the root of the squares' sum.
        Assert.True(Near(area.FilterBlur, 5.0f));
        Assert.True(Near(area.BackdropBlur, 6.0f));
        Assert.Equal(VGBlendMode.Screen, area.BlendMode);
        Assert.True(area.NeedsLayer);

        Apply(w, "card { mix-blend-mode: plus-lighter; }");
        Assert.Equal(VGBlendMode.Additive, w.Box.BlendMode);

        // The sheet owns the box: dropped.
        Assert.True(Near(w.Box.FilterBlur, 0.0f));

        // Not one VG composites.
        Apply(w, "card { mix-blend-mode: difference; }");
        Assert.Equal(VGBlendMode.Normal, w.Box.BlendMode);
    }

    [Fact]
    public void AFadedNodeWithChildrenDrawsThroughOneLayerAFadedLeafDoesNot()
    {
        UIWidget parent = Box("panel");
        UIWidget child = Box("button");
        parent.AddChild(child);
        Apply(child, "button { background-color: red; }");
        parent.Alpha = 0.5f;
        {
            VGContext canvas = new VGContext();
            DrawWith(parent, canvas);
            Assert.Single(canvas.GetBatch().Layers);
            Assert.True(Near(canvas.GetBatch().Layers[0].Opacity, 0.5f));
        }

        child.Alpha = 0.5f;
        parent.Alpha = 1.0f;
        {
            VGContext canvas = new VGContext();
            DrawWith(parent, canvas);

            // The leaf's opacity multiplies into its draws.
            Assert.Empty(canvas.GetBatch().Layers);
        }
    }

    [Fact]
    public void AFilterBlursTheNodesLayerInDevicePixelsAndABlendCompositesIt()
    {
        SceneRoot root = SceneFixtures.NewScene();
        root.DisplayScale = 2.0f;
        UIWidget card = Box("card");
        root.AddChild(card);
        Apply(
            card,
            "card { background-color: white; filter: blur(3px); mix-blend-mode: multiply; }");

        VGContext canvas = new VGContext();
        DrawWith(root, canvas);
        Assert.Single(canvas.GetBatch().Layers);
        VGLayer layer = canvas.GetBatch().Layers[0];

        // 3 logical units at 2x.
        Assert.True(Near(layer.Blur, 6.0f));
        Assert.Equal(VGBlendMode.Multiply, layer.BlendMode);
    }

    [Fact]
    public void ABackdropFilterBlursWhatIsBehindTheBox()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget behind = Box("wall");
        UIWidget glass = Box("glass");
        root.AddChild(behind);
        root.AddChild(glass);
        Apply(behind, "wall { background-color: blue; }");
        Apply(
            glass,
            "glass { background-color: rgba(255,255,255,0.3); backdrop-filter: blur(5px); }");

        VGContext canvas = new VGContext();
        DrawWith(root, canvas);
        bool backdrop = false;
        foreach (VGLayer layer in canvas.GetBatch().Layers)
        {
            backdrop = backdrop || Near(layer.BackdropBlur, 5.0f);
        }

        Assert.True(backdrop);
    }

    [Fact]
    public void OverflowClipsTheChildrenToTheRoundedCornersThroughAClipPath()
    {
        UIWidget card = Box("card");
        UIWidget inner = Box("inner");
        card.AddChild(inner);
        Apply(inner, "inner { background-color: red; }");
        Apply(card, "card { overflow: hidden; border-radius: 12px; }");
        Assert.True(card.ClipsChildren);

        VGContext canvas = new VGContext();
        DrawWith(card, canvas, true);
        bool stencilClipped = false;
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            stencilClipped = stencilClipped || (cmd.ClipMode == VGClipMode.Stencil);
        }

        Assert.True(stencilClipped);

        // Square corners: a scissor, no stencil.
        Apply(card, "card { overflow: hidden; }");
        VGContext square = new VGContext();
        DrawWith(card, square, true);
        foreach (VGCommand cmd in square.GetBatch().Commands)
        {
            Assert.NotEqual(VGClipMode.Stencil, cmd.ClipMode);
        }

        Apply(card, "card { overflow: visible; }");
        Assert.False(card.ClipsChildren);
    }

    [Fact]
    public void OverflowClipsTheChildrenInsideTheBorderToThePaddingBoxAndItsSmallerCorners()
    {
        UIWidget card = Box("card");
        Apply(
            card,
            "card { overflow: hidden; border: 4px solid black; border-radius: 22px; }");

        Rect padding = card.Box.PaddingRect(card.LocalBounds);
        Assert.True(Near(padding.X, 4.0f));
        Assert.True(Near(padding.Y, 4.0f));
        Assert.True(Near(padding.Width, 92.0f));
        Assert.True(Near(padding.Height, 42.0f));

        // 22, less the 4px border.
        Assert.True(Near(card.Box.PaddingRadii.TopLeft, 18.0f));

        // Uneven borders: a corner is cut by the wider of its two, and never below zero.
        Apply(
            card,
            "card { overflow: hidden; border-width: 2px 6px 30px 2px; border-style: solid;"
            + " border-radius: 22px; }");

        Assert.True(Near(card.Box.PaddingRadii.TopRight, 16.0f));
        Assert.True(Near(card.Box.PaddingRadii.BottomLeft, 0.0f));

        // Square corners with a border: the children's scissor is the padding box, not the border
        // box.
        UIWidget inner = Box("inner");
        card.AddChild(inner);
        Apply(inner, "inner { background-color: red; }");
        Apply(card, "card { overflow: hidden; border: 4px solid black; }");
        VGContext canvas = new VGContext();
        DrawWith(card, canvas);
        bool sawInner = false;
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            if (cmd.ClipMode != VGClipMode.Scissor)
            {
                continue;
            }

            sawInner = true;
            Assert.True(cmd.ClipRect.X >= 4.0f - 0.01f);
            Assert.True(cmd.ClipRect.Y >= 4.0f - 0.01f);
            Assert.True(cmd.ClipRect.X + cmd.ClipRect.Width <= 96.0f + 0.01f);
            Assert.True(cmd.ClipRect.Y + cmd.ClipRect.Height <= 46.0f + 0.01f);
        }

        Assert.True(sawInner);
    }

    [Fact]
    public void AnImageWithRoundedCornersClipsItsPictureToThemAsCssRoundsAReplacedElement()
    {
        Diligent.GUI.Image picture = new Diligent.GUI.Image
        {
            Tag = "img",
            Size = new Float2(100.0f, 50.0f),
        };

        picture.SetDrawable(new SolidProbeDrawable());
        Apply(picture, "img { border-radius: 8px; }");
        VGContext canvas = new VGContext();
        DrawWith(picture, canvas, true);
        bool stencilClipped = false;
        foreach (VGCommand cmd in canvas.GetBatch().Commands)
        {
            stencilClipped = stencilClipped || (cmd.ClipMode == VGClipMode.Stencil);
        }

        Assert.True(stencilClipped);

        // Square corners: no path clip.
        Apply(picture, "img { border-radius: 0; }");
        VGContext square = new VGContext();
        DrawWith(picture, square, true);
        foreach (VGCommand cmd in square.GetBatch().Commands)
        {
            Assert.NotEqual(VGClipMode.Stencil, cmd.ClipMode);
        }
    }

    [Fact]
    public void ATransitionMovesAFiltersBlur()
    {
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget card = Box("card");
        root.AddChild(card);
        StyleSheet sheet = new StyleSheet();
        CSSParser.Parse(
            "card { filter: blur(0px); transition: filter 1s linear; }"
            + " card.soft { filter: blur(10px); }", sheet);

        StyleManager styles = new StyleManager(sheet);
        styles.ApplyTree(root);
        card.AddClass("soft");
        styles.ApplyTree(root);
        root.Context.Update(SceneFixtures.Seconds(0.5));
        styles.ApplyTree(root);
        Assert.True(Near(card.Box.FilterBlur, 5.0f, 0.05f));
    }

    [Fact]
    public void TextShadowTextOutlineAndTextGlowReachTheTextInheritedAndOverridden()
    {
        UIWidget parent = Box("menu");
        EffectProbe child = new EffectProbe
        {
            Tag = "item",
            Size = new Float2(40.0f, 20.0f),
        };

        parent.AddChild(child);
        Apply(
            parent,
            "menu { text-shadow: 1px 2px 3px rgba(0,0,0,0.5); text-glow: 6px #ffcc66; }");

        Apply(child, "item { text-outline: 2px #101010; text-glow: none; }");
        {
            VGContext canvas = new VGContext();
            DrawWith(parent, canvas);
            TextEffects e = child.Seen;

            // The parent's, inherited.
            Assert.True(Near(e.ShadowOffset.Y, 2.0f));
            Assert.True(Near(e.ShadowBlur, 3.0f));

            // Its own.
            Assert.True(Near(e.OutlineWidth, 2.0f));
            Assert.True(Near(e.OutlineColor.R, 16.0f / 255.0f, 0.01f));

            // None: the parent's turned off.
            Assert.False(e.HasGlow);
        }

        // A text-glow interpolates (an animated title).
        StyleValue from = new StyleValue();
        StyleValue to = new StyleValue();
        Assert.True(StyleProperties.ParseStyleValue(
            StyleGrammar.TextGlow, "2px #ffffff", from));

        Assert.True(StyleProperties.ParseStyleValue(
            StyleGrammar.TextGlow, "10px #ffffff", to));

        StyleValue mid = new StyleValue();
        StyleInterpolation.InterpolateStyleValue(from, to, 0.5f, mid);
        Assert.True(Near(mid.Shadows[0].Blur.Value, 6.0f));
        Assert.True(StyleMotion.IsTransitionable("text-glow"));
        StyleValue bad = new StyleValue();

        // No width.
        Assert.False(StyleProperties.ParseStyleValue(
            StyleGrammar.TextOutline, "#ffffff", bad));
    }

    [Fact]
    public void AFadingPanelsBackdropBlurIsOfWhatLiesBehindItAtItsOpacity()
    {
        // Frosted settings rising in (opacity 0 to 1, with children): the blur must see the orbs
        // behind it while it fades, not the panel's own empty layer.
        SceneRoot root = SceneFixtures.NewScene();
        UIWidget orb = Box("orb");
        UIWidget panel = Box("panel");
        UIWidget row = Box("row");
        root.AddChild(orb);
        root.AddChild(panel);
        panel.AddChild(row);
        Apply(orb, "orb { background-color: blue; }");
        Apply(
            panel,
            "panel { background-color: rgba(255,255,255,0.1); backdrop-filter: blur(8px); }");

        Apply(row, "row { background-color: red; }");

        // Mid-fade: a layer of its own.
        panel.Alpha = 0.5f;
        VGContext canvas = new VGContext();
        DrawWith(root, canvas);
        VGBatch batch = canvas.GetBatch();
        int backdrop = -1;
        int group = -1;
        for (int i = 0; i < batch.Layers.Count; i++)
        {
            if (batch.Layers[i].BackdropBlur > 0.0f)
            {
                backdrop = i;
            }
            else if (Near(batch.Layers[i].Opacity, 0.5f))
            {
                group = i;
            }
        }

        Assert.True(backdrop >= 0);
        Assert.True(group >= 0);

        // The canvas behind, not the panel's layer.
        Assert.Equal(-1, batch.Layers[backdrop].Parent);

        // The orb is in it.
        Assert.True(batch.Layers[backdrop].Bounds.Width > 0.0f);

        // The blurred shape is drawn at the panel's opacity.
        bool halfShape = false;
        foreach (VGVertex v in batch.Vertices)
        {
            halfShape = halfShape
                || (Near(v.Color.A, 0.5f) && Near(v.Color.R, 1.0f) && Near(v.Color.G, 1.0f));
        }

        Assert.True(halfShape);
    }
}
