using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Offscreen layers (VGContext.PushLayer): a group drawn into a target of its own and composited
/// once, so it fades as one.
///
/// The logging case installs the global logger, so these run one at a time rather than beside
/// another class that does the same.
[Collection("GlobalLogger")]
public class VGLayerTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    /// A layer's draws go into it, and its composite, with the opacity applied once, into what is
    /// under it.
    [Fact]
    public void ALayersDrawsGoIntoItAndItsCompositeIntoWhatIsUnderIt()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        Path corner = Square(0, 0, 5, 5);

        context.FillPath(corner, Color.White, FillRule.NonZero, false); // before: the target
        context.PushLayer(0.5f);
        context.FillPath(Square(10, 10, 30, 30), Color.Red, FillRule.NonZero, false);
        context.FillPath(Square(20, 20, 40, 40), Color.Blue, FillRule.NonZero, false);
        context.PopLayer();
        context.FillPath(corner, Color.White, FillRule.NonZero, false); // after: the target

        VGBatch batch = context.GetBatch();
        Assert.Single(batch.Layers);
        VGLayer layer = batch.Layers[0];
        Assert.Equal(-1, layer.Parent);
        Assert.True(Near(layer.Opacity, 0.5f));

        // The content's bounds, on whole pixels with a pixel of margin.
        Assert.True(Near(layer.Bounds.X, 9.0f));
        Assert.True(Near(layer.Bounds.Width, 32.0f));
        Assert.Equal(4, batch.Commands.Count);
        Assert.Equal(-1, batch.Commands[0].Layer);
        Assert.Equal(0, batch.Commands[1].Layer);
        Assert.Equal(VGDrawMode.Layer, batch.Commands[2].DrawMode);
        Assert.Equal(-1, batch.Commands[2].Layer);
        Assert.Equal(0, batch.Commands[2].CompositeLayer);
        Assert.True(Near(FirstAlpha(batch, batch.Commands[2]), 0.5f),
            "the opacity, applied once, at the composite");
        Assert.Equal(-1, batch.Commands[3].Layer);
    }

    /// A layer keeps its colour filter for the renderer, which runs it before the composite; a
    /// plain layer's is the identity.
    [Fact]
    public void ALayerKeepsItsColourFilterForTheRenderer()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        Path square = Square(10, 10, 30, 30);
        VGColorMatrix grey = VGColorMatrix.Grayscale(1.0f);
        context.PushLayer(1.0f, VGBlendMode.Normal, 0.0f, grey);
        context.FillPath(square, Color.Red, FillRule.NonZero, false);
        context.PopLayer();
        context.PushLayer(1.0f);
        context.FillPath(square, Color.Red, FillRule.NonZero, false);
        context.PopLayer();

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Layers.Count);
        Assert.Equal(grey, batch.Layers[0].Color);
        Assert.True(batch.Layers[1].Color.IsIdentity);
    }

    /// A layer's drop shadow composites under it, moved by its offset, at the layer's opacity
    /// times its alpha, and the bounds carry three of its sigmas.
    [Fact]
    public void ALayersDropShadowCompositesUnderItMovedWithItsBlurInTheBounds()
    {
        VGDropShadow shadow = new VGDropShadow
        {
            Offset = new Float2(4.0f, 6.0f),
            Blur = 2.0f,
            Color = new Color(0.0f, 0.0f, 0.0f, 0.5f),
        };
        VGContext context = new VGContext();
        context.SetLayers(true);
        context.PushLayer(0.8f, VGBlendMode.Normal, 0.0f, null, shadow);
        context.FillPath(Square(10, 10, 30, 30), Color.Red, FillRule.NonZero, false);
        context.PopLayer();
        VGContext plain = new VGContext();
        plain.SetLayers(true);
        plain.PushLayer(0.8f);
        plain.FillPath(Square(10, 10, 30, 30), Color.Red, FillRule.NonZero, false);
        plain.PopLayer();

        VGBatch batch = context.GetBatch();
        Assert.Single(batch.Layers);
        Assert.Equal(shadow, batch.Layers[0].Shadow);
        Assert.True(Near(batch.Layers[0].Bounds.X, plain.GetBatch().Layers[0].Bounds.X - 6.0f));
        Assert.Equal(3, batch.Commands.Count); // the square, the shadow, the layer
        VGCommand under = batch.Commands[1];
        VGCommand over = batch.Commands[2];
        Assert.True(under.Shadow);
        Assert.False(over.Shadow);
        Assert.Equal(0, under.CompositeLayer);
        Assert.Equal(0, over.CompositeLayer);
        VGVertex First(VGCommand command) => batch.Vertices[(int)batch.Indices[command.StartIndex]];
        Assert.True(Near(First(under).Position.X, First(over).Position.X + 4.0f));
        Assert.True(Near(First(under).Position.Y, First(over).Position.Y + 6.0f));
        Assert.True(Near(First(under).Color.A, 0.4f)); // the layer's opacity times the shadow's alpha
        Assert.True(Near(First(over).Color.A, 0.8f));
    }

    [Fact]
    public void InsideALayerNoClipOrOpacityAppliesAroundItTheyApplyToItsComposite()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        context.SetStencilFills(true);

        context.PushClipPath(Square(0, 0, 50, 50));
        context.PushOpacity(0.5f);
        context.PushLayer(0.8f);
        context.FillPath(Square(10, 10, 20, 20), Color.Red, FillRule.NonZero, false);
        context.PopLayer();
        context.PopOpacity();
        context.PopClipPath();

        VGBatch batch = context.GetBatch();
        VGCommand? inside = null;
        VGCommand? composite = null;
        foreach (VGCommand command in batch.Commands)
        {
            if (command.Layer == 0)
            {
                inside = command;
            }

            if (command.CompositeLayer == 0)
            {
                composite = command;
            }
        }

        Assert.NotNull(inside);
        Assert.NotNull(composite);
        Assert.Equal(VGClipMode.None, inside.Value.ClipMode);
        Assert.True(Near(FirstAlpha(batch, inside.Value), 1.0f));
        Assert.Equal(VGClipMode.Stencil, composite.Value.ClipMode);
        Assert.True(Near(FirstAlpha(batch, composite.Value), 0.4f),
            "0.8 of the layer, times the 0.5 around it");
    }

    /// A layer inside a layer composites into it, and an empty layer has no bounds and no
    /// composite.
    [Fact]
    public void ALayerInsideALayerCompositesIntoIt()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);

        context.PushLayer(0.5f);
        context.FillPath(Square(0, 0, 10, 10), Color.Red, FillRule.NonZero, false);
        context.PushLayer(0.5f);
        context.FillPath(Square(40, 40, 50, 50), Color.Blue, FillRule.NonZero, false);
        context.PopLayer();
        context.PopLayer();
        context.PushLayer(1.0f);
        context.PopLayer(); // empty: no bounds, no composite

        VGBatch batch = context.GetBatch();
        Assert.Equal(3, batch.Layers.Count);
        Assert.Equal(0, batch.Layers[1].Parent);
        Assert.True(Near(batch.Layers[0].Bounds.Width, 53.0f),
            "its fill (0..10) and the inner composite (39..51), padded");
        Assert.True(Near(batch.Layers[2].Bounds.Width, 0.0f));

        int composites = 0;
        foreach (VGCommand command in batch.Commands)
        {
            if (command.CompositeLayer == 1)
            {
                Assert.Equal(0, command.Layer);
                composites++;
            }

            if (command.CompositeLayer == 0)
            {
                Assert.Equal(-1, command.Layer);
                composites++;
            }

            Assert.NotEqual(2, command.CompositeLayer);
        }

        Assert.Equal(2, composites);
    }

    /// Without layers (the host never said its renderer draws them), a layer is an opacity push.
    [Fact]
    public void WithoutLayersALayerIsAnOpacityPush()
    {
        VGContext context = new VGContext();

        context.PushOpacity(0.5f);
        context.PushLayer(0.5f);
        context.FillPath(Square(10, 10, 30, 30), Color.Red, FillRule.NonZero, false);
        context.PopLayer();
        context.FillPath(Square(40, 40, 50, 50), Color.Red, FillRule.NonZero, false);
        context.PopOpacity();

        VGBatch batch = context.GetBatch();
        Assert.Empty(batch.Layers);
        Assert.Single(batch.Commands); // no layer, no composite: one run of fills
        Assert.Equal(-1, batch.Commands[0].Layer);
        Assert.True(Near(batch.Vertices[(int)batch.Indices[0]].Color.A, 0.25f));
        Assert.True(Near(batch.Vertices[^1].Color.A, 0.5f), "the layer's opacity popped");
    }

    /// A blurred layer carries its sigma, clamped to the widest, and three sigmas of margin past
    /// its content's bounds.
    [Fact]
    public void ABlurredLayerCarriesItsSigmaAndThreeSigmasOfMargin()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        Path fill = Square(10, 10, 30, 30);
        context.PushLayer(1.0f, VGBlendMode.Normal, 4.0f);
        context.FillPath(fill, Color.Red, FillRule.NonZero, false);
        context.PopLayer();
        context.PushLayer(1.0f, VGBlendMode.Normal, 500.0f); // past the widest
        context.FillPath(fill, Color.Red, FillRule.NonZero, false);
        context.PopLayer();

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Layers.Count);
        Assert.True(Near(batch.Layers[0].Blur, 4.0f));
        Assert.True(Near(batch.Layers[0].Bounds.X, 9.0f - 12.0f),
            "the pixel margin, then three sigmas");
        Assert.True(Near(batch.Layers[0].Bounds.Width, 22.0f + 24.0f));
        Assert.True(Near(batch.Layers[1].Blur, VGContext.MaxLayerBlur));
    }

    /// A backdrop blur moves what was drawn into a layer, the layers composited before it with it,
    /// composites that layer unclipped as drawn, and shows its blurred copy in the shape; what is
    /// drawn after it stays in the target.
    [Fact]
    public void ABackdropBlurMovesWhatWasDrawnIntoALayerAndShowsItsBlurredCopy()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);

        context.FillPath(Square(0, 0, 40, 40), Color.Red, FillRule.NonZero, false);

        // Drawn before the backdrop: becomes a child of the moved layer.
        context.PushLayer(0.5f);
        context.FillPath(Square(50, 0, 60, 10), Color.Green, FillRule.NonZero, false);
        context.PopLayer();
        context.DrawBackdropBlur(new Rectangle(10, 10, 20, 20), new CornerRadii(4.0f), 3.0f);

        // After: the target.
        context.FillPath(Square(0, 50, 10, 60), Color.Blue, FillRule.NonZero, false);

        VGBatch batch = context.GetBatch();
        Assert.Equal(2, batch.Layers.Count);
        VGLayer behind = batch.Layers[1];
        Assert.Equal(-1, behind.Parent);
        Assert.True(Near(behind.BackdropBlur, 3.0f));
        Assert.True(Near(behind.Opacity, 1.0f));
        Assert.Equal(1, batch.Layers[0].Parent);
        Assert.Equal(1, batch.Commands[0].Layer); // the red fill moved

        int composites = 0;
        int backdrops = 0;
        foreach (VGCommand command in batch.Commands)
        {
            if ((command.CompositeLayer == 1) && !command.Backdrop)
            {
                Assert.Equal(-1, command.Layer);
                Assert.Equal(VGClipMode.None, command.ClipMode);
                composites++;
            }

            if (command.Backdrop)
            {
                Assert.Equal(VGDrawMode.Layer, command.DrawMode);
                Assert.Equal(1, command.CompositeLayer);
                Assert.Equal(-1, command.Layer);
                backdrops++;
            }
        }

        Assert.Equal(1, composites);
        Assert.True(backdrops >= 1);
        Assert.Equal(-1, batch.Commands[^1].Layer);
        Assert.NotEqual(VGDrawMode.Layer, batch.Commands[^1].DrawMode);
    }

    /// No backdrop blur without layers, or inside a clip path.
    [Fact]
    public void NoBackdropBlurWithoutLayersOrInsideAClipPath()
    {
        {
            VGContext context = new VGContext();
            context.FillPath(Square(0, 0, 40, 40), Color.Red, FillRule.NonZero, false);
            context.DrawBackdropBlur(new Rectangle(10, 10, 20, 20), new CornerRadii(4.0f),
                3.0f);
            Assert.Empty(context.GetBatch().Layers);
            Assert.Single(context.GetBatch().Commands);
        }

        {
            VGContext context = new VGContext();
            context.SetLayers(true);
            context.SetStencilFills(true);
            context.FillPath(Square(0, 0, 40, 40), Color.Red, FillRule.NonZero, false);
            context.PushClipPath(Square(0, 0, 30, 30));
            context.DrawBackdropBlur(new Rectangle(10, 10, 20, 20), new CornerRadii(4.0f),
                3.0f);
            context.PopClipPath();
            Assert.Empty(context.GetBatch().Layers);
        }
    }

    /// Past MaxLayers in a batch a layer is an opacity push, so a long list of faded rows still
    /// draws, each row fading on its own.
    [Fact]
    public void PastMaxLayersALayerIsAnOpacityPush()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        Path fill = Square(0, 0, 10, 10);
        for (int i = 0; i < VGContext.MaxLayers + 2; i++)
        {
            context.PushLayer(0.5f);
            context.FillPath(fill, Color.Red, FillRule.NonZero, false);
            context.PopLayer();
        }

        VGBatch batch = context.GetBatch();
        Assert.Equal(VGContext.MaxLayers, batch.Layers.Count);
        Assert.Equal(-1, batch.Commands[^1].Layer);
        Assert.True(Near(batch.Vertices[^1].Color.A, 0.5f), "faded on its own");
    }

    /// Past MaxLayers the fallback is logged, once: a layer there silently lost its blend, blur
    /// and filters.
    [Fact]
    public void PastMaxLayersTheFallbackIsLoggedOnce()
    {
        RingLogger ring = new RingLogger(32, LogLevel.Warning, "Ring");
        ILogger? previous = GlobalLogger.Detach();
        GlobalLogger.Init(ring);

        VGContext context = new VGContext();
        try
        {
            context.SetLayers(true);
            Path fill = Square(0, 0, 5, 5);
            for (int i = 0; i < VGContext.MaxLayers + 3; i++)
            {
                context.PushLayer(0.5f);
                context.FillPath(fill, Color.Red, FillRule.NonZero, false);
                context.PopLayer();
            }
        }
        finally
        {
            // The ring is the test's, so it is detached rather than disposed with the install.
            _ = GlobalLogger.Detach();
            if (previous is not null)
            {
                GlobalLogger.Init(previous);
            }
        }

        Assert.Equal(VGContext.MaxLayers, context.GetBatch().Layers.Count);

        int said = 0;
        for (int i = 0; i < ring.Count; i++)
        {
            if (ring.GetMessage(i).Contains("VG: layers full", StringComparison.Ordinal))
            {
                said++;
            }
        }

        Assert.Equal(1, said);
    }

    /// A layer left open when the context is cleared goes with it, and the next frame starts on
    /// the target again.
    [Fact]
    public void ClearingWithALayerOpenStartsAgainOnTheTarget()
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        context.PushLayer(0.5f);
        context.Clear();

        context.FillPath(Square(0, 0, 10, 10), Color.Red, FillRule.NonZero, false);
        VGBatch batch = context.GetBatch();
        Assert.Empty(batch.Layers);
        Assert.Equal(-1, batch.Commands[0].Layer);
    }

    private static float FirstAlpha(VGBatch batch, VGCommand command) =>
        batch.Vertices[(int)batch.Indices[command.StartIndex]].Color.A;

    private static Path Square(float x0, float y0, float x1, float y1)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x0, y0);
        builder.LineTo(x1, y0);
        builder.LineTo(x1, y1);
        builder.LineTo(x0, y1);
        builder.Close();
        return builder.ToPath();
    }
}
