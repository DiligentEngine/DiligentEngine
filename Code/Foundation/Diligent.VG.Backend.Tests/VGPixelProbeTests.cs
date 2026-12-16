using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.VG.Backend.Tests;

/// Deterministic vector scenes on a REAL device, read back and asserted STRUCTURALLY: the fill
/// rules, stencil path clipping, the colour pipelines agreeing, gradient spreads, the blend
/// modes, and what multisampling does to a hard edge.
///
/// Semantic probes rather than stored image comparisons, so there is no drift between drivers
/// or cards, and each assertion names the property it guards rather than "it changed".
///
/// A THEORY PER BACKEND, where the Beef had one case looping over all three. The vector path is
/// stencil heavy and configured per backend, so one passing says nothing about another, and an
/// xunit theory row makes the backend part of the test's NAME rather than only of a failure
/// message: three results instead of one, and a WebGPU regression no longer hides behind a
/// Vulkan pass in the same case.
public sealed class VGPixelProbeTests
{
    private const uint Size = VGSceneRenderer.Size;

    private static Color ByteColor(byte r, byte g, byte b) =>
        VGSceneRenderer.ByteColor(r, g, b);

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void FillRulesAndStencilClipsHold(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            // An even odd donut: the ring fills, the core stays open.
            PathBuilder donut = new PathBuilder();
            ShapeBuilder.BuildCircle(new Float2(32.0f, 64.0f), 28.0f, donut);
            ShapeBuilder.BuildCircle(new Float2(32.0f, 64.0f), 12.0f, donut);
            context.FillPath(donut.ToPath(), ByteColor(255, 160, 60), FillRule.EvenOdd, false);

            // Stripes under a star shaped clip: only what is inside the star survives.
            context.PushState();
            context.Translate(96.0f, 64.0f);

            PathBuilder star = new PathBuilder();
            ShapeBuilder.BuildStar(new Float2(0.0f, 0.0f), 30.0f, 12.0f, 5, star);
            context.PushClipPath(star.ToPath());

            for (int i = -4; i <= 4; i++)
            {
                PathBuilder stripe = new PathBuilder();
                float y = (i * 8.0f) - 2.0f;
                stripe.MoveTo(-32.0f, y);
                stripe.LineTo(32.0f, y);
                stripe.LineTo(32.0f, y + 4.0f);
                stripe.LineTo(-32.0f, y + 4.0f);
                stripe.Close();
                context.FillPath(stripe.ToPath(), ByteColor(240, 200, 60), FillRule.NonZero,
                    false);
            }

            context.PopClipPath();
            context.PopState();
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        // Inside the ring band.
        Assert.True(image!.At(32 + 20, 64)[0] > 200, "the ring filled");

        // The even odd core is OPEN, so the background shows through.
        Assert.True(image.At(32, 64)[0] < 40, "the core stayed open");

        // Inside the star, where a stripe crosses.
        Assert.True(image.At(96, 64)[0] > 180, "the clip let the stripes through");

        // On a stripe's row but OUTSIDE the star.
        Assert.True(image.At(96 + 31, 64 - 31)[0] < 40, "and clipped them everywhere else");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void TheColourPipelinesAgreeAndSpreadsRepeat(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            // A solid and a same colour two stop gradient, butted together: the seam is the
            // test. One decodes through the vertex colour, the other through the ramp, and the
            // two have to land on the same value.
            PathBuilder solid = new PathBuilder();
            solid.MoveTo(0, 0);
            solid.LineTo(32, 0);
            solid.LineTo(32, 40);
            solid.LineTo(0, 40);
            solid.Close();
            context.FillPath(solid.ToPath(), ByteColor(180, 60, 40), FillRule.NonZero, false);

            VGLinearGradientFill flat = new VGLinearGradientFill(new Float2(32.0f, 0.0f),
                new Float2(64.0f, 0.0f));
            flat.AddStop(0.0f, ByteColor(180, 60, 40));
            flat.AddStop(1.0f, ByteColor(180, 60, 40));

            PathBuilder gradient = new PathBuilder();
            gradient.MoveTo(32, 0);
            gradient.LineTo(64, 0);
            gradient.LineTo(64, 40);
            gradient.LineTo(32, 40);
            gradient.Close();
            context.FillPath(gradient.ToPath(), flat, FillRule.NonZero, false);

            // A red to blue ramp over a third of the band, REPEATED: it should read red again
            // where the second period starts.
            VGLinearGradientFill repeat = new VGLinearGradientFill(new Float2(0.0f, 0.0f),
                new Float2(32.0f, 0.0f));
            repeat.AddStop(0.0f, ByteColor(220, 40, 40));
            repeat.AddStop(1.0f, ByteColor(40, 40, 220));
            repeat.Spread = VGGradientSpread.Repeat;

            PathBuilder band = new PathBuilder();
            band.MoveTo(0, 80);
            band.LineTo(96, 80);
            band.LineTo(96, 120);
            band.LineTo(0, 120);
            band.Close();
            context.FillPath(band.ToPath(), repeat, FillRule.NonZero, false);
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        Span<byte> solidPixel = image!.At(16, 20);
        Span<byte> gradientPixel = image.At(48, 20);
        Assert.True(System.Math.Abs(solidPixel[0] - gradientPixel[0]) <= 2, "red agrees");
        Assert.True(System.Math.Abs(solidPixel[1] - gradientPixel[1]) <= 2, "green agrees");
        Assert.True(System.Math.Abs(solidPixel[2] - gradientPixel[2]) <= 2, "blue agrees");

        // And both are the colour that was actually authored.
        Assert.True(System.Math.Abs(solidPixel[0] - 180) <= 2,
            "and it is the authored colour");

        Span<byte> periodStart = image.At(4, 100);
        Span<byte> periodEnd = image.At(30, 100);
        Span<byte> secondPeriod = image.At(36, 100);
        Assert.True(periodStart[0] > periodStart[2], "the first period starts red");
        Assert.True(periodEnd[2] > periodEnd[0], "and ends blue");
        Assert.True(secondPeriod[0] > secondPeriod[2], "then repeats back to red");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void TheBlendModesActOverALightStrip(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            PathBuilder strip = new PathBuilder();
            strip.MoveTo(0, 48);
            strip.LineTo(128, 48);
            strip.LineTo(128, 80);
            strip.LineTo(0, 80);
            strip.Close();
            context.FillPath(strip.ToPath(), ByteColor(220, 220, 225), FillRule.NonZero,
                false);

            (float X, VGBlendMode Mode)[] entries =
            [
                (20.0f, VGBlendMode.Additive),
                (60.0f, VGBlendMode.Multiply),
                (100.0f, VGBlendMode.Normal),
            ];

            foreach ((float x, VGBlendMode mode) in entries)
            {
                context.SetBlendMode(mode);

                PathBuilder circle = new PathBuilder();
                ShapeBuilder.BuildCircle(new Float2(x, 64.0f), 14.0f, circle);
                context.FillPath(circle.ToPath(), ByteColor(180, 60, 40), FillRule.NonZero,
                    false);

                context.SetBlendMode(VGBlendMode.Normal);
            }
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        Span<byte> strip = image!.At(40, 64);
        Span<byte> additive = image.At(20, 64);
        Span<byte> multiply = image.At(60, 64);
        Span<byte> normal = image.At(100, 64);

        Assert.True(additive[0] >= 250, "adding clips the red channel");
        Assert.True(multiply[1] < strip[1] - 40, "multiplying darkens the strip");
        Assert.True(System.Math.Abs(normal[0] - 180) <= 2, "and normal is the authored red");
        Assert.True(System.Math.Abs(normal[1] - 60) <= 2, "and its green");
    }

    /// The same scene in a Linear and an Encoded canvas. Linear blends linear light (half black
    /// over white is 73% grey, byte 188); Encoded blends the encoded values as browsers do (50%
    /// grey, byte 128). A gradient's ramp is baked from the authored stops, so it runs as
    /// authored in both (its middle is byte 128) once Encoded re-encodes what it samples, and a
    /// solid colour reads as authored in both.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AnEncodedCanvasBlendsEncodedValuesALinearOneLinearLight(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        BlendSpaceReadings linear = ReadBlendSpace(fixture, VGBlendSpace.Linear);
        BlendSpaceReadings encoded = ReadBlendSpace(fixture, VGBlendSpace.Encoded);
        string name = kind.ToString();

        Assert.True(System.Math.Abs(linear.HalfBlack - 188) <= 2,
            $"{name} linear: half black over white read {linear.HalfBlack}");
        Assert.True(System.Math.Abs(encoded.HalfBlack - 128) <= 2,
            $"{name} encoded: half black over white read {encoded.HalfBlack}");
        Assert.True(System.Math.Abs(linear.GradientMid - 128) <= 6,
            $"{name} linear: the gradient's middle read {linear.GradientMid}");
        Assert.True(System.Math.Abs(encoded.GradientMid - 128) <= 6,
            $"{name} encoded: the gradient's middle read {encoded.GradientMid}");

        int[] authored = [180, 60, 40];
        for (int c = 0; c < 3; c++)
        {
            Assert.True(System.Math.Abs(linear.Solid[c] - authored[c]) <= 2,
                $"{name} linear: a solid colour as authored");
            Assert.True(System.Math.Abs(encoded.Solid[c] - authored[c]) <= 2,
                $"{name} encoded: a solid colour as authored");
        }
    }

    /// A stencil then cover fill under a clip path stays inside the clip. A concave shape over
    /// the whole canvas, filled inside a rounded clip: its cover passed wherever the stencil was
    /// not the clip value, which includes everywhere outside the clip (stencil nought), so it
    /// painted the corners.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AStencilFillUnderAClipPathStaysInsideTheClip(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            PathBuilder clipBuilder = new PathBuilder();
            ShapeBuilder.BuildRoundedRect(new Rectangle(16, 16, 96, 96), new CornerRadii(24),
                clipBuilder);
            context.PushClipPath(clipBuilder.ToPath());

            // The canvas with a notch cut up from its bottom edge to the middle.
            PathBuilder dented = new PathBuilder();
            dented.MoveTo(0, 0);
            dented.LineTo(128, 0);
            dented.LineTo(128, 128);
            dented.LineTo(64, 64);
            dented.LineTo(0, 128);
            dented.Close();
            context.FillPath(dented.ToPath(), ByteColor(255, 0, 0), FillRule.NonZero, false);
            context.PopClipPath();

            // The clip mask is intact after the fill: a fill after the pop covers everything.
            context.FillPath(Rect(0, 120, 128, 128), ByteColor(0, 0, 255), FillRule.NonZero,
                false);
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = kind.ToString();
        Assert.True(Red(image!, 40, 40), $"{name}: inside the shape and the clip");
        Assert.True(Red(image, 100, 40), $"{name}: inside the shape and the clip, right");
        Assert.True(Dark(image, 4, 4), $"{name}: inside the shape, outside the clip");
        Assert.True(Dark(image, 124, 60), $"{name}: inside the shape, right of the clip");
        Assert.True(Dark(image, 20, 20),
            $"{name}: inside the shape, outside the clip's rounded corner");
        Assert.True(Dark(image, 64, 100), $"{name}: inside the clip, in the notch");
        Assert.True(Blue(image, 4, 124), $"{name}: after the pop, outside where the clip was");
        Assert.True(Blue(image, 64, 124), $"{name}: after the pop, in the notch");
    }

