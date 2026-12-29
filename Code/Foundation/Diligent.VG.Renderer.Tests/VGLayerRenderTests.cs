using Diligent.Core;
using Diligent.Imaging;
using Diligent.RHI;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// Offscreen layers through the renderer: each drawn into a target of its own by RenderLayers,
/// then composited into what holds it.
public class VGLayerRenderTests
{
    /// With the composite shader the two layers on the canvas are drawn (each its own fill, the
    /// outer one also the inner one's composite), and the target gets the white fill and the outer
    /// composite, the off canvas layer's composite skipped. Without it no layer is drawn and every
    /// composite is skipped, never drawn by the default shader, which would multiply the
    /// premultiplied colour again.
    [Fact]
    public void LayersDrawIntoTargetsOfTheirOwnThenCompositeIntoWhatHoldsThem()
    {
        using RendererFixture fixture = new RendererFixture(false, true);
        VGContext context = new VGContext();
        Record(context);
        VGBatch batch = context.GetBatch();
        Assert.Equal(3, batch.Layers.Count);

        Run(fixture, fixture.LayerFragmentShader, batch, out VGRenderStats layers,
            out VGRenderStats onTarget);
        Assert.Equal(2, layers.Layers);
        Assert.Equal(3, layers.Drawn);
        Assert.Equal(0, layers.Skipped);
        Assert.Equal(2, onTarget.Drawn);
        Assert.Equal(1, onTarget.Skipped);

        Run(fixture, ShaderModuleHandle.Invalid, batch, out layers, out onTarget);
        Assert.Equal(0, layers.Layers);
        Assert.Equal(1, onTarget.Drawn);
        Assert.Equal(2, onTarget.Skipped);
    }

    /// A blurred layer runs two blur passes, across then down, after its content and before its
    /// composite; without the blur shaders, none, and the layer composites sharp.
    [Fact]
    public void ABlurredLayerRunsTwoBlurPassesOrNoneWithoutTheShader()
    {
        using RendererFixture fixture = new RendererFixture(false, true);
        Assert.Equal(3ul,
            LayerPasses(fixture, fixture.BlurVertexShader, fixture.BlurFragmentShader));
        Assert.Equal(1ul,
            LayerPasses(fixture, ShaderModuleHandle.Invalid, ShaderModuleHandle.Invalid));
    }

    /// A colour filtered layer runs one colour pass, after its blur; the identity costs nothing,
    /// and without the shader the layer draws unfiltered.
    [Fact]
    public void AColourFilteredLayerRunsOneColourPassAfterItsBlurOrNoneWithoutTheShader()
    {
        using RendererFixture fixture = new RendererFixture(false, true);
        VGColorMatrix grey = VGColorMatrix.Grayscale(1.0f);
        Assert.Equal(2ul, LayerPasses(fixture, fixture.BlurVertexShader, fixture.BlurFragmentShader,
            0.0f, grey, fixture.ColorFragmentShader)); // the content, the colour
        Assert.Equal(4ul, LayerPasses(fixture, fixture.BlurVertexShader, fixture.BlurFragmentShader,
            3.0f, grey, fixture.ColorFragmentShader)); // the content, across, down, the colour
        Assert.Equal(1ul, LayerPasses(fixture, fixture.BlurVertexShader, fixture.BlurFragmentShader,
            0.0f, VGColorMatrix.Identity, fixture.ColorFragmentShader));
        Assert.Equal(1ul, LayerPasses(fixture, fixture.BlurVertexShader, fixture.BlurFragmentShader,
            0.0f, grey, ShaderModuleHandle.Invalid));
    }

    /// A drop shadow is tinted in a colour pass, then blurred when it blurs, from the layer
    /// after its filter.
    [Fact]
    public void ADropShadowIsTintedInAColourPassAndBlurredWhenItBlurs()
    {
        using RendererFixture fixture = new RendererFixture(false, true);
        static VGDropShadow Shadow(float blur) => new VGDropShadow
        {
            Offset = new Float2(3.0f, 3.0f),
            Blur = blur,
            Color = Color.Black,
        };
        ShaderModuleHandle vs = fixture.BlurVertexShader;
        ShaderModuleHandle fs = fixture.BlurFragmentShader;
        ShaderModuleHandle color = fixture.ColorFragmentShader;
        Assert.Equal(2ul, LayerPasses(fixture, vs, fs, 0.0f, null, color, Shadow(0.0f))); // the content, the tint
        Assert.Equal(4ul, LayerPasses(fixture, vs, fs, 0.0f, null, color, Shadow(2.0f))); // and across, down
        Assert.Equal(5ul, LayerPasses(fixture, vs, fs, 0.0f, VGColorMatrix.Grayscale(1.0f), color,
            Shadow(2.0f))); // the filter before the shadow
    }

    /// A premultiplied image draws through the composite shader with its own texture, no layer
    /// target asked for; without the shader it is skipped, never premultiplied again by the
    /// default one.
    [Fact]
    public void APremultipliedImageDrawsThroughTheCompositeShaderWithItsOwnTextureOrNotAtAll()
    {
        using RendererFixture fixture = new RendererFixture(false, true);
        OwnedImageData picture = new OwnedImageData(2, 2, PixelFormat.RGBA8, new byte[16],
            ImageColorSpace.Linear);
        VGContext context = new VGContext();
        context.FillRect(new Rectangle(0, 0, 8, 8), Color.White);
        context.DrawImagePremultiplied(picture, new Rectangle(10, 10, 20, 20),
            new Rectangle(0, 0, 2, 2));
        VGBatch batch = context.GetBatch();

        VGRenderStats with = DrawPremultiplied(fixture, fixture.LayerFragmentShader, batch);
        Assert.Equal(2, with.Drawn); // the fill and the picture
        Assert.Equal(0, with.Skipped);

        VGRenderStats without = DrawPremultiplied(fixture, ShaderModuleHandle.Invalid, batch);
        Assert.Equal(1, without.Drawn);
        Assert.Equal(1, without.Skipped);
    }

