using Diligent.Core;
using Diligent.Imaging;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Baking gradient ramps, binding them, and the cache that keeps their identities stable.
public class VGGradientTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// A gradient bakes a ramp and binds it as the active texture, so the shader samples it per
    /// pixel rather than interpolating between corners.
    [Fact]
    public void AGradientBakesAndBindsARamp()
    {
        VGContext context = new VGContext();

        context.FillPath(Rect(0, 0, 100, 100), Linear(Color.Red, Color.Blue));

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Textures.Count); // the white one and the ramp

        ImageData ramp = batch.Textures[1];
        Assert.Equal(256u, ramp.Width); // one row of two hundred and fifty six steps
        Assert.Equal(1u, ramp.Height);

        // The GPU decodes it to linear on sample, matching the vertex colour path.
        Assert.Equal(ImageColorSpace.Srgb, ramp.ColorSpace);
    }

    /// A solid fill needs no ramp and stays on the white passthrough.
    [Fact]
    public void ASolidFillBakesNothing()
    {
        VGContext context = new VGContext();

        context.FillPath(Rect(0, 0, 100, 100), new VGSolidFill(Color.Red));

        VGBatch batch = context.GetBatch();
        Assert.Single(batch.Textures);
        Assert.Equal(0, batch.Commands[0].TextureIndex);
    }

    /// Identical ramps share ONE image, which is the stable identity the renderer's texture cache
    /// keys on. A per frame pool would hand a reallocated ramp a stale GPU texture.
    [Fact]
    public void IdenticalRampsShareOneImage()
    {
        VGContext context = new VGContext();
        Path path = Rect(0, 0, 100, 100);

        context.FillPath(path, Linear(Color.Red, Color.Blue));
        context.FillPath(path, Linear(Color.Red, Color.Blue));

        Assert.Equal(2, context.GetBatch().Textures.Count); // two fills, one ramp
    }

    /// And a different ramp is a different image.
    [Fact]
    public void ADifferentRampIsADifferentImage()
    {
        VGContext context = new VGContext();
        Path path = Rect(0, 0, 100, 100);

        context.FillPath(path, Linear(Color.Red, Color.Blue));
        context.FillPath(path, Linear(Color.Green, Color.Black));

        Assert.Equal(3, context.GetBatch().Textures.Count);
    }

    /// The identity survives a frame boundary, so the renderer's GPU texture stays valid.
    [Fact]
    public void ARampIdentityIsStableAcrossFrames()
    {
        VGContext context = new VGContext();
        Path path = Rect(0, 0, 100, 100);
        VGLinearGradientFill fill = Linear(Color.Red, Color.Blue);

        context.FillPath(path, fill);
        ImageData first = context.GetBatch().Textures[1];

        context.Clear();
        context.FillPath(path, fill);
        ImageData second = context.GetBatch().Textures[1];

        Assert.Same(first, second);
    }

    /// After a gradient, a later plain draw recovers rather than being left bound to the ramp and
    /// the gradient pipeline.
    [Fact]
    public void ALaterSolidDrawRecoversFromAGradient()
    {
        VGContext context = new VGContext();

        context.FillPath(Rect(0, 0, 100, 100), Linear(Color.Red, Color.Blue));
        context.FillRect(new Rectangle(200, 0, 10, 10), Color.Green);

        VGBatch batch = context.GetBatch();
        VGCommand last = batch.Commands[^1];
        Assert.Equal(0, last.TextureIndex); // back on the white passthrough
        Assert.Equal(VGDrawMode.Default, last.DrawMode);
    }

    /// Per pixel gradients are OFF by default, because a host whose renderer lacks those shaders
    /// would have no pipeline for those draw modes at all.
    [Fact]
    public void PerPixelGradientsAreOffByDefault()
    {
        VGContext context = new VGContext();
        Assert.False(context.PerPixelGradients);

        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(50, 50), 50);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        context.FillPath(Rect(0, 0, 100, 100), fill);

        VGBatch batch = context.GetBatch();
        Assert.Equal(VGDrawMode.Default, batch.Commands[0].DrawMode);
    }

    /// With them on, a radial gradient takes its own draw mode and the vertices carry gradient
    /// coordinates instead of colours.
    [Fact]
    public void ARadialGradientUpgradesWhenEnabled()
    {
        VGContext context = new VGContext();
        context.SetPerPixelGradients(true);
        context.SetPixelSnapEnabled(false);

        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(50, 50), 50);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        context.FillPath(Rect(0, 0, 100, 100), fill);

        VGBatch batch = context.GetBatch();
        Assert.Equal(VGDrawMode.GradientRadial, batch.Commands[0].DrawMode);
        foreach (VGVertex vertex in batch.Vertices)
        {
            Assert.Equal(Color.White, vertex.Color);
        }
    }

    [Fact]
    public void AConicGradientUpgradesWhenEnabled()
    {
        VGContext context = new VGContext();
        context.SetPerPixelGradients(true);

        VGConicGradientFill fill = new VGConicGradientFill(new Float2(50, 50));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        context.FillPath(Rect(0, 0, 100, 100), fill);
        Assert.Equal(VGDrawMode.GradientConic, context.GetBatch().Commands[0].DrawMode);
    }

    /// A LINEAR gradient stays on the default pipeline whatever the setting: its parameter is
    /// affine, so interpolating it is already exact.
    [Fact]
    public void ALinearGradientNeverNeedsItsOwnPipeline()
    {
        VGContext context = new VGContext();
        context.SetPerPixelGradients(true);

        context.FillPath(Rect(0, 0, 100, 100), Linear(Color.Red, Color.Blue));
        Assert.Equal(VGDrawMode.Default, context.GetBatch().Commands[0].DrawMode);
    }

    /// The fill's spread rides the command, because it is the ramp sampler's address mode and two
    /// fills sharing one ramp may still spread differently.
    [Fact]
    public void TheFillsSpreadRidesTheCommand()
    {
        VGContext context = new VGContext();

        VGLinearGradientFill fill = Linear(Color.Red, Color.Blue);
        fill.Spread = VGGradientSpread.Reflect;

        context.FillPath(Rect(0, 0, 100, 100), fill);
        Assert.Equal(VGGradientSpread.Reflect,
            context.GetBatch().Commands[0].GradientSpread);
    }

    /// Over budget the whole cache is dropped and the renderer is TOLD which identities died, so
    /// it can free the textures it built from them.
    [Fact]
    public void AnOverBudgetCacheIsAnnouncedThroughTheBatch()
    {
        VGContext context = new VGContext();
        Path path = Rect(0, 0, 100, 100);

        // Each fill is a distinct ramp, which is what an animated gradient colour looks like frame
        // to frame.
        for (int i = 0; i <= VGContext.MaxGradientLutCacheEntries; i++)
        {
            context.FillPath(path, Linear(new Color(i / 300.0f, 0, 0, 1), Color.Blue));
        }

        // The eviction happens on the frame boundary, not mid frame.
        Assert.Empty(context.GetBatch().EvictedTextures);

        context.Clear();
        VGBatch batch = context.GetBatch();
        Assert.NotEmpty(batch.EvictedTextures);
        Assert.True(batch.EvictedTextures.Count > VGContext.MaxGradientLutCacheEntries);
    }

    /// The announced identities are held one more frame, so they are not already dangling while
    /// the renderer's own frame is still in flight.
    [Fact]
    public void EvictedIdentitiesSurviveTheAnnouncingFrame()
    {
        VGContext context = new VGContext();
        Path path = Rect(0, 0, 100, 100);

        for (int i = 0; i <= VGContext.MaxGradientLutCacheEntries; i++)
        {
            context.FillPath(path, Linear(new Color(i / 300.0f, 0, 0, 1), Color.Blue));
        }

        context.Clear();
        ImageData announced = context.GetBatch().EvictedTextures[0];

        // Still readable this frame: the renderer has not consumed the list yet.
        Assert.Equal(256u, announced.Width);

        // And the NEXT clear is what finally lets them go.
        context.Clear();
        Assert.Empty(context.GetBatch().EvictedTextures);
    }

    /// A gradient through the STENCIL path binds its ramp the same way the tessellated one does,
    /// so a complex shape and a simple one are shaded identically.
    [Fact]
    public void AStencilCoverCarriesTheGradientToo()
    {
        VGContext context = new VGContext();
        context.SetStencilFills(true);
        context.SetPerPixelGradients(true);

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(100, 0);
        builder.LineTo(100, 100);
        builder.LineTo(0, 100);
        builder.Close();
        builder.MoveTo(25, 25);
        builder.LineTo(25, 75);
        builder.LineTo(75, 75);
        builder.LineTo(75, 25);
        builder.Close();

        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(50, 50), 50);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        context.FillPath(builder.ToPath(), fill, FillRule.EvenOdd);

        VGBatch batch = context.GetBatch();
        bool sawGradientCover = false;
        foreach (VGCommand command in batch.Commands)
        {
            if ((command.FillPhase == VGFillPhase.StencilCover)
                && (command.DrawMode == VGDrawMode.GradientRadial))
            {
                sawGradientCover = true;
            }
        }

        Assert.True(sawGradientCover, "the cover quad carries the gradient");
    }

    /// Opacity reaches a gradient's vertices too, which the solid path gets through the colour it
    /// was handed.
    [Fact]
    public void OpacityReachesAGradientsVertices()
    {
        VGContext context = new VGContext();
        context.SetPixelSnapEnabled(false);
        context.PushOpacity(0.5f);

        context.FillPath(Rect(0, 0, 100, 100), Linear(Color.Red, Color.Blue));

        VGBatch batch = context.GetBatch();
        bool sawFaded = false;
        foreach (VGVertex vertex in batch.Vertices)
        {
            if (Near(vertex.Color.A, 0.5f))
            {
                sawFaded = true;
            }
        }

        Assert.True(sawFaded);
    }

    private static Path Rect(float x, float y, float w, float h)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x, y);
        builder.LineTo(x + w, y);
        builder.LineTo(x + w, y + h);
        builder.LineTo(x, y + h);
        builder.Close();
        return builder.ToPath();
    }

    private static VGLinearGradientFill Linear(Color from, Color to)
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(100, 0));
        fill.AddStop(0.0f, from);
        fill.AddStop(1.0f, to);
        return fill;
    }
}
