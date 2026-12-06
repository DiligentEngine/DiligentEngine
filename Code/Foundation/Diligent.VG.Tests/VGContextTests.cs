using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// The drawing surface: what a call appends, and when the batch is cut.
public class VGContextTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// The white texel sits at index zero, which is what lets a solid draw share the textured
    /// pipeline.
    [Fact]
    public void TheWhiteTextureSitsAtIndexZero()
    {
        VGContext context = new VGContext();
        VGBatch batch = context.GetBatch();

        Assert.Single(batch.Textures);
        Assert.NotNull(batch.Textures[0]);
        Assert.Equal(1u, batch.Textures[0].Width);
        Assert.Equal(1u, batch.Textures[0].Height);
    }

    [Fact]
    public void FillingARectProducesGeometryAndACommand()
    {
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(10, 10, 100, 50), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.False(batch.IsEmpty);
        Assert.Single(batch.Commands);
        Assert.Equal(0, batch.Commands[0].TextureIndex); // the solid passthrough
        Assert.Equal(batch.Indices.Count, batch.Commands[0].IndexCount);
    }

    /// An axis aligned rectangle is snapped and drawn WITHOUT a fringe, because an edge on a pixel
    /// boundary is already crisp.
    [Fact]
    public void AnAxisAlignedRectIsSnappedAndFringeless()
    {
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(10.3f, 10.7f, 100.2f, 50.4f), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(4, batch.Vertices.Count); // four corners, no fringe ring
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.Equal(1.0f, vertex.Coverage);
            Assert.True(Near(vertex.Position.X, Round(vertex.Position.X)), "on the pixel grid");
            Assert.True(Near(vertex.Position.Y, Round(vertex.Position.Y)));
        }
    }

    /// With snapping off it goes through the tessellator and gets its fringe.
    [Fact]
    public void SnappingCanBeTurnedOff()
    {
        VGContext context = new VGContext();
        context.SetPixelSnapEnabled(false);
        Assert.False(context.PixelSnapEnabled);

        context.FillRect(new Rectangle(10.3f, 10.7f, 100.2f, 50.4f), Color.Red);

        Assert.Equal(8, context.GetBatch().Vertices.Count); // an inner ring and an outer one
    }

    /// A rotated transform is not axis aligned, so snapping does not apply and the shape keeps its
    /// analytic edges.
    [Fact]
    public void ARotatedRectIsNotSnapped()
    {
        VGContext context = new VGContext();
        context.Rotate(0.3f);
        context.FillRect(new Rectangle(10, 10, 100, 50), Color.Red);

        Assert.Equal(8, context.GetBatch().Vertices.Count);
    }

    [Fact]
    public void StrokingARectProducesOutput()
    {
        VGContext context = new VGContext();
        context.StrokeRect(new Rectangle(10, 10, 100, 50), Color.Blue, 2.0f);

        VGBatch batch = context.GetBatch();
        Assert.False(batch.IsEmpty);

        // Four snapped bars, each a quad.
        Assert.Equal(16, batch.Vertices.Count);
    }

    [Fact]
    public void TheShapeHelpersAllProduceGeometry()
    {
        VGContext context = new VGContext();
        context.FillCircle(new Float2(50, 50), 25, Color.Red);
        context.FillEllipse(new Float2(50, 50), 30, 10, Color.Red);
        context.FillRegularPolygon(new Float2(50, 50), 25, 6, Color.Red);
        context.FillStar(new Float2(50, 50), 25, 10, 5, Color.Red);
        context.FillRoundedRect(new Rectangle(0, 0, 100, 50), 8.0f, Color.Red);
        context.StrokeCircle(new Float2(50, 50), 25, Color.Blue);
        context.StrokeEllipse(new Float2(50, 50), 30, 10, Color.Blue);
        context.StrokeRoundedRect(new Rectangle(0, 0, 100, 50), 8.0f, Color.Blue);
        context.DrawLine(new Float2(0, 0), new Float2(50, 70), Color.Blue);

        Assert.False(context.GetBatch().IsEmpty);
    }

    /// A rounded rect with no radius is a rectangle, which takes the crisper path.
    [Fact]
    public void AZeroRadiusRoundedRectIsARect()
    {
        VGContext context = new VGContext();
        context.FillRoundedRect(new Rectangle(0, 0, 100, 50), new CornerRadii(0.0f), Color.Red);

        Assert.Equal(4, context.GetBatch().Vertices.Count);
    }

    [Fact]
    public void APolygonNeedsThreePoints()
    {
        VGContext context = new VGContext();
        context.FillPolygon([new Float2(0, 0), new Float2(10, 0)], Color.Red);
        Assert.True(context.GetBatch().IsEmpty);

        context.FillPolygon([new Float2(0, 0), new Float2(10, 0), new Float2(5, 10)], Color.Red);
        Assert.False(context.GetBatch().IsEmpty);
    }

    // ---- transform ----

    /// The transform is BAKED into the emitted vertices, so a renderer never sees one.
    [Fact]
    public void TheTransformIsBakedIntoTheVertices()
    {
        VGContext context = new VGContext();
        context.Translate(100, 200);
        context.SetPixelSnapEnabled(false);
        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Red);

        VGBatch batch = context.GetBatch();
        float minX = FloatMax;
        foreach (VGVertex vertex in batch.Vertices)
        {
            minX = Min(minX, vertex.Position.X);
        }

        Assert.True(minX > 90.0f, "moved by the translation");
    }

    [Fact]
    public void TheStateStackSavesAndRestoresTheTransform()
    {
        VGContext context = new VGContext();
        Float4x4 identity = context.GetTransform();

        context.PushState();
        context.Translate(50, 50);
        context.Rotate(1.0f);
        context.Scale(2, 2);
        Assert.False(context.GetTransform() == identity);

        context.PopState();
        Assert.True(context.GetTransform() == identity);
    }

    /// An unbalanced pop leaves the state alone rather than faulting.
    [Fact]
    public void AnUnbalancedPopIsHarmless()
    {
        VGContext context = new VGContext();
        context.PopState();
        context.PopClip();
        context.PopOpacity();
        Assert.Equal(1.0f, context.Opacity);
    }

    // ---- clipping ----

    [Fact]
    public void AClipRectRidesTheCommand()
    {
        VGContext context = new VGContext();
        context.PushClipRect(new Rectangle(0, 0, 50, 50));
        context.FillRect(new Rectangle(10, 10, 100, 100), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(VGClipMode.Scissor, batch.Commands[0].ClipMode);
        Assert.Equal(50.0f, batch.Commands[0].ClipRect.Width);
    }

    /// A nested clip can only SHRINK the visible region, so it is intersected rather than
    /// replaced.
    [Fact]
    public void ANestedClipIntersects()
    {
        VGContext context = new VGContext();
        context.PushClipRect(new Rectangle(0, 0, 100, 100));
        context.PushClipRect(new Rectangle(50, 50, 100, 100));
        context.FillRect(new Rectangle(0, 0, 200, 200), Color.Red);

        VGBatch batch = context.GetBatch();
        Rectangle clip = batch.Commands[0].ClipRect;
        Assert.True(Near(clip.X, 50.0f) && Near(clip.Y, 50.0f));
        Assert.True(Near(clip.Width, 50.0f), "the overlap of the two");
    }

    [Fact]
    public void PoppingAClipRestoresTheOuterOne()
    {
        VGContext context = new VGContext();
        context.PushClipRect(new Rectangle(0, 0, 100, 100));
        context.PushClipRect(new Rectangle(50, 50, 10, 10));
        context.PopClip();
        context.FillRect(new Rectangle(0, 0, 200, 200), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.True(Near(batch.Commands[0].ClipRect.Width, 100.0f));

        context.PopClip();
        context.FillRect(new Rectangle(0, 0, 200, 200), Color.Red);
        VGBatch after = context.GetBatch();
        Assert.Equal(VGClipMode.None, after.Commands[^1].ClipMode);
    }

    /// The visibility query is what lets a caller skip tessellating geometry the scissor would
    /// discard anyway.
    [Fact]
    public void VisibilityTracksTheScissor()
    {
        VGContext context = new VGContext();
        Assert.True(context.IsRectVisible(new Rectangle(1000, 1000, 10, 10)),
            "no clip, everything shows");

        context.PushClipRect(new Rectangle(0, 0, 100, 100));
        Assert.True(context.IsRectVisible(new Rectangle(10, 10, 10, 10)));
        Assert.True(context.IsRectVisible(new Rectangle(90, 90, 50, 50)),
            "partly inside still counts");
        Assert.False(context.IsRectVisible(new Rectangle(200, 200, 10, 10)));

        // A degenerate clip shows nothing at all.
        context.PushClipRect(new Rectangle(0, 0, 0, 0));
        Assert.False(context.IsRectVisible(new Rectangle(10, 10, 10, 10)));
    }

    /// The clip in local space is what a caller that knows where its children are looks them up
    /// with, rather than asking IsRectVisible of each.
    [Fact]
    public void LocalClipBoundsAreTheClipInLocalSpace()
    {
        VGContext context = new VGContext();
        Assert.False(context.GetLocalClipBounds(out Rectangle local),
            "no clip: everything can show");

        context.PushClipRect(new Rectangle(10, 20, 100, 50));
        Assert.True(context.GetLocalClipBounds(out local));
        Assert.True(Abs(local.X - 10.0f) < 0.001f);
        Assert.True(Abs(local.Height - 50.0f) < 0.001f);

        context.PushState();

        // The content moved down: the clip sits above it.
        context.Translate(0.0f, 500.0f);
        Assert.True(context.GetLocalClipBounds(out local));
        Assert.True(Abs(local.Y - -480.0f) < 0.001f);

        // Twice as large: the clip covers half as much of it.
        context.Scale(2.0f, 2.0f);
        Assert.True(context.GetLocalClipBounds(out local));
        Assert.True(Abs(local.Width - 50.0f) < 0.001f);
        Assert.True(Abs(local.Y - -240.0f) < 0.001f);
        context.PopState();

        context.PushState();
        context.Translate(60.0f, 45.0f);

        // A box around the turned clip, never smaller than it.
        context.Rotate(Pi / 4.0f);
        Assert.True(context.GetLocalClipBounds(out local));
        float side = (100.0f + 50.0f) * 0.70710678f;
        Assert.True(Abs(local.Width - side) < side * 0.01f);
        Assert.True(Abs(local.Height - side) < side * 0.01f);
        context.PopState();

        context.PopClip();
        Assert.False(context.GetLocalClipBounds(out local));
    }

    /// A transformed rect is the bounds of its four corners: two opposite corners alone swap under
    /// a rotation or a flip, giving a negative size.
    [Fact]
    public void VisibilityAndAClipRectHoldUnderARotationOrAFlip()
    {
        VGContext context = new VGContext();
        context.PushClipRect(new Rectangle(0, 0, 100, 100));

        // Turned half way round about (50, 50): the box stays where it was, its corners swapped.
        // The last call applies to points first.
        context.PushState();
        context.Translate(50.0f, 50.0f);
        context.Rotate(Pi);
        context.Translate(-50.0f, -50.0f);
        Assert.True(context.IsRectVisible(new Rectangle(40, 40, 20, 20)));
        Assert.False(context.IsRectVisible(new Rectangle(-300, 40, 20, 20)),
            "turned to x = 380");
        Assert.True(context.IsRectVisible(new Rectangle(90, 40, 20, 20)),
            "turned to straddle the left edge");
        context.PopState();

        // Flipped: a rect clip pushed inside keeps a positive size.
        context.PushState();
        context.Translate(100.0f, 0.0f);
        context.Scale(-1.0f, 1.0f);

        // At x 60 to 90 once flipped.
        context.PushClipRect(new Rectangle(10, 10, 30, 30));
        Assert.True(context.IsRectVisible(new Rectangle(20, 20, 5, 5)));
        Assert.False(context.IsRectVisible(new Rectangle(70, 20, 5, 5)));
        context.PopClip();
        context.PopState();
    }

    // ---- opacity ----

    [Fact]
    public void OpacityScalesTheVertexAlpha()
    {
        VGContext context = new VGContext();
        context.PushOpacity(0.5f);
        context.FillRect(new Rectangle(0, 0, 10, 10), new Color(1, 0, 0, 1));

        VGBatch batch = context.GetBatch();
        Assert.True(Near(batch.Vertices[0].Color.A, 0.5f));
        Assert.Equal(1.0f, batch.Vertices[0].Color.R); // only the alpha moved
    }

    /// Nesting MULTIPLIES, so two halves give a quarter.
    [Fact]
    public void NestedOpacityMultiplies()
    {
        VGContext context = new VGContext();
        context.PushOpacity(0.5f);
        context.PushOpacity(0.5f);
        Assert.True(Near(context.Opacity, 0.25f));

        context.PopOpacity();
        Assert.True(Near(context.Opacity, 0.5f));
    }

    /// It is clamped, so a caller cannot brighten by asking for more than one.
    [Fact]
    public void OpacityIsClamped()
    {
        VGContext context = new VGContext();
        context.PushOpacity(4.0f);
        Assert.Equal(1.0f, context.Opacity);

        context.PushOpacity(-1.0f);
        Assert.Equal(0.0f, context.Opacity);
    }

    // ---- batching ----

    /// A blend mode is a property of the DRAW rather than of a vertex, so changing it cuts the
    /// batch.
    [Fact]
    public void ABlendModeChangeCutsTheBatch()
    {
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Red);
        context.SetBlendMode(VGBlendMode.Additive);
        context.FillRect(new Rectangle(20, 0, 10, 10), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Commands.Count);
        Assert.Equal(VGBlendMode.Normal, batch.Commands[0].BlendMode);
        Assert.Equal(VGBlendMode.Additive, batch.Commands[1].BlendMode);
    }

    /// Setting the same mode again does not, or every draw would be its own command.
    [Fact]
    public void SettingTheSameModeDoesNotCutTheBatch()
    {
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Red);
        context.SetBlendMode(VGBlendMode.Normal);
        context.FillRect(new Rectangle(20, 0, 10, 10), Color.Red);

        Assert.Single(context.GetBatch().Commands);
    }

    [Fact]
    public void AGradientSpreadChangeCutsTheBatch()
    {
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Red);
        context.SetGradientSpread(VGGradientSpread.Repeat);
        context.FillRect(new Rectangle(20, 0, 10, 10), Color.Red);

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Commands.Count);
        Assert.Equal(VGGradientSpread.Repeat, batch.Commands[1].GradientSpread);
    }

    // ---- the immediate mode path ----

    [Fact]
    public void TheImmediatePathFillsWhatWasBuilt()
    {
        VGContext context = new VGContext();
        context.BeginPath();
        context.MoveTo(0, 0);
        context.LineTo(10, 0);
        context.LineTo(10, 10);
        context.ClosePath();
        Assert.Equal(new Float2(0, 0), context.CurrentPoint); // the close returned the pen
        context.Fill(Color.Red);

        Assert.False(context.GetBatch().IsEmpty);
    }

    /// An empty path draws nothing rather than emitting a degenerate command.
    [Fact]
    public void AnEmptyImmediatePathDrawsNothing()
    {
        VGContext context = new VGContext();
        context.BeginPath();
        context.Fill(Color.Red);
        context.Stroke(Color.Blue);
        Assert.True(context.GetBatch().IsEmpty);
    }

    /// Beginning again discards what was there.
    [Fact]
    public void BeginningAgainDiscardsThePreviousPath()
    {
        VGContext context = new VGContext();
        context.BeginPath();
        context.MoveTo(0, 0);
        context.LineTo(100, 100);
        context.BeginPath();
        context.Stroke(Color.Blue);
        Assert.True(context.GetBatch().IsEmpty);
    }

    // ---- images ----

    [Fact]
    public void DrawingAnImageRegistersItAndSwitchesCommand()
    {
        VGContext context = new VGContext();
        OwnedImageData image = Image(4, 4);

        context.FillRect(new Rectangle(0, 0, 10, 10), Color.Red);
        context.DrawImage(image, new Float2(0, 0));

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Textures.Count); // the white one and this
        Assert.Equal(2, batch.Commands.Count);
        Assert.Equal(0, batch.Commands[0].TextureIndex);
        Assert.Equal(1, batch.Commands[1].TextureIndex);
    }

    /// The same image twice reuses its slot rather than appending it again.
    [Fact]
    public void TheSameImageReusesItsSlot()
    {
        VGContext context = new VGContext();
        OwnedImageData image = Image(4, 4);

        context.DrawImage(image, new Float2(0, 0));
        context.DrawImage(image, new Float2(20, 0));

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Textures.Count);
        Assert.Single(batch.Commands); // one command, no state change between them
    }

    [Fact]
    public void ANullImageDrawsNothing()
    {
        VGContext context = new VGContext();
        context.DrawImage((ImageData?)null, new Float2(0, 0));
        context.DrawImage((ImageData?)null, new Rectangle(0, 0, 10, 10));
        Assert.True(context.GetBatch().IsEmpty);
    }

    /// A snapped image lands on the pixel grid, so every instance samples the same texels rather
    /// than smearing differently.
    [Fact]
    public void ASnappedImageLandsOnThePixelGrid()
    {
        VGContext context = new VGContext();
        OwnedImageData image = Image(4, 4);

        context.DrawImageSnapped(image, new Rectangle(10.3f, 20.7f, 4, 4),
            new Rectangle(0, 0, 4, 4));

        VGBatch batch = context.GetBatch();
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.True(Near(vertex.Position.X, Round(vertex.Position.X)));
            Assert.True(Near(vertex.Position.Y, Round(vertex.Position.Y)));
        }
    }

    /// A nine slice emits nine quads: the corners keep their size and the rest stretches.
    [Fact]
    public void ANineSliceEmitsNineQuads()
    {
        VGContext context = new VGContext();
        OwnedImageData image = Image(16, 16);

        NineSlice slices = new NineSlice
        {
            Left = 4,
            Top = 4,
            Right = 4,
            Bottom = 4,
        };

        context.DrawNineSlice(image, new Rectangle(0, 0, 100, 100),
            new Rectangle(0, 0, 16, 16), slices, Color.White);

        VGBatch batch = context.GetBatch();
        Assert.Equal(36, batch.Vertices.Count); // nine quads of four
        Assert.Equal(54, batch.Indices.Count);
    }

    // ---- clearing ----

    [Fact]
    public void ClearingResetsAndReseedsTheWhiteTexture()
    {
        VGContext context = new VGContext();
        OwnedImageData image = Image(4, 4);

        context.PushOpacity(0.5f);
        context.PushClipRect(new Rectangle(0, 0, 10, 10));
        context.SetBlendMode(VGBlendMode.Additive);
        context.DrawImage(image, new Float2(0, 0));

        context.Clear();
        VGBatch batch = context.GetBatch();

        Assert.True(batch.IsEmpty);
        Assert.Single(batch.Textures); // reseeded with white at index zero
        Assert.Equal(1.0f, context.Opacity);
        Assert.True(context.IsRectVisible(new Rectangle(1000, 1000, 1, 1)),
            "the clip went with it");
    }

    /// A premultiplied image is a composite of its own texture, not a layer's target, clipped and
    /// faded as it was drawn, and what follows it starts a command of its own.
    [Fact]
    public void APremultipliedImageIsACompositeOfItsOwnTextureClippedAndFadedAsDrawn()
    {
        VGContext context = new VGContext();
        OwnedImageData texture = Image(2, 2);

        context.FillRect(new Rectangle(0, 0, 5, 5), Color.Red);
        context.PushClipRect(new Rectangle(0, 0, 30, 30));
        context.PushOpacity(0.5f);
        context.DrawImagePremultiplied(texture, new Rectangle(10, 10, 20, 20),
            new Rectangle(1, 0, 1, 2), 0.8f);
        context.PopOpacity();
        context.PopClip();

        // A new command after it.
        context.FillRect(new Rectangle(0, 0, 5, 5), Color.Blue);

        VGBatch batch = context.GetBatch();
        Assert.Equal(3, batch.CommandCount);
        VGCommand picture = batch.GetCommand(1);
        Assert.Equal(VGDrawMode.Layer, picture.DrawMode);
        Assert.Equal(-1, picture.CompositeLayer); // its texture, not a layer's target
        Assert.True(picture.TextureIndex >= 0);
        Assert.Same(texture, batch.Textures[picture.TextureIndex]);
        Assert.Equal(6, picture.IndexCount);
        Assert.Equal(VGClipMode.Scissor, picture.ClipMode);
        VGVertex corner = batch.Vertices[(int)batch.Indices[picture.StartIndex]];
        Assert.True(Near(corner.Color.A, 0.4f), "its opacity under the context's");
        Assert.True(Near(corner.TexCoord.X, 0.5f), "the source's half of the texture");
        Assert.Equal(VGDrawMode.Default, batch.GetCommand(2).DrawMode);
    }

    /// Premultiplied pictures from one texture, one after another, are one command, each its tint:
    /// an atlas's icons in a bar are one draw. Another texture, anything drawn between, or a
    /// different clip starts a command of its own.
    [Fact]
    public void PremultipliedPicturesFromOneTextureInARunAreOneCommandEachItsTint()
    {
        VGContext context = new VGContext();
        OwnedImageData atlas = Image(2, 2);
        OwnedImageData other = Image(2, 2);
        Color red = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Color green = new Color(0.0f, 1.0f, 0.0f, 0.5f);

        context.DrawImagePremultiplied(atlas, new Rectangle(0, 0, 16, 16),
            new Rectangle(0, 0, 1, 1), red);
        context.DrawImagePremultiplied(atlas, new Rectangle(20, 0, 16, 16),
            new Rectangle(1, 0, 1, 1), green);
        VGBatch batch = context.GetBatch();
        Assert.Equal(1, batch.CommandCount); // two icons of one atlas: one draw
        Assert.Equal(12, batch.GetCommand(0).IndexCount);
        Assert.True(Near(batch.Vertices[0].Color.R, 1.0f));
        Assert.True(Near(batch.Vertices[0].Color.G, 0.0f));
        Assert.True(Near(batch.Vertices[4].Color.G, 1.0f));
        Assert.True(Near(batch.Vertices[4].Color.A, 0.5f));

        context.DrawImagePremultiplied(other, new Rectangle(40, 0, 16, 16),
            new Rectangle(0, 0, 1, 1), red);
        Assert.Equal(2, batch.CommandCount);
        context.FillRect(new Rectangle(0, 0, 5, 5), Color.Blue);
        context.DrawImagePremultiplied(other, new Rectangle(60, 0, 16, 16),
            new Rectangle(0, 0, 1, 1), red);
        Assert.Equal(4, batch.CommandCount);
        context.PushClipRect(new Rectangle(0, 0, 30, 30));
        context.DrawImagePremultiplied(other, new Rectangle(80, 0, 16, 16),
            new Rectangle(0, 0, 1, 1), red);
        context.PopClip();
        Assert.Equal(5, batch.CommandCount);
    }

    /// A card's thumbnail with rounded corners: the picture is cut to the rounded rect (no opaque
    /// vertex in a corner's cut-away), each vertex samples the texel of its place in the dest rect
    /// (worked out before the transform), the fringe clamps to the source, and no radius is the
    /// plain image quad.
    [Fact]
    public void DrawImageRoundedMapsTheTextureOntoARoundedRectCutAtItsCorners()
    {
        VGContext context = new VGContext();
        OwnedImageData texture = Image(200, 100);
        Rectangle dest = new Rectangle(10.0f, 20.0f, 100.0f, 50.0f);

        // The right half of the texture.
        Rectangle src = new Rectangle(100.0f, 0.0f, 100.0f, 100.0f);
        context.PushState();
        context.Translate(5.0f, 0.0f);
        context.DrawImageRounded(texture, dest, src, new CornerRadii(10.0f));
        context.PopState();

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Textures.Count);
        Assert.Same(texture, batch.Textures[1]);
        Assert.Equal(1, batch.CommandCount);
        Assert.Equal(1, batch.GetCommand(0).TextureIndex);
        Assert.True(batch.Vertices.Count > 4);

        bool sawLeftEdge = false;
        foreach (VGVertex v in batch.Vertices)
        {
            // Back to the dest rect's space.
            float x = v.Position.X - 5.0f;
            float y = v.Position.Y;
            Assert.True((v.TexCoord.X >= 0.5f - 1e-4f) && (v.TexCoord.X <= 1.0f + 1e-4f),
                "inside the source half, the fringe clamped");
            Assert.True((v.TexCoord.Y >= -1e-4f) && (v.TexCoord.Y <= 1.0f + 1e-4f));
            if (v.Coverage < 1.0f)
            {
                continue;
            }

            // An opaque vertex lies inside the rounded rect: in the top left corner, within the
            // radius of the corner's centre.
            if ((x < 20.0f) && (y < 30.0f))
            {
                float dx = x - 20.0f;
                float dy = y - 30.0f;
                Assert.True((dx * dx) + (dy * dy) <= (10.0f * 10.0f) + 0.5f);
            }

            // The left edge, inset half a fringe.
            if ((x < 11.0f) && (y >= 29.0f) && (y <= 61.0f))
            {
                sawLeftEdge = true;
                Assert.True(Near(v.TexCoord.X, 0.5f + ((x - 10.0f) / 200.0f), 0.001f));
                Assert.True(Near(v.TexCoord.Y, (y - 20.0f) / 50.0f, 0.001f));
            }
        }

        Assert.True(sawLeftEdge);

        VGContext square = new VGContext();
        square.DrawImageRounded(texture, dest, src, new CornerRadii(0.0f));
        Assert.Equal(4, square.GetBatch().Vertices.Count);

        Assert.Equal(new CornerRadii(3.0f), new CornerRadii(3.0f));
        Assert.NotEqual(new CornerRadii(3.0f), new CornerRadii(3.0f, 3.0f, 3.0f, 4.0f));
    }

    // ---- text ----

    [Fact]
    public void UnshapedTextDrawsEachCodepointsGlyphByTheAtlassGlyphId()
    {
        GlyphIdAtlas atlas = new GlyphIdAtlas();
        OwnedImageData texture = Image(64, 64);
        VGContext context = new VGContext();
        context.DrawText("AAB", atlas, texture, new Float2(0.0f, 20.0f), Color.White);

        // Two quads (glyph 7 twice); 'B' has no glyph and draws nothing.
        int quads = 0;
        foreach (VGCommand command in context.GetBatch().Commands)
        {
            quads += command.IndexCount / 6;
        }

        Assert.Equal(2, quads);
    }

    [Fact]
    public void TextEffectsDrawAShadowAGlowAndAnOutlineUnderTheGlyphs()
    {
        GlyphIdAtlas atlas = new GlyphIdAtlas
        {
            AtlasMode = AtlasMode.DistanceField,
        };

        OwnedImageData texture = Image(64, 64);
        VGContext context = new VGContext();
        TextEffects effects = new TextEffects
        {
            ShadowOffset = new Float2(3.0f, 2.0f),
            ShadowBlur = 1.0f,
            ShadowColor = new Color(0.0f, 0.0f, 1.0f, 1.0f),
            GlowRadius = 1.0f,
            GlowColor = new Color(0.0f, 1.0f, 0.0f, 1.0f),
            OutlineWidth = 1.0f,
            OutlineColor = new Color(1.0f, 0.0f, 0.0f, 1.0f),
        };

        context.SetTextEffects(effects);
        context.DrawText("A", atlas, texture, new Float2(10.0f, 20.0f), Color.White);

        List<VGVertex> quads = QuadCorners(context.GetBatch());
        Assert.Equal(4, quads.Count);

        // One texel a pixel over a 4-texel range: a pixel is a quarter of the field's unit. The
        // shadow: offset, blurred over a pixel, its edge where the glyph's is.
        Assert.True(Near(quads[0].Position.X, 13.0f));
        Assert.True(Near(quads[0].Position.Y, 14.0f));
        Assert.True(Near(quads[0].Color.B, 1.0f));
        Assert.True(Near(quads[0].Effect.X, 0.0f));
        Assert.True(Near(quads[0].Effect.Y, 0.25f));

        // The glow: full at the edge, gone a pixel past it (centred half a pixel out).
        Assert.True(Near(quads[1].Position.X, 10.0f));
        Assert.True(Near(quads[1].Color.G, 1.0f));
        Assert.True(Near(quads[1].Effect.X, 0.125f));
        Assert.True(Near(quads[1].Effect.Y, 0.25f));

        // The outline: the edge moved a pixel out, sharp.
        Assert.True(Near(quads[2].Color.R, 1.0f));
        Assert.True(Near(quads[2].Effect.X, 0.25f));
        Assert.True(Near(quads[2].Effect.Y, 0.0f));

        // The glyphs last, as without effects.
        Assert.True(Near(quads[3].Position.X, 10.0f));
        Assert.True(Near(quads[3].Effect.X, 0.0f));
        Assert.True(Near(quads[3].Effect.Y, 0.0f));
    }

    [Fact]
    public void ATextEffectWiderThanTheFieldHoldsIsScaledDownToFit()
    {
        GlyphIdAtlas atlas = new GlyphIdAtlas
        {
            AtlasMode = AtlasMode.DistanceField,
        };

        OwnedImageData texture = Image(64, 64);
        VGContext context = new VGContext();

        // 1.5 field units; the field ends half a unit past the edge.
        TextEffects effects = new TextEffects
        {
            OutlineWidth = 6.0f,
        };

        context.SetTextEffects(effects);
        context.DrawText("A", atlas, texture, new Float2(0.0f, 20.0f), Color.White);
        List<VGVertex> quads = QuadCorners(context.GetBatch());
        Assert.Equal(2, quads.Count);
        Assert.True(Near(quads[0].Effect.X, 0.49f, 0.001f));
    }

    [Fact]
    public void ACoverageFontDrawsOnlyAShadowsOffsetCopyAndEffectsAreState()
    {
        // Coverage: no field to grow or soften.
        GlyphIdAtlas atlas = new GlyphIdAtlas();
        OwnedImageData texture = Image(64, 64);
        VGContext context = new VGContext();
        TextEffects effects = new TextEffects
        {
            ShadowOffset = new Float2(2.0f, 2.0f),
            ShadowBlur = 3.0f,
            ShadowColor = new Color(0.0f, 0.0f, 0.0f, 1.0f),
            OutlineWidth = 1.0f,
            GlowRadius = 2.0f,
        };

        context.PushState();
        context.SetTextEffects(effects);
        context.DrawText("A", atlas, texture, new Float2(0.0f, 20.0f), Color.White);
        List<VGVertex> quads = QuadCorners(context.GetBatch());
        Assert.Equal(2, quads.Count); // the shadow, then the glyph
        Assert.True(Near(quads[0].Position.X, 2.0f));
        Assert.True(Near(quads[0].Effect.Y, 0.0f));
        context.PopState();
        Assert.False(context.TextEffects.Any);
        context.DrawText("A", atlas, texture, new Float2(0.0f, 40.0f), Color.White);
        quads = QuadCorners(context.GetBatch());
        Assert.Equal(3, quads.Count); // one more: the glyph alone
    }

    [Fact]
    public void APremultipliedPictureDrawnAtItsOwnSizeLandsOnThePixelGrid()
    {
        OwnedImageData atlas = Image(32, 32);
        VGContext context = new VGContext();

        // An icon baked at 16 x 16, centred at a half pixel: moved onto whole pixels, its size
        // kept.
        context.DrawImagePremultiplied(atlas, new Rectangle(5.5f, 3.25f, 16, 16),
            new Rectangle(0, 0, 16, 16), Color.White);
        VGBatch batch = context.GetBatch();
        Assert.Equal(4, batch.Vertices.Count);

        float minX = 1e9f;
        float minY = 1e9f;
        float maxX = -1e9f;
        float maxY = -1e9f;
        foreach (VGVertex v in batch.Vertices)
        {
            minX = Min(minX, v.Position.X);
            minY = Min(minY, v.Position.Y);
            maxX = Max(maxX, v.Position.X);
            maxY = Max(maxY, v.Position.Y);
        }

        Assert.True(Near(minX, Round(5.5f)));
        Assert.True(Near(minY, 3.0f));
        Assert.True(Near(maxX - minX, 16.0f));
        Assert.True(Near(maxY - minY, 16.0f));

        // Drawn larger than it was baked, it is scaled where it was asked for.
        context.Clear();
        context.DrawImagePremultiplied(atlas, new Rectangle(5.5f, 3.25f, 24, 24),
            new Rectangle(0, 0, 16, 16), Color.White);
        bool sawAsked = false;
        foreach (VGVertex v in context.GetBatch().Vertices)
        {
            sawAsked = sawAsked || (Near(v.Position.X, 5.5f) && Near(v.Position.Y, 3.25f));
        }

        Assert.True(sawAsked);
    }

    private static OwnedImageData Image(uint width, uint height) =>
        new OwnedImageData(width, height, PixelFormat.RGBA8, default, ImageColorSpace.Linear);

    /// The first vertex of each quad of a batch, in draw order.
    private static List<VGVertex> QuadCorners(VGBatch batch)
    {
        List<VGVertex> corners = [];
        for (int i = 0; (i + 3) < batch.Vertices.Count; i += 4)
        {
            corners.Add(batch.Vertices[i]);
        }

        return corners;
    }

    /// An atlas whose glyphs are not their codepoints: 'A' is glyph 7 and 'B' has none, as a
    /// font's own glyph ids are.
    private sealed class GlyphIdAtlas : IFontAtlas
    {
        /// A distance-field atlas when asked (effects read its range): 4 texels, one texel a
        /// pixel.
        public AtlasMode AtlasMode { get; set; } = AtlasMode.Coverage;

        public AtlasMode Mode => AtlasMode;

        public float DistanceFieldRange =>
            (AtlasMode == AtlasMode.DistanceField) ? 4.0f : 0.0f;

        public uint Width => 64;

        public uint Height => 64;

        public Span<byte> PixelData => default;

        public Float2 WhitePixelUV => new Float2(0.5f, 0.5f);

        public int GlyphFor(int codepoint) => (codepoint == 'A') ? 7 : -1;

        public bool Contains(int glyphId) => glyphId == 7;

        public bool TryGetRegion(int glyphId, out AtlasRegion region)
        {
            region = (glyphId == 7)
                ? new AtlasRegion(0, 0, 8, 8, 0.0f, -8.0f, 10.0f)
                : default;
            return glyphId == 7;
        }

        public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY,
            out GlyphQuad quad)
        {
            quad = default;
            if (glyphId != 7)
            {
                return false;
            }

            quad = new GlyphQuad(cursorX, cursorY - 8.0f, cursorX + 8.0f, cursorY, 0, 0, 0.125f,
                0.125f);
            cursorX += 10.0f;
            return true;
        }

        public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
        {
            float cursor = x;
            return GetGlyphQuad(glyphId, ref cursor, y, out quad);
        }
    }
}