    /// Clip paths NEST as intersections: two rounded clips, the inner overlapping the outer's
    /// top left corner, then a clip rect inside the outer. Red fills the canvas under both clips
    /// and only their intersection shows, the outer's rounded corner included; with the inner
    /// popped, blue fills the outer alone; inside it, a clip rect confines green to its left
    /// part.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ClipPathsNestAsIntersectionsWithAClipRectInsideOne(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            PathBuilder outerBuilder = new PathBuilder();
            ShapeBuilder.BuildRoundedRect(new Rectangle(16, 16, 96, 96), new CornerRadii(24),
                outerBuilder);
            PathBuilder innerBuilder = new PathBuilder();
            ShapeBuilder.BuildRoundedRect(new Rectangle(4, 4, 64, 64), new CornerRadii(12),
                innerBuilder);

            context.PushClipPath(outerBuilder.ToPath());
            context.PushClipPath(innerBuilder.ToPath());
            context.FillPath(Rect(0, 0, 128, 128), ByteColor(255, 0, 0), FillRule.NonZero,
                false);
            context.PopClipPath();

            // The outer alone, below the inner's square: blue.
            context.FillPath(Rect(0, 72, 128, 128), ByteColor(0, 0, 255), FillRule.NonZero,
                false);

            // A clip rect inside the outer: green on its left part of the band x 72..128.
            context.PushClipRect(new Rectangle(72, 0, 24, 72));
            context.FillPath(Rect(0, 0, 128, 128), ByteColor(0, 255, 0), FillRule.NonZero,
                false);
            context.PopClip();
            context.PopClipPath();
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = kind.ToString();
        Assert.True(Red(image!, 40, 40), $"{name}: inside both");
        Assert.True(Dark(image, 19, 19),
            $"{name}: inside the inner, outside the outer's rounded corner");
        Assert.True(Dark(image, 10, 40), $"{name}: inside the inner, left of the outer");
        Assert.True(Dark(image, 70, 40),
            $"{name}: inside the outer, right of the inner, before the clip rect");
        Assert.True(Dark(image, 64, 66),
            $"{name}: inside the inner's square, outside its rounded corner");
        Assert.True(Blue(image, 60, 100), $"{name}: the outer alone after the pop");
        Assert.True(Dark(image, 108, 108), $"{name}: outside the outer's rounded corner");
        Assert.True(Green(image, 84, 40), $"{name}: the clip rect inside the outer");
        Assert.True(Dark(image, 100, 40),
            $"{name}: inside the outer, right of the clip rect");
        Assert.True(Dark(image, 84, 8), $"{name}: inside the clip rect, above the outer");
    }

    /// Analytic boxes: a rounded fill with whole pixel straight edges, a one pixel border with
    /// no halo, and a border width per side, drawn by the box shader.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AnalyticBoxesFillBorderWithoutAHaloAndTakeAWidthPerSide(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            // A rounded fill.
            context.DrawBox(new Rectangle(16, 16, 48, 48), new CornerRadii(16.0f),
                ByteColor(220, 40, 40));

            // A one pixel border, no fill.
            context.DrawBox(new Rectangle(80, 16, 32, 32), default, default,
                new BorderWidths(1.0f), ByteColor(60, 60, 240));

            // Six pixels of border on the left, none on the right, two above and below.
            context.DrawBox(new Rectangle(16, 80, 48, 32), default, default,
                new BorderWidths(2.0f, 0.0f, 2.0f, 6.0f), ByteColor(40, 200, 40));

            // A canvas scaled to 0.48 (a game UI at a reference resolution): a 2 px border,
            // snapped to one whole device pixel.
            context.PushState();
            context.Scale(0.48f, 0.48f);
            context.DrawBox(new Rectangle(180, 152, 40, 16), default, default,
                new BorderWidths(2.0f), ByteColor(40, 200, 40));
            context.PopState();

            // A colour per side, four pixels wide: red above, green right, blue below, white
            // left.
            context.DrawBox(new Rectangle(80, 64, 40, 40), default, default,
                new BorderWidths(4.0f),
                new BorderColors(ByteColor(220, 40, 40), ByteColor(40, 200, 40),
                    ByteColor(60, 60, 240), ByteColor(255, 255, 255)));
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = kind.ToString();

        // The fill: inside, its straight edges on whole pixels (no fringe), and clear outside
        // its rounded corner.
        Assert.True(BoxRed(image!, 40, 40), $"{name}: the fill");
        Assert.True(BoxRed(image, 40, 16), $"{name}: the fill's top row");
        Assert.True(VeryDark(image, 40, 15), $"{name}: nothing above the fill");
        Assert.True(VeryDark(image, 18, 18), $"{name}: outside the corner's arc");

        // The one pixel border: its row lit, nothing outside it, the inside clear.
        Assert.True(BoxBlue(image, 96, 16), $"{name}: the border's row");
        Assert.True(VeryDark(image, 96, 15), $"{name}: no halo outside the border");
        Assert.True(VeryDark(image, 96, 18), $"{name}: no fill inside the border");
        Assert.True(BoxBlue(image, 80, 30), $"{name}: the border's column");
        Assert.True(VeryDark(image, 79, 30), $"{name}: no halo left of the border");

        // Per side: six on the left, none on the right.
        int left = 0;
        for (uint x = 14; x < 30; x++)
        {
            left += BoxGreen(image, x, 96) ? 1 : 0;
        }

        Assert.True(left == 6, $"{name}: {left} pixels of left border");
        Assert.True(VeryDark(image, 62, 96), $"{name}: no right border");
        Assert.True(VeryDark(image, 64, 96), $"{name}: nothing right of the box");
        Assert.True(BoxGreen(image, 40, 80), $"{name}: the top border");
        Assert.True(VeryDark(image, 40, 83), $"{name}: inside, under the top border");

        // The scaled box: device 86.4..105.6 x 72.96..80.64, snapped to 86..106 x 73..81; its
        // top border one full pixel row, nothing above it, nothing under it.
        Assert.True(BoxGreen(image, 96, 73), $"{name}: the scaled box's top border");
        Assert.True(VeryDark(image, 96, 72), $"{name}: nothing above the scaled box");
        Assert.True(VeryDark(image, 96, 75), $"{name}: one pixel, nothing under it");

        // Per side colours: each side's middle is its own; the top left corner splits along its
        // diagonal (nearer the left edge white, nearer the top red); the inside stays clear.
        Assert.True(BoxRed(image, 100, 65), $"{name}: the top side");
        Assert.True(BoxGreen(image, 118, 84), $"{name}: the right side");
        Assert.True(BoxBlue(image, 100, 102), $"{name}: the bottom side");
        Assert.True(White(image, 81, 84), $"{name}: the left side");
        Assert.True(White(image, 81, 67), $"{name}: the corner, nearer the left edge");
        Assert.True(BoxRed(image, 83, 65), $"{name}: the corner, nearer the top");
        Assert.True(VeryDark(image, 100, 84), $"{name}: the inside clear");
    }

    /// A box's shader returns the fill early well inside the box: a see-through fill is one colour
    /// from the middle up to each border, whatever the widths and radii, and the borders keep
    /// theirs.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ABoxesFillIsOneColourUpToItsBorders(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.DrawBox(new Rectangle(16, 16, 96, 96),
                new CornerRadii(30.0f, 4.0f, 12.0f, 0.0f), new Color(0.8f, 0.2f, 0.4f, 0.5f),
                new BorderWidths(3.0f, 9.0f, 5.0f, 1.0f), ByteColor(40, 200, 40));
        });

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = kind.ToString();
        Assert.False(VeryDark(image!, 64, 64), $"{name}: the fill shows");
        Assert.False(BoxGreen(image, 64, 64), $"{name}: the fill is not the border");

        // Inside the borders: x from 17 to 102, y from 19 to 106.
        for (uint x = 17; x < 103; x++)
        {
            AssertSameColour(image, x, 64, name);
        }

        for (uint y = 19; y < 107; y++)
        {
            AssertSameColour(image, 64, y, name);
        }

        Assert.True(BoxGreen(image, 16, 64), $"{name}: the left border");
        Assert.True(BoxGreen(image, 103, 64), $"{name}: the right border");
        Assert.True(BoxGreen(image, 64, 18), $"{name}: the top border");
        Assert.True(BoxGreen(image, 64, 107), $"{name}: the bottom border");
        Assert.True(VeryDark(image, 18, 18), $"{name}: outside the corner's arc");
    }

    /// A layer fades a group as one, nests, and clips inside. Half of opaque red over black is
    /// byte 188 linear and 128 encoded, where the overlap of two half red shapes would be 225
    /// and 191; a quarter of white (a half layer in a half layer) is 137 and 64. A clip path and
    /// a clip rect inside a layer clip there, at the right place. Linear, encoded, and
    /// multisampled.
    [Theory]
    [InlineData(ProbeBackend.Vulkan, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.Vulkan, VGBlendSpace.Encoded, 1u)]
    [InlineData(ProbeBackend.Vulkan, VGBlendSpace.Linear, 4u)]
    [InlineData(ProbeBackend.WebGpu, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.WebGpu, VGBlendSpace.Encoded, 1u)]
    [InlineData(ProbeBackend.WebGpu, VGBlendSpace.Linear, 4u)]
    [InlineData(ProbeBackend.Dx12, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.Dx12, VGBlendSpace.Encoded, 1u)]
    [InlineData(ProbeBackend.Dx12, VGBlendSpace.Linear, 4u)]
    public void ALayerFadesAGroupAsOneNestsAndClipsInside(ProbeBackend kind,
        VGBlendSpace space, uint sampleCount)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.PushLayer(0.5f);
            context.FillRect(new Rectangle(8, 4, 40, 20), ByteColor(255, 0, 0));
            context.FillRect(new Rectangle(28, 4, 40, 20), ByteColor(255, 0, 0));
            context.PopLayer();

            context.PushLayer(0.5f);
            context.PushLayer(0.5f);
            context.FillRect(new Rectangle(8, 32, 40, 20), ByteColor(255, 255, 255));
            context.PopLayer();
            context.PopLayer();

            context.PushLayer(1.0f);
            context.PushClipPath(Rect(70, 60, 95, 100));
            context.FillRect(new Rectangle(70, 60, 50, 40), ByteColor(255, 255, 255));
            context.PopClipPath();
            context.PushClipRect(new Rectangle(8, 60, 20, 40));
            context.FillRect(new Rectangle(8, 60, 52, 40), ByteColor(255, 255, 255));
            context.PopClip();
            context.PopLayer();
        }, sampleCount, space);

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = $"{kind} {space} x{sampleCount}";
        bool encoded = space == VGBlendSpace.Encoded;
        int half = encoded ? 128 : 188;
        int quarter = encoded ? 64 : 137;
        int alone = image!.At(18, 14)[0];
        int overlap = image.At(38, 14)[0];
        int quartered = image.At(28, 42)[0];

        Assert.True(System.Math.Abs(alone - half) <= 2,
            $"{name}: a half layer's red read {alone}");
        Assert.True(System.Math.Abs(overlap - half) <= 2,
            $"{name}: the overlap read {overlap}, drawn once, not twice");
        Assert.True(image.At(38, 14)[1] <= 2, $"{name}: no green in the red");
        Assert.True(System.Math.Abs(quartered - quarter) <= 2,
            $"{name}: a half layer in a half layer read {quartered}");
        Assert.True(image.At(80, 80)[0] >= 253, $"{name}: inside the clip path");
        Assert.True(image.At(110, 80)[0] <= 2, $"{name}: outside the clip path");
        Assert.True(image.At(9, 80)[0] >= 253,
            $"{name}: inside the clip rect, at its edge");
        Assert.True(image.At(45, 80)[0] <= 2, $"{name}: outside the clip rect");
        Assert.True(image.At(6, 80)[0] <= 2,
            $"{name}: left of the content: the layer lands where it was drawn");
    }

    /// A white square 20 px wide in a layer blurred by a sigma of 4, read across its middle row
    /// in an Encoded canvas (the blur blends encoded values): the middle nearly white, the
    /// pixels either side of the edge half each, a sigma out about a fifth, three sigmas out
    /// nothing, the same down as across. Single and multisampled.
    [Theory]
    [InlineData(ProbeBackend.Vulkan, 1u)]
    [InlineData(ProbeBackend.Vulkan, 4u)]
    [InlineData(ProbeBackend.WebGpu, 1u)]
    [InlineData(ProbeBackend.WebGpu, 4u)]
    [InlineData(ProbeBackend.Dx12, 1u)]
    [InlineData(ProbeBackend.Dx12, 4u)]
    public void ALayerBlursBeforeItsComposite(ProbeBackend kind, uint sampleCount)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.PushLayer(1.0f, VGBlendMode.Normal, 4.0f);
            context.FillRect(new Rectangle(40, 40, 20, 20), ByteColor(255, 255, 255));
            context.PopLayer();
        }, sampleCount, VGBlendSpace.Encoded);

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = $"{kind} x{sampleCount}";
        int middle = image!.At(50, 50)[0];
        int inside = image.At(40, 50)[0];
        int outside = image.At(39, 50)[0];
        int sigmaOut = image.At(36, 50)[0];
        int far = image.At(26, 50)[0];
        string detail = $"{name}: middle {middle}, edge {inside}/{outside}, "
            + $"a sigma out {sigmaOut}, far {far}";

        Assert.True(middle >= 240, detail);

        // The two halves of the edge.
        Assert.True(System.Math.Abs(inside + outside - 252) <= 10, detail);
        Assert.True(inside > outside, detail);
        Assert.True(System.Math.Abs(sigmaOut - 48) <= 10, detail);
        Assert.True(far <= 2, detail);
        Assert.True(System.Math.Abs(image.At(50, 39)[0] - outside) <= 2,
            $"{detail}: down as across");
        Assert.True(System.Math.Abs(image.At(60, 50)[0] - outside) <= 2,
            $"{detail}: and symmetric");
    }

    /// Colour filters at a layer's composite, in an Encoded canvas (byte values as authored): a
    /// red square greyed by saturation 0 reads its luma, 0.2126 of 255; a white one at
    /// brightness 0.5 reads half; saturation 2 leaves red red (it cannot be more vivid); a plain
    /// layer is untouched.
    [Theory]
    [InlineData(ProbeBackend.Vulkan, 1u)]
    [InlineData(ProbeBackend.Vulkan, 4u)]
    [InlineData(ProbeBackend.WebGpu, 1u)]
    [InlineData(ProbeBackend.WebGpu, 4u)]
    [InlineData(ProbeBackend.Dx12, 1u)]
    [InlineData(ProbeBackend.Dx12, 4u)]
    public void ALayersCompositeFiltersItsColourBySaturationAndBrightness(ProbeBackend kind,
        uint sampleCount)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.PushLayer(1.0f, VGBlendMode.Normal, 0.0f, 0.0f, 1.0f);
            context.FillRect(new Rectangle(8, 8, 20, 20), ByteColor(255, 0, 0));
            context.PopLayer();
            context.PushLayer(1.0f, VGBlendMode.Normal, 0.0f, 1.0f, 0.5f);
            context.FillRect(new Rectangle(40, 8, 20, 20), ByteColor(255, 255, 255));
            context.PopLayer();
            context.PushLayer(1.0f, VGBlendMode.Normal, 0.0f, 2.0f, 1.0f);
            context.FillRect(new Rectangle(72, 8, 20, 20), ByteColor(255, 0, 0));
            context.PopLayer();
            context.PushLayer(1.0f);
            context.FillRect(new Rectangle(104, 8, 20, 20), ByteColor(0, 128, 255));
            context.PopLayer();
        }, sampleCount, VGBlendSpace.Encoded);

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = $"{kind} x{sampleCount}";
        Span<byte> grey = image!.At(18, 18);
        string greyText = $"{name}: grey {grey[0]},{grey[1]},{grey[2]}";
        Assert.True(System.Math.Abs(grey[0] - 54) <= 2, greyText);
        Assert.True(System.Math.Abs(grey[1] - 54) <= 2, greyText);
        Assert.True(System.Math.Abs(grey[2] - 54) <= 2, greyText);
        Assert.True(System.Math.Abs(image.At(50, 18)[0] - 128) <= 2,
            $"{name}: dimmed to half");
        Assert.True((image.At(82, 18)[0] >= 253) && (image.At(82, 18)[1] <= 2),
            $"{name}: vivid red stays red");
        Assert.True((System.Math.Abs(image.At(114, 18)[1] - 128) <= 2)
            && (image.At(114, 18)[2] >= 253), $"{name}: a plain layer, untouched");
    }

    /// A red half and a blue half meet at x = 64; a backdrop blur over the middle of the seam
    /// mixes them there and leaves the seam sharp above it, and a half faded green layer drawn
    /// before it (moved under the backdrop's layer) still reads half. Encoded, so a half is byte
    /// 128.
    [Theory]
    [InlineData(ProbeBackend.Vulkan, 1u)]
    [InlineData(ProbeBackend.Vulkan, 4u)]
    [InlineData(ProbeBackend.WebGpu, 1u)]
    [InlineData(ProbeBackend.WebGpu, 4u)]
    [InlineData(ProbeBackend.Dx12, 1u)]
    [InlineData(ProbeBackend.Dx12, 4u)]
    public void ABackdropBlurBlursWhatTheCanvasDrewBehindAShape(ProbeBackend kind,
        uint sampleCount)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.FillRect(new Rectangle(0, 0, 64, 128), ByteColor(255, 0, 0));
            context.FillRect(new Rectangle(64, 0, 64, 128), ByteColor(0, 0, 255));
            context.PushLayer(0.5f);
            context.FillRect(new Rectangle(8, 100, 20, 20), ByteColor(0, 255, 0));
            context.PopLayer();
            context.DrawBackdropBlur(new Rectangle(40, 40, 48, 40), new CornerRadii(6.0f),
                4.0f);
        }, sampleCount, VGBlendSpace.Encoded);

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string name = $"{kind} x{sampleCount}";
        Span<byte> seamLeft = image!.At(63, 60);
        Span<byte> seamRight = image.At(64, 60);
        string detail = $"{name}: the seam in the backdrop {seamLeft[0]},{seamLeft[2]} | "
            + $"{seamRight[0]},{seamRight[2]}";

        // Mixed.
        Assert.True(System.Math.Abs(seamLeft[0] + seamRight[0] - 255) <= 12, detail);
        Assert.True(System.Math.Abs(seamLeft[2] + seamRight[2] - 255) <= 12, detail);
        Assert.True(seamLeft[0] > 100, detail);
        Assert.True(seamRight[2] > 100, detail);

        // And each side carries the other: a sharp seam also sums to the full value.
        Assert.True(seamLeft[2] >= 60, detail);
        Assert.True(seamRight[0] >= 60, detail);
        Assert.True(image.At(63, 20)[0] >= 253,
            $"{name}: above the backdrop the seam is sharp");
        Assert.True(image.At(63, 20)[2] <= 2,
            $"{name}: above the backdrop the seam is sharp");
        Assert.True(image.At(64, 20)[2] >= 253,
            $"{name}: above the backdrop the seam is sharp");
        Assert.True(image.At(44, 60)[0] >= 245,
            $"{name}: well inside the red, blurred red is red");
        Assert.True(System.Math.Abs(image.At(18, 110)[1] - 128) <= 3,
            $"{name}: the earlier layer, half green");
    }

    /// An inset shadow on a rounded box: strong just inside the edge, gone at the middle, and
    /// nothing in the corners outside the arc (inside the shadow's quads, outside the box).
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AnInsetBoxShadowStaysInsideItsRoundedBox(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
            context.FillBoxShadow(new Rectangle(20, 20, 80, 80), new CornerRadii(24.0f), 8.0f,
                ByteColor(255, 0, 0), true));

        Assert.True((image != null) && image.Valid, "the scene rendered");

        string detail = $"{kind}: corner {image!.At(21, 21)[0]}, edge {image.At(21, 60)[0]}, "
            + $"middle {image.At(60, 60)[0]}";

        // Outside the arc: no shadow.
        Assert.True(image.At(21, 21)[0] <= 2, detail);
        Assert.True(image.At(23, 23)[0] <= 2, detail);

        // Just inside the straight edge: strong.
        Assert.True(image.At(21, 60)[0] >= 120, detail);

        // The middle, 40 px in at sigma 4: gone.
        Assert.True(image.At(60, 60)[0] <= 4, detail);
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void MultisamplingSoftensAHardDiagonal(ProbeBackend kind)
    {
        // A stencil then cover fill has HARD edges: there are no analytic fringes, so what
        // smooths an edge is the multisample resolve and nothing else. A diagonal must alias at
        // one sample, every pixel wholly background or wholly fill, and antialias at four.
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        static void Diagonal(VGContext context)
        {
            PathBuilder triangle = new PathBuilder();
            triangle.MoveTo(10, 10);
            triangle.LineTo(110, 10);
            triangle.LineTo(10, 110);
            triangle.Close();
            context.FillPath(triangle.ToPath(), ByteColor(180, 60, 40), FillRule.NonZero,
                false);
        }

        CapturedImage? aliased = VGSceneRenderer.RenderScene(fixture, Diagonal, 1);
        CapturedImage? smooth = VGSceneRenderer.RenderScene(fixture, Diagonal, 4);

        Assert.True((aliased != null) && aliased.Valid, "the aliased scene rendered");
        Assert.True((smooth != null) && smooth.Valid, "the multisampled one too");

        // The interior keeps the authored colour exactly through the resolve.
        Assert.True(System.Math.Abs(smooth!.At(20, 20)[0] - 180) <= 2,
            "the interior is untouched");
        Assert.True(System.Math.Abs(smooth.At(20, 20)[1] - 60) <= 2, "in green too");

        Assert.Equal(0, CountIntermediate(aliased!));
        Assert.True(CountIntermediate(smooth) >= 30, "four samples soften it");
    }

    /// The in between reds across the hypotenuse: every column from 30 to 90 crosses it once.
    /// The fill is 180 and the background nought.
    private static int CountIntermediate(CapturedImage image)
    {
        int count = 0;
        for (uint x = 30; x <= 90; x++)
        {
            for (uint y = 10; y <= 110; y++)
            {
                byte r = image.At(x, y)[0];
                if ((r > 15) && (r < 165))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static BlendSpaceReadings ReadBlendSpace(VGProbeFixture fixture,
        VGBlendSpace space)
    {
        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            context.FillPath(Rect(0, 0, 128, 40), ByteColor(255, 255, 255), FillRule.NonZero,
                false);
            context.FillPath(Rect(0, 0, 128, 40), new Color(0.0f, 0.0f, 0.0f, 0.5f),
                FillRule.NonZero, false);

            VGLinearGradientFill ramp = new VGLinearGradientFill(new Float2(0.0f, 0.0f),
                new Float2(128.0f, 0.0f));
            ramp.AddStop(0.0f, ByteColor(0, 0, 0));
            ramp.AddStop(1.0f, ByteColor(255, 255, 255));
            context.FillPath(Rect(0, 44, 128, 84), ramp, FillRule.NonZero, false);

            context.FillPath(Rect(0, 88, 128, 128), ByteColor(180, 60, 40), FillRule.NonZero,
                false);
        }, 1, space);

        Assert.True((image != null) && image.Valid, "the scene rendered");

        BlendSpaceReadings readings = default;
        readings.HalfBlack = image!.At(64, 20)[0];
        readings.GradientMid = image.At(64, 64)[0];

        Span<byte> solid = image.At(64, 108);
        readings.Solid = [solid[0], solid[1], solid[2]];
        return readings;
    }

    /// An axis aligned rectangle path from its CORNERS, which is what the Beef's helper of the
    /// same name took: not a Rectangle, whose constructor is x, y, width, height.
    private static Path Rect(float x0, float y0, float x1, float y1)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x0, y0);
        builder.LineTo(x1, y0);
        builder.LineTo(x1, y1);
        builder.LineTo(x0, y1);
        builder.Close();
        return builder.ToPath();
    }

    /// Boxes, images, fills and a layer in turn, so every draw follows a pipeline switch: each
    /// still samples its own texture and keeps its own clip, and a frame that reuses the uploaded
    /// geometry draws the same picture.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void PipelineSwitchesKeepTheirTexturesAndAReusedFrameIsTheSame(ProbeBackend kind)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        OwnedImageData red = new OwnedImageData(1, 1, PixelFormat.RGBA8,
            new byte[] { 255, 0, 0, 255 }, ImageColorSpace.Srgb);
        OwnedImageData green = new OwnedImageData(1, 1, PixelFormat.RGBA8,
            new byte[] { 0, 255, 0, 255 }, ImageColorSpace.Srgb);

        void Record(VGContext context)
        {
            Color blue = ByteColor(0, 0, 255);
            context.DrawBox(new Rectangle(0, 0, 20, 20), default, blue);
            context.DrawImage(red, new Rectangle(30, 0, 20, 20));
            context.DrawBox(new Rectangle(60, 0, 20, 20), default, blue);
            context.DrawImage(red, new Rectangle(90, 0, 20, 20));
            context.DrawBox(new Rectangle(0, 30, 20, 20), default, blue);
            context.DrawImage(green, new Rectangle(30, 30, 20, 20));

            context.PushClipRect(new Rectangle(60, 30, 10, 20));
            context.DrawBox(new Rectangle(60, 30, 20, 20), default, blue);
            context.DrawImage(red, new Rectangle(60, 40, 20, 10));
            context.PopClip();

            context.PushLayer(1.0f);
            context.DrawBox(new Rectangle(90, 30, 20, 20), default, blue);
            context.PopLayer();
            context.DrawImage(green, new Rectangle(0, 60, 20, 20));
            context.FillRect(new Rectangle(30, 60, 20, 20), blue);
        }

        CapturedImage? fresh = VGSceneRenderer.RenderScene(fixture, Record);
        CapturedImage? reused = VGSceneRenderer.RenderScene(fixture, Record, reused: true);
        Assert.NotNull(fresh);
        Assert.NotNull(reused);

        Assert.True(Blue(fresh!, 10, 10), "a box");
        Assert.True(Red(fresh!, 40, 10), "an image after it");
        Assert.True(Blue(fresh!, 70, 10), "a box after the image");
        Assert.True(Red(fresh!, 100, 10), "the same image after the box");
        Assert.True(Green(fresh!, 40, 40), "another image after a box");
        Assert.True(Blue(fresh!, 65, 35), "a box under the clip");
        Assert.True(Red(fresh!, 65, 45), "an image under the clip");
        Assert.True(Dark(fresh!, 75, 40), "nothing past the clip");
        Assert.True(Blue(fresh!, 100, 40), "the layer, past the clip that was popped");
        Assert.True(Green(fresh!, 10, 70), "an image after the layer's composite");
        Assert.True(Blue(fresh!, 40, 70), "a fill after that image");

        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                Assert.True(fresh!.At(x, y).SequenceEqual(reused!.At(x, y)),
                    $"the reused frame differs at {x}, {y}");
            }
        }
    }

    /// One of everything the unified pipeline draws, over each other and under clips whose edges
    /// fall between pixels, with more textures than a draw has slots: RenderScene compares it with
    /// a pipeline each. Off the single texel a solid colour samples, so slots and texcoords show.
    [Theory]
    [InlineData(ProbeBackend.Vulkan, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.Vulkan, VGBlendSpace.Encoded, 4u)]
    [InlineData(ProbeBackend.WebGpu, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.WebGpu, VGBlendSpace.Encoded, 4u)]
    [InlineData(ProbeBackend.Dx12, VGBlendSpace.Linear, 1u)]
    [InlineData(ProbeBackend.Dx12, VGBlendSpace.Encoded, 4u)]
    public void AMixedSceneDrawsTheSameThroughOnePipeline(ProbeBackend kind, VGBlendSpace space,
        uint sampleCount)
    {
        using VGProbeFixture fixture = new VGProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(NotReady(kind));
            return;
        }

        OwnedImageData[] pictures = new OwnedImageData[6];
        for (int i = 0; i < pictures.Length; i++)
        {
            byte[] texels = new byte[4 * 4 * 4];
            for (int t = 0; t < texels.Length; t++)
            {
                texels[t] = ((t & 3) == 3) ? (byte)255 : (byte)(((t + 1) * (i + 3) * 37) & 255);
            }

            pictures[i] = new OwnedImageData(4, 4, PixelFormat.RGBA8, texels,
                ImageColorSpace.Srgb);
        }

        CapturedImage? image = VGSceneRenderer.RenderScene(fixture, context =>
        {
            for (int i = 0; i < 12; i++)
            {
                float x = ((i % 4) * 30) + 2.3f;
                float y = ((i / 4) * 40) + 3.7f;
                context.SetBlendMode((i == 7) ? VGBlendMode.Multiply : VGBlendMode.Normal);
                context.FillBoxShadow(new Rectangle(x + 2, y + 2, 20, 20), new CornerRadii(5.0f),
                    6.0f, new Color(0.2f, 0.4f, 0.9f, 0.8f));
                context.DrawBox(new Rectangle(x, y, 24, 24), new CornerRadii(i),
                    ByteColor(90, (byte)(i * 20), 160), new BorderWidths(1, 2, 3, 1),
                    ByteColor(240, 200, 40));
                context.PushClipRect(new Rectangle(x + 1.5f, y + 1.5f, 18.2f, 25.4f));
                context.DrawImage(pictures[i % 6], new Rectangle(x + 4, y + 4, 16, 16));
                context.DrawImagePremultiplied(pictures[(i + 3) % 6],
                    new Rectangle(x + 10, y + 12, 14, 14), new Rectangle(0, 0, 4, 4), 0.6f);
                context.FillCircle(new Float2(x + 8, y + 26), 7.0f, ByteColor(40, 220, 90));
                context.FillBoxShadow(new Rectangle(x - 3, y + 8, 12, 12), new CornerRadii(3.0f),
                    5.0f, new Color(0.0f, 0.0f, 0.0f, 0.9f), true);
                context.DrawBox(new Rectangle(x - 5, y + 14, 15, 30), new CornerRadii(6.0f),
                    ByteColor(20, 120, 200), new BorderWidths(2, 1, 1, 2),
                    ByteColor(250, 250, 250));
                if (i == 9)
                {
                    context.PushState();
                    context.Rotate(0.1f);
                    context.DrawBox(new Rectangle(x + 2, y - 4, 40, 14), new CornerRadii(4.0f),
                        ByteColor(200, 30, 90));
                    context.PopState();
                }

                context.PopClip();
                if (i == 5)
                {
                    context.PushLayer(0.5f);
                    context.DrawBox(new Rectangle(20, 20, 70, 60), new CornerRadii(9.0f),
                        ByteColor(250, 60, 60));
                    context.DrawImage(pictures[1], new Rectangle(30, 30, 30, 30));
                    context.PopLayer();
                }
            }
        }, sampleCount, space);
        Assert.NotNull(image);
    }

    private static string NotReady(ProbeBackend kind) =>
        $"no usable {kind} device, or no shader directory, on this machine";

    // The Beef declared these as LOCAL functions inside each case, closing over its image.
    // C# local functions cannot be shared between cases, so they are static helpers taking the
    // image: the same predicates, written once.
    private static bool Red(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[0] > 200) && (image.At(x, y)[2] < 60);

    private static bool Blue(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[2] > 200) && (image.At(x, y)[0] < 60);

    private static bool Green(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[1] > 200) && (image.At(x, y)[0] < 60);

    private static bool Dark(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[0] < 40) && (image.At(x, y)[1] < 40) && (image.At(x, y)[2] < 40);

    /// The pixel has the colour of the box's middle, within a rounding step.
    private static void AssertSameColour(CapturedImage image, uint x, uint y, string name)
    {
        for (int channel = 0; channel < 3; channel++)
        {
            int difference = image.At(x, y)[channel] - image.At(64, 64)[channel];
            Assert.True(System.Math.Abs(difference) <= 1,
                $"{name}: at {x}, {y} channel {channel} is {difference} from the middle's");
        }
    }

    // The BOX case uses tighter thresholds than the clip cases, which is deliberate: an
    // analytic box has no fringe to tolerate, so a halo of 12 would be a failure there and is
    // ordinary antialiasing in a stencil fill.
    private static bool BoxRed(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[0] > 200) && (image.At(x, y)[1] < 80);

    private static bool BoxBlue(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[2] > 200) && (image.At(x, y)[0] < 100);

    private static bool BoxGreen(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[1] > 180) && (image.At(x, y)[0] < 100);

    private static bool VeryDark(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[0] < 12) && (image.At(x, y)[1] < 12) && (image.At(x, y)[2] < 12);

    private static bool White(CapturedImage image, uint x, uint y) =>
        (image.At(x, y)[0] > 230) && (image.At(x, y)[1] > 230) && (image.At(x, y)[2] > 230);

    private struct BlendSpaceReadings
    {
        /// Half transparent black over white.
        public int HalfBlack;

        /// A black to white gradient's middle.
        public int GradientMid;

        public int[] Solid;
    }
}
