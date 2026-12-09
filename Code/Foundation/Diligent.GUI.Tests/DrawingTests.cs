using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Diligent.VG.SVG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Bakes what it is asked for at once, once it is ready (asking before queues it), and counts the
/// askings.
internal sealed class FakeBaker : IPictureBaker
{
    public uint Width { get; private set; }

    public uint Height { get; private set; }

    public int Asked { get; private set; }

    public bool Ready { get; set; }

    public ulong Gen { get; set; }

    /// The size the skin test asks for.
    public ImageDataRef Key { get; } = new ImageDataRef(90, 90);

    public ulong Generation => Gen;

    public ImageData? Baked(SVGDocument document, uint width, uint height)
    {
        Asked++;
        Width = width;
        Height = height;
        return Ready ? Key : null;
    }

    /// A skin bakes alone, never in an atlas.
    public PictureRegion? AtlasRegion(SVGDocument document, uint width, uint height, bool mask) =>
        null;
}

/// What the drawing slice does that the other ported tests leave out: DrawContext's transform,
/// culling and recorders; the data URL decoding's edges; NodeBox's emptiness, copies and text
/// effects; and what a box draws into a VGContext (shadows, an image layer's crop, a repeating
/// gradient, a dashed side, a raster skin's nine pieces, an SVG skin's bake) checked by the batch
/// it leaves.
///
/// All fifteen of the Beef's DrawingTests cases.
public class DrawingTests
{
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    private static bool SameRect(Rect r, float x, float y, float w, float h) =>
        Near(r.X, x) && Near(r.Y, y) && Near(r.Width, w) && Near(r.Height, h);

    /// Four floats as a value, where the Beef wrote `.(a, b, c, d)` into its array.
    private static SideFloats Sides(float a, float b, float c, float d)
    {
        SideFloats s = default;
        s[0] = a;
        s[1] = b;
        s[2] = c;
        s[3] = d;
        return s;
    }

    /// The extent the batch's vertices cover.
    private static Rectangle Extent(VGContext ctx)
    {
        Float2 mn = new Float2(float.MaxValue, float.MaxValue);
        Float2 mx = new Float2(-float.MaxValue, -float.MaxValue);
        foreach (VGVertex v in ctx.GetBatch().Vertices)
        {
            mn = new Float2(MathF.Min(mn.X, v.Position.X), MathF.Min(mn.Y, v.Position.Y));
            mx = new Float2(MathF.Max(mx.X, v.Position.X), MathF.Max(mx.Y, v.Position.Y));
        }

        return new Rectangle(mn.X, mn.Y, mx.X - mn.X, mx.Y - mn.Y);
    }

    /// A blank RGBA image of `width` by `height`.
    private static OwnedImageData Blank(uint width, uint height) =>
        new OwnedImageData(width, height, PixelFormat.RGBA8, new byte[width * height * 4]);

    /// The document of `markup`, or null.
    private static SVGDocument? Svg(ReadOnlySpan<char> markup)
    {
        Result<SVGDocument> loaded = SVGLoader.Load(markup);
        return loaded.IsOk ? loaded.Value : null;
    }