    /// The batch: a fill on the target, a half layer holding a fill and a nested Screen layer,
    /// and a layer wholly off the canvas.
    private static void Record(VGContext context)
    {
        context.SetLayers(true);
        context.FillRect(new Rectangle(0, 0, 8, 8), Color.White); // into the target
        context.PushLayer(0.5f);
        context.FillRect(new Rectangle(10, 10, 20, 20), Color.Red);
        context.PushLayer(0.5f, VGBlendMode.Screen); // nested, with a blend of its own
        context.FillRect(new Rectangle(20, 20, 20, 20), Color.Blue);
        context.PopLayer();
        context.PopLayer();

        // Wholly off the canvas: never drawn, its composite skipped.
        context.PushLayer(0.5f);
        context.FillRect(new Rectangle(200, 200, 10, 10), Color.Red);
        context.PopLayer();
    }

    /// Three frames over two slots, so the slots' targets are reused; returns the last frame's
    /// layer stats and the target's.
    private static void Run(RendererFixture fixture, ShaderModuleHandle layerShader,
        VGBatch batch, out VGRenderStats layers, out VGRenderStats onTarget)
    {
        layers = new VGRenderStats();
        onTarget = new VGRenderStats();

        VGTargetConfig config = new VGTargetConfig
        {
            // Layer targets resolve their own multisampled draws, and carry a stencil.
            SampleCount = 4,
            DepthStencilFormat = VGRenderer.PickStencilCapableFormat(fixture.Device, 4),
        };

        using VGRenderer renderer = new VGRenderer();
        Assert.True(renderer.Initialize(fixture.Device, fixture.VertexShader,
            fixture.FragmentShader, TextureFormat.BGRA8UnormSrgb, 2, default, default, default,
            config, default, default, default, layerShader).IsOk);

        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        for (int frame = 0; frame < 3; frame++)
        {
            int slot = frame % 2;
            renderer.BeginFrame(slot);
            VGRenderSlice slice = renderer.Prepare(batch, slot, 64, 64);
            Assert.True(slice.IsValid);
            Assert.Equal(3, slice.LayerCount);

            ICommandEncoder? encoder = pool.CreateEncoder().Value;
            renderer.RenderLayers(encoder, slot, slice);
            IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
            renderer.Render(pass, 64, 64, slot, slice);
            pass.End();
            pool.DestroyEncoder(ref encoder);
            layers = renderer.LastLayerStats;
            onTarget = renderer.LastRenderStats;
        }

        fixture.Device.DestroyCommandPool(ref pool);
    }

    /// The render passes one RenderLayers records for a single layer blurred by `blur` (a sigma of
    /// 3 unless told) and filtered by `color`.
    private static ulong LayerPasses(RendererFixture fixture, ShaderModuleHandle blurVertex,
        ShaderModuleHandle blurFragment, float blur = 3.0f, VGColorMatrix? color = null,
        ShaderModuleHandle colorFragment = default, VGDropShadow shadow = default)
    {
        VGContext context = new VGContext();
        context.SetLayers(true);
        context.PushLayer(1.0f, VGBlendMode.Normal, blur, color, shadow);
        context.FillRect(new Rectangle(20, 20, 16, 16), Color.White);
        context.PopLayer();
        VGBatch batch = context.GetBatch();

        VGTargetConfig config = new VGTargetConfig
        {
            // The content resolves; the blur passes run single sampled.
            SampleCount = 4,
            DepthStencilFormat = VGRenderer.PickStencilCapableFormat(fixture.Device, 4),
        };

        using VGRenderer renderer = new VGRenderer();
        Assert.True(renderer.Initialize(fixture.Device, fixture.VertexShader,
            fixture.FragmentShader, TextureFormat.BGRA8UnormSrgb, 1, default, default, default,
            config, default, default, default, fixture.LayerFragmentShader, blurVertex,
            blurFragment, colorFragment).IsOk);

        renderer.BeginFrame(0);
        VGRenderSlice slice = renderer.Prepare(batch, 0, 64, 64);
        Assert.True(slice.IsValid);

        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        ulong before = fixture.Device.Counters().RenderPasses;
        renderer.RenderLayers(encoder, 0, slice);
        Assert.Equal(1, renderer.LastLayerStats.Layers);
        ulong passes = fixture.Device.Counters().RenderPasses - before;

        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);
        return passes;
    }

    /// What one frame draws on the target for a fill and a premultiplied image, with or without
    /// the composite shader.
    private static VGRenderStats DrawPremultiplied(RendererFixture fixture,
        ShaderModuleHandle layerShader, VGBatch batch)
    {
        using VGRenderer renderer = new VGRenderer();
        Assert.True(renderer.Initialize(fixture.Device, fixture.VertexShader,
            fixture.FragmentShader, TextureFormat.BGRA8UnormSrgb, 2, default, default, default,
            null, default, default, default, layerShader).IsOk);

        renderer.BeginFrame(0);
        VGRenderSlice slice = renderer.Prepare(batch, 0, 64, 64);
        Assert.True(slice.IsValid);
        Assert.Equal(0, slice.LayerCount);

        ICommandPool? pool = fixture.Device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        renderer.RenderLayers(encoder, 0, slice);
        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        renderer.Render(pass, 64, 64, 0, slice);
        pass.End();
        VGRenderStats stats = renderer.LastRenderStats;

        pool.DestroyEncoder(ref encoder);
        fixture.Device.DestroyCommandPool(ref pool);
        return stats;
    }
}