    [Fact]
    public void TheDeviceScaleAndDeviceRectFollowTheTransform()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx, 2.0f);
        Assert.True(Near(dc.DpiScale, 2.0f));
        Assert.Same(ctx, dc.VG);
        Assert.True(Near(dc.DeviceScale, 1.0f));

        ctx.Scale(2.0f, 2.0f);
        Assert.True(Near(dc.DeviceScale, 2.0f));

        // The child-local translation applies first, then the scale around it.
        dc.ConcatTransform(new Transform2D(1.0f, 0.0f, 0.0f, 1.0f, 5.0f, 0.0f));
        Assert.True(SameRect(dc.DeviceRect(new Rect(10.0f, 10.0f, 5.0f, 5.0f)), 30.0f, 20.0f,
            10.0f, 10.0f));
        Assert.True(Near(dc.DeviceScale, 2.0f));

        // A rotation keeps the area: one device pixel per unit.
        VGContext turned = new VGContext();
        DrawContext tc = new DrawContext(turned);
        turned.Rotate(0.7f);
        Assert.True(Near(tc.DeviceScale, 1.0f, 1.0e-4f));
    }

    [Fact]
    public void CullingAsksTheClipWithAMargin()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);

        // No clip: everything can show.
        Assert.False(dc.GetVisibleBounds(out _));
        Assert.True(dc.IsVisible(new Rect(1000.0f, 1000.0f, 10.0f, 10.0f)));

        ctx.PushClipRect(new Rectangle(0.0f, 0.0f, 100.0f, 100.0f));

        // Forty past: beyond the 32 margin. Twenty past: within it.
        Assert.False(dc.IsVisible(new Rect(140.0f, 0.0f, 10.0f, 10.0f)));
        Assert.True(dc.IsVisible(new Rect(120.0f, 0.0f, 10.0f, 10.0f)));

        Assert.True(dc.GetVisibleBounds(out Rect bounds));
        Assert.True(SameRect(bounds, -32.0f, -32.0f, 164.0f, 164.0f));

        dc.Culling = false;
        Assert.True(dc.IsVisible(new Rect(140.0f, 0.0f, 10.0f, 10.0f)));
        Assert.False(dc.GetVisibleBounds(out _));
        ctx.PopClip();
    }

    [Fact]
    public void TheRecordersAndCountersNoteWhatADrawDid()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        Assert.Null(dc.PictureBaker);
        Assert.True(dc.Culling);
        Assert.False(dc.RecordsRedraws);
        Assert.False(dc.RecordsDamage);

        // Nowhere to note it: nothing happens.
        dc.RecordRedraw(new Rect(1.0f, 2.0f, 3.0f, 4.0f));

        List<Rect> redraws = [];
        List<Rect> damage = [];
        dc.SetRedrawRecorder(redraws);
        dc.SetDamageRecorder(damage);
        Assert.True(dc.RecordsRedraws);
        Assert.True(dc.RecordsDamage);

        dc.RecordRedraw(new Rect(1.0f, 2.0f, 3.0f, 4.0f));
        dc.RecordDamage(new Rect(5.0f, 6.0f, 7.0f, 8.0f));
        Assert.Equal(new Rect(1.0f, 2.0f, 3.0f, 4.0f), Assert.Single(redraws));
        Assert.Equal(new Rect(5.0f, 6.0f, 7.0f, 8.0f), Assert.Single(damage));

        dc.CountDrawn();
        dc.CountDrawn();
        dc.CountCulled();
        Assert.Equal(2u, dc.NodesDrawn);
        Assert.Equal(1u, dc.NodesCulled);

        dc.Frame = 7;
        Assert.Equal(7u, dc.Frame);
    }

    [Fact]
    public void DecodingAppendsAndLeavesTheTextAsItWasWhenItFails()
    {
        StringBuilder text = new StringBuilder("keep:");
        Assert.True(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml,<svg/>", text));
        Assert.Equal("keep:<svg/>", text.ToString());

        // Decoded part way, then refused.
        Assert.False(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml;base64,PHN2*", text));
        Assert.Equal("keep:<svg/>", text.ToString());

        // No payload.
        Assert.False(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml;utf8", text));
        Assert.False(ResourceProvider.IsSvgDataUrl("data:image/svg+xml"));

        // Either base64 alphabet; white space and percent escapes inside it.
        //
        // THE BEEF READ THE DECODED BYTES BACK, asserting 0xFB, 0xFF and 0xBF from "+/+/",
        // because its String IS a byte sequence. The decoding here produces bytes and reads them
        // as UTF-8, which the ported ResourceProvider says is deliberate: a byte-per-character
        // port would mangle every non-ASCII character in real markup. Those three bytes are not
        // valid UTF-8, so they come back as one replacement character, and asserting on them
        // would be asserting the Beef's representation rather than this one. What the case is
        // actually for is that the two alphabets agree, which is checked, and the paragraph below
        // checks the thing the Beef could not: that a multi-byte character survives.
        StringBuilder standard = new StringBuilder();
        StringBuilder urlSafe = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml;base64,+/+/", standard));
        Assert.True(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml;base64,-_-_", urlSafe));
        Assert.NotEqual(0, standard.Length);
        Assert.Equal(standard.ToString(), urlSafe.ToString());

        // A character that takes two bytes in UTF-8 comes back as one character, not two.
        StringBuilder accented = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl(
            "data:image/svg+xml,<svg>%C3%A9</svg>", accented));
        Assert.Equal("<svg>é</svg>", accented.ToString());

        // The same payload as base64, which is the other path to the same bytes.
        StringBuilder encoded = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl(
            "data:image/svg+xml;base64,PHN2Zz7DqTwvc3ZnPg==", encoded));
        Assert.Equal("<svg>é</svg>", encoded.ToString());

        StringBuilder spaced = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml;base64,PHN2%20Zy8%2B",
            spaced));
        Assert.Equal("<svg/>", spaced.ToString());

        // A percent without two hex digits after it is kept as it is.
        StringBuilder percent = new StringBuilder();
        Assert.True(ResourceProvider.DecodeSvgDataUrl("data:image/svg+xml,100%25%zz%", percent));
        Assert.Equal("100%%zz%", percent.ToString());
    }

    [Fact]
    public void ABoxIsEmptyUntilItDrawsSomethingAndNeedsALayerForAFilterOrABlend()
    {
        NodeBox area = new NodeBox();
        Assert.True(area.IsEmpty);
        Assert.False(area.NeedsLayer);

        area.BackdropBlur = 2.0f;
        Assert.False(area.IsEmpty);
        area.Reset();
        Assert.True(area.IsEmpty);

        OwnedImageData img = Blank(4, 4);
        area.Skin.Image = img;
        Assert.False(area.IsEmpty);

        area.Reset();
        area.BorderWidths = new BorderWidths(0.0f, 1.0f, 0.0f, 0.0f);
        Assert.False(area.IsEmpty);

        area.Reset();
        area.FilterBlur = 3.0f;

        // A filter alone draws nothing of the box.
        Assert.True(area.IsEmpty);
        Assert.True(area.NeedsLayer);

        area.FilterBlur = 0.0f;
        area.BlendMode = VGBlendMode.Multiply;
        Assert.True(area.NeedsLayer);
    }

    [Fact]
    public void ACopyOwnsItsLayersAndTheTextEffectsMergeOnlyWhatTheBoxSets()
    {
        NodeBox area = new NodeBox();
        BoxLayer layer = new BoxLayer();
        layer.Gradient.Stops.Add(new GradientStop(0.0f, Color.Red));
        area.Layers.Add(layer);

        BoxShadow shadow = new BoxShadow
        {
            Blur = 4.0f,
        };
        area.Shadows.Add(shadow);

        NodeBox copy = new NodeBox();
        copy.Set(area);
        Assert.Single(copy.Layers);
        Assert.NotSame(layer, copy.Layers[0]);

        layer.Gradient.Stops.Add(new GradientStop(1.0f, Color.Blue));

        // Its own copy.
        Assert.Single(copy.Layers[0].Gradient.Stops);
        Assert.True(Near(Assert.Single(copy.Shadows).Blur, 4.0f));

        TextEffects inherited = default;
        inherited.ShadowColor = Color.Red;
        inherited.OutlineWidth = 1.0f;
        area.TextEffects.OutlineWidth = 3.0f;
        area.TextEffects.ShadowColor = Color.Blue;
        area.TextEffectsSet = NodeBox.TextOutlineBit;

        TextEffects merged = area.MergeTextEffects(inherited);

        // Set: the box's. Not set: the parent's.
        Assert.True(Near(merged.OutlineWidth, 3.0f));
        Assert.Equal(Color.Red, merged.ShadowColor);

        area.TextEffectsSet |= NodeBox.TextShadowBit;
        merged = area.MergeTextEffects(inherited);
        Assert.Equal(Color.Blue, merged.ShadowColor);
    }

    [Fact]
    public void AnEmptyBoxOrABoxOfNoSizeDrawsNothing()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        NodeBox area = new NodeBox();

        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));
        Assert.Empty(ctx.GetBatch().Vertices);

        area.BackgroundColor = Color.Red;
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 0.0f, 50.0f));
        Assert.Empty(ctx.GetBatch().Vertices);

        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));
        Assert.NotEmpty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void AnOuterShadowIsGrownByItsSpreadAndMovedByItsOffset()
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        NodeBox area = new NodeBox();

        BoxShadow shadow = new BoxShadow
        {
            Offset = new Float2(10.0f, 0.0f),
            Spread = 5.0f,
            ShadowColor = Color.Red,
        };

        // Unblurred: a plain rectangle.
        area.Shadows.Add(shadow);
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));

        Rectangle extent = Extent(ctx);
        Assert.True(Near(extent.X, 5.0f) && Near(extent.Y, -5.0f),
            $"at {extent.X}, {extent.Y}");
        Assert.True(Near(extent.Width, 110.0f) && Near(extent.Height, 60.0f),
            $"{extent.Width} by {extent.Height}");

        // Blurred, outer and inset, each through VG's box shadow.
        VGContext blurred = new VGContext();
        DrawContext bc = new DrawContext(blurred);
        area.Shadows.Clear();
        shadow.Blur = 6.0f;
        area.Shadows.Add(shadow);
        shadow.Inset = true;
        shadow.Blur = 3.0f;
        area.Shadows.Add(shadow);
        area.BackgroundColor = Color.White;
        area.DrawUnder(bc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));

        int shadowDraws = 0;
        foreach (VGCommand command in blurred.GetBatch().Commands)
        {
            if (command.DrawMode == VGDrawMode.BoxShadow)
            {
                shadowDraws++;
            }
        }

        Assert.True(shadowDraws >= 1);
    }

    [Fact]
    public void AnImageLayerIsCutToItsBoxItsSourceCroppedToMatch()
    {
        // A 40 by 20 image at its own size, centred across a 20 by 20 box: its middle half shows.
        OwnedImageData img = Blank(40, 20);
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        NodeBox area = new NodeBox();

        BoxLayer layer = new BoxLayer
        {
            IsImage = true,
            Image = img,
            Size = LayerSize.Auto,
            X = new LayerLength(0.0f, 50.0f, false),
        };
        area.Layers.Add(layer);
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 20.0f, 20.0f));

        VGBatch batch = ctx.GetBatch();

        // One quad.
        Assert.Equal(4, batch.Vertices.Count);

        Rectangle extent = Extent(ctx);
        Assert.True(Near(extent.X, 0.0f) && Near(extent.Width, 20.0f) && Near(extent.Y, 0.0f)
            && Near(extent.Height, 20.0f));

        float minU = float.MaxValue;
        float maxU = -float.MaxValue;
        float minV = float.MaxValue;
        float maxV = -float.MaxValue;
        foreach (VGVertex v in batch.Vertices)
        {
            minU = MathF.Min(minU, v.TexCoord.X);
            maxU = MathF.Max(maxU, v.TexCoord.X);
            minV = MathF.Min(minV, v.TexCoord.Y);
            maxV = MathF.Max(maxV, v.TexCoord.Y);
        }

        Assert.True(Near(minU, 0.25f) && Near(maxU, 0.75f), $"u {minU} to {maxU}");
        Assert.True(Near(minV, 0.0f) && Near(maxV, 1.0f), $"v {minV} to {maxV}");
    }

    [Fact]
    public void ARepeatingGradientRepeatsTheSpanOfItsStops()
    {
        // Stops over the first quarter: the line is cut to that quarter, so across the box the
        // gradient parameter runs to 4, four repeats, on VG's repeat spread.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        NodeBox area = new NodeBox();

        BoxLayer layer = new BoxLayer();

        // 90 degrees: left to right.
        layer.Gradient.Angle = MathF.PI * 0.5f;
        layer.Gradient.Repeating = true;
        layer.Gradient.Stops.Add(new GradientStop(0.0f, Color.Red));
        layer.Gradient.Stops.Add(new GradientStop(0.25f, Color.Blue));
        area.Layers.Add(layer);
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));

        bool repeats = false;
        foreach (VGCommand command in ctx.GetBatch().Commands)
        {
            repeats = repeats || (command.GradientSpread == VGGradientSpread.Repeat);
        }

        Assert.True(repeats);

        float maxU = 0.0f;
        foreach (VGVertex v in ctx.GetBatch().Vertices)
        {
            maxU = MathF.Max(maxU, v.TexCoord.X);
        }

        Assert.True(Near(maxU, 4.0f, 0.05f), $"the parameter reached {maxU}");
    }

    [Fact]
    public void ADashedSideIsFittedToItsLengthAndKeptToItsTrapezoid()
    {
        // A 4 wide top side, 100 long: dashes of 12, so five of them, with gaps of 10 between.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        NodeBox area = new NodeBox
        {
            BorderWidths = new BorderWidths(4.0f, 0.0f, 0.0f, 0.0f),
            BorderColors = new BorderColors(Color.Red),
        };
        area.BorderLines[0] = BorderLine.Dashed;
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 50.0f));

        VGBatch batch = ctx.GetBatch();
        Assert.NotEmpty(batch.Vertices);

        // Without stencil fills the side's trapezoid clips as its bounds.
        bool clipped = false;
        foreach (VGCommand command in batch.Commands)
        {
            Assert.Equal(VGClipMode.Scissor, command.ClipMode);
            Rectangle r = command.ClipRect;
            clipped = clipped || (Near(r.X, 0.0f) && Near(r.Y, 0.0f) && Near(r.Width, 100.0f)
                && Near(r.Height, 4.0f));
        }

        Assert.True(clipped);

        float[] ends = [12.0f, 22.0f, 34.0f, 44.0f, 56.0f, 66.0f, 78.0f, 88.0f];
        foreach (float e in ends)
        {
            bool near = false;
            foreach (VGVertex v in batch.Vertices)
            {
                near = near || (MathF.Abs(v.Position.X - e) <= 1.5f);
            }

            Assert.True(near, $"no dash ends at {e}");
        }

        foreach (VGVertex v in batch.Vertices)
        {
            float x = v.Position.X;
            bool inGap = ((x > 13.5f) && (x < 20.5f)) || ((x > 35.5f) && (x < 42.5f))
                || ((x > 57.5f) && (x < 64.5f)) || ((x > 79.5f) && (x < 86.5f));
            Assert.False(inGap, $"a vertex in a gap at {x}");
            Assert.True(v.Color.R > 0.99f);
        }
    }

    [Fact]
    public void ARasterSkinIsNinePiecesItsEdgesRoundedOrRepeated()
    {
        // 30 by 30 sliced 10 from each side into a 95 by 40 box, 10 wide: the top and bottom
        // edges are 75 long, tiles 10 long.
        OwnedImageData img = Blank(30, 30);
        NodeBox area = new NodeBox();
        area.Skin.Image = img;
        area.Skin.Slice = Sides(10.0f, 10.0f, 10.0f, 10.0f);
        area.Skin.Width = Sides(10.0f, 10.0f, 10.0f, 10.0f);

        // Eight whole tiles along each: four corners, eight and eight, two sides.
        area.Skin.RepeatX = BorderImageRepeat.Round;
        Assert.Equal(22, SkinQuads(area, img));

        // Nine from the middle out, a part one at each end.
        area.Skin.RepeatX = BorderImageRepeat.Repeat;
        Assert.Equal(24, SkinQuads(area, img));

        area.Skin.RepeatX = BorderImageRepeat.Stretch;
        Assert.Equal(8, SkinQuads(area, img));

        // The middle too, rounded along as the edges are.
        area.Skin.RepeatX = BorderImageRepeat.Round;
        area.Skin.Fill = true;
        Assert.Equal(30, SkinQuads(area, img));
    }

    [Fact]
    public void AnSvgSkinDrawsFromItsBakeOnceThereIsOneSizedAtItsCornersScale()
    {
        // 30 units sliced 10, drawn 20 wide: twice its size; at a device scale of 1.5, three
        // times.
        SVGDocument? doc = Svg(
            "<svg width=\"30\" height=\"30\"><rect width=\"30\" height=\"30\" fill=\"#ff0000\"/></svg>");
        Assert.NotNull(doc);

        NodeBox area = new NodeBox();
        area.Skin.Svg = doc;
        area.Skin.Slice = Sides(10.0f, 10.0f, 10.0f, 10.0f);
        area.Skin.Width = Sides(20.0f, 20.0f, 20.0f, 20.0f);
        area.Skin.Fill = true;
        Assert.False(area.IsEmpty);

        FakeBaker baker = new FakeBaker();
        {
            VGContext ctx = new VGContext();
            DrawContext dc = new DrawContext(ctx)
            {
                PictureBaker = baker,
            };
            ctx.Scale(1.5f, 1.5f);

            // Not baked yet: queued, drawn as paths.
            area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 60.0f));
            Assert.Equal(1, baker.Asked);

            // Thirty units, twice, at 1.5.
            Assert.Equal(90u, baker.Width);
            Assert.Equal(90u, baker.Height);

            bool layered = false;
            foreach (VGCommand command in ctx.GetBatch().Commands)
            {
                layered = layered || (command.DrawMode == VGDrawMode.Layer);
            }

            Assert.False(layered);

            // Paths, not nine quads.
            Assert.True(ctx.GetBatch().Vertices.Count > 36);
        }

        baker.Ready = true;
        {
            VGContext ctx = new VGContext();
            DrawContext dc = new DrawContext(ctx)
            {
                PictureBaker = baker,
            };
            ctx.Scale(1.5f, 1.5f);
            area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 60.0f));

            int draws = 0;
            int indices = 0;
            foreach (VGCommand command in ctx.GetBatch().Commands)
            {
                if (command.DrawMode != VGDrawMode.Layer)
                {
                    continue;
                }

                draws++;
                indices += command.IndexCount;
                Assert.Equal(-1, command.CompositeLayer);
                Assert.Same(baker.Key, ctx.GetBatch().Textures[command.TextureIndex]);
            }

            // A premultiplied quad a piece, the middle filled: nine quads of one texture, one
            // draw.
            Assert.Equal(1, draws);
            Assert.Equal(9 * 6, indices);
            Assert.Equal(36, ctx.GetBatch().Vertices.Count);
        }

        {
            // Too large to bake, 2400 device pixels at forty times: not asked, drawn as paths.
            VGContext ctx = new VGContext();
            DrawContext dc = new DrawContext(ctx)
            {
                PictureBaker = baker,
            };
            ctx.Scale(40.0f, 40.0f);
            area.DrawUnder(dc, new Rect(0.0f, 0.0f, 100.0f, 60.0f));
            Assert.Equal(2, baker.Asked);
            Assert.True(ctx.GetBatch().Vertices.Count > 36);
        }
    }

    [Fact]
    public void APartTakesOnlyTheAspectsTheSheetGivesAndLeavesItsOwnLookAsItWas()
    {
        PartStyle part = new PartStyle();
        part.Box.BackgroundColor = Color.Blue;
        part.Box.Radii = new CornerRadii(8.0f);
        part.Box.BorderWidths = new BorderWidths(9.0f);
        part.Box.BorderColors = new BorderColors(Color.Green);
        part.HasBackground = true;
        part.HasBorderColor = true;

        NodeBox own = NodeBox.OutlinedBox(Color.White, 2.0f, new CornerRadii(4.0f),
            new NodeBox());
        own.BackgroundColor = Color.Red;

        NodeBox over = new NodeBox();
        over.Set(own);
        part.Over(over);

        // Given, then not given so its own, then a colour alone keeping its width.
        Assert.Equal(Color.Blue, over.BackgroundColor);
        Assert.True(Near(over.Radii.TopLeft, 4.0f));
        Assert.True(Near(over.BorderWidths.Top, 2.0f));
        Assert.Equal(Color.Green, over.BorderColors.Top);

        NodeBox filled = NodeBox.FilledBox(Color.Red, new NodeBox());
        Assert.Equal(Color.Red, filled.BackgroundColor);
        Assert.True(filled.Radii.IsZero);
        Assert.True(filled.BorderWidths.IsZero);

        // Drawn at the sheet's opacity, its own look untouched.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        part.Opacity = 0.0f;
        part.Draw(dc, new Rect(0.0f, 0.0f, 40.0f, 20.0f), filled);
        Assert.Empty(ctx.GetBatch().Vertices);

        part.Opacity = 0.5f;
        part.Draw(dc, new Rect(0.0f, 0.0f, 40.0f, 20.0f), filled);
        Assert.NotEmpty(ctx.GetBatch().Vertices);
        foreach (VGVertex v in ctx.GetBatch().Vertices)
        {
            Assert.True(v.Color.A <= (0.5f + 1.0e-4f));
        }

        Assert.Equal(Color.Red, filled.BackgroundColor);

        // Its opacity popped.
        Assert.True(Near(ctx.Opacity, 1.0f));
    }

    [Fact]
    public void AnImageLayerOfLengthsTakesItsMissingSideFromTheAspect()
    {
        Rectangle area = new Rectangle(0.0f, 0.0f, 100.0f, 100.0f);
        BoxLayer layer = new BoxLayer
        {
            Size = LayerSize.Lengths,

            // Thirty tall: sixty wide, by the two to one aspect.
            Height = new LayerLength(30.0f, 0.0f, false),
        };

        Rectangle placed = NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f);
        Assert.True(Near(placed.Width, 60.0f) && Near(placed.Height, 30.0f));

        layer.Height = new LayerLength(0.0f, 0.0f, true);

        // Ten pixels and fifty percent: sixty wide, thirty tall, at the bottom.
        layer.Width = new LayerLength(10.0f, 50.0f, false);
        layer.Y = new LayerLength(0.0f, 100.0f, false);
        placed = NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f);
        Assert.True(Near(placed.Width, 60.0f) && Near(placed.Height, 30.0f)
            && Near(placed.Y, 70.0f));

        // Both auto: its own size.
        layer.Width = new LayerLength(0.0f, 0.0f, true);
        placed = NodeBox.PlaceImageLayer(layer, area, 40.0f, 20.0f);
        Assert.True(Near(placed.Width, 40.0f) && Near(placed.Height, 20.0f));

        // No image size, or no box: nowhere.
        Assert.Equal(0.0f, NodeBox.PlaceImageLayer(layer, area, 0.0f, 20.0f).Width);
        Assert.Equal(0.0f,
            NodeBox.PlaceImageLayer(layer, new Rectangle(0.0f, 0.0f, 0.0f, 100.0f), 40.0f, 20.0f)
                .Width);
    }

    /// The quads a raster skin draws into a 95 by 40 box, each of `img`.
    private static int SkinQuads(NodeBox area, ImageData img)
    {
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        area.DrawUnder(dc, new Rect(0.0f, 0.0f, 95.0f, 40.0f));
        foreach (VGCommand command in ctx.GetBatch().Commands)
        {
            Assert.Same(img, ctx.GetBatch().Textures[command.TextureIndex]);
        }

        return ctx.GetBatch().Vertices.Count / 4;
    }
}
