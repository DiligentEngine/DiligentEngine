using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;

// Both namespaces declare a ShaderStage, and GetVariant takes the shader
// system's. The alias says which rather than spelling it at ten call sites.
using ShaderStage = Diligent.Shaders.ShaderStage;
using Diligent.VG.Renderer;
using Xunit;

namespace Diligent.VG.Backend.Tests;

/// Renders one recorded vector scene and reads the pixels back.
///
/// Single sampled with a STENCIL attachment, which is what the stencil then cover fills need;
/// above one sample it renders into a multisampled target that resolves into the readback
/// texture, the same arrangement the canvas and window hosts use. An Encoded scene draws into
/// the sRGB target through its UNORM view, as a host does for an Encoded canvas; the readback is
/// the target's bytes either way.
internal static class VGSceneRenderer
{
    public const uint Size = 128;

    /// How far apart the two pipelines' channels may be: a box's colours are decoded by the CPU in
    /// one and the GPU in the other, which may round apart.
    private const int Tolerance = 1;

    private const TextureFormat TargetFormat = TextureFormat.RGBA8UnormSrgb;

    private const TextureFormat DepthStencilFormat = TextureFormat.Depth24PlusStencil8;

    public static Color ByteColor(byte r, byte g, byte b) =>
        Diligent.Core.Math.ToColor(new Color32(r, g, b, 255));

    /// Null when the fixture has no shaders for the vector path, or when any step of the
    /// device work fails: a caller asserts the image is there, so a null is a skip rather than
    /// a wrong answer. `reused` prepares the scene twice, so the frame drawn is one that found its
    /// geometry already uploaded.
    ///
    /// Every scene is drawn twice, by a pipeline per draw mode and by the unified one, and the two
    /// pictures must agree: what comes back is the unified one's.
    public static CapturedImage? RenderScene(VGProbeFixture fixture, Action<VGContext> record,
        uint sampleCount = 1, VGBlendSpace blendSpace = VGBlendSpace.Linear,
        bool reused = false)
    {
        CapturedImage? separate = RenderScene(fixture, record, sampleCount, blendSpace, reused,
            false, out VGRenderStats separateStats);
        CapturedImage? unified = RenderScene(fixture, record, sampleCount, blendSpace, reused,
            true, out VGRenderStats unifiedStats);
        if ((separate == null) || (unified == null))
        {
            return null;
        }

        Assert.True(unifiedStats.Drawn <= separateStats.Drawn, "the unified pipeline adds a draw");
        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                for (int channel = 0; channel < 4; channel++)
                {
                    int apart = separate.At(x, y)[channel] - unified.At(x, y)[channel];
                    Assert.True(int.Abs(apart) <= Tolerance,
                        $"the unified pipeline is {apart} apart at {x}, {y}, channel {channel}");
                }
            }
        }

        return unified;
    }

    private static CapturedImage? RenderScene(VGProbeFixture fixture, Action<VGContext> record,
        uint sampleCount, VGBlendSpace blendSpace, bool reused, bool unified,
        out VGRenderStats stats)
    {
        stats = new VGRenderStats();
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(record);

        IDevice? device = fixture.Device;
        ShaderSystemHost? shaders = fixture.Host;
        if ((device == null) || (shaders == null))
        {
            return null;
        }

        bool encoded = blendSpace == VGBlendSpace.Encoded;
        TextureFormat drawFormat = encoded ? TextureFormat.RGBA8Unorm : TargetFormat;

        ShaderModuleHandle vertex = shaders.GetVariant("vg", ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle fragment = shaders.GetVariant("vg", ShaderStage.Fragment,
            ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return null;
        }

        ShaderModuleHandle distanceField = shaders.GetVariant("vg_df", ShaderStage.Fragment,
            ShaderFlags.None);
        ShaderModuleHandle gradRadial = shaders.GetVariant("vg_grad_radial",
            ShaderStage.Fragment, ShaderFlags.None);
        ShaderModuleHandle gradConic = shaders.GetVariant("vg_grad_conic",
            ShaderStage.Fragment, ShaderFlags.None);
        ShaderModuleHandle boxVertex = shaders.GetVariant("vg_box", ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle boxFragment = shaders.GetVariant("vg_box", ShaderStage.Fragment,
            ShaderFlags.None);
        ShaderModuleHandle layerFragment = shaders.GetVariant("vg_layer",
            ShaderStage.Fragment, ShaderFlags.None);
        ShaderModuleHandle blurVertex = shaders.GetVariant("vg_blur", ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle blurFragment = shaders.GetVariant("vg_blur", ShaderStage.Fragment,
            ShaderFlags.None);
        ShaderModuleHandle shadowFragment = shaders.GetVariant("vg_shadow",
            ShaderStage.Fragment, ShaderFlags.None);

        ShaderModuleHandle unifiedVertex = shaders.GetVariant("vg_unified", ShaderStage.Vertex,
            ShaderFlags.None);
        ShaderModuleHandle unifiedFragment = shaders.GetVariant("vg_unified",
            ShaderStage.Fragment, ShaderFlags.None);
        Assert.True(unifiedVertex.IsValid && unifiedFragment.IsValid, "no unified shaders");

        // Else boxes would quietly tessellate, layers be opacity pushes and blurred layers
        // stay sharp, and their probes prove nothing.
        if (!boxVertex.IsValid || !boxFragment.IsValid || !layerFragment.IsValid
            || !blurVertex.IsValid || !blurFragment.IsValid || !shadowFragment.IsValid)
        {
            return null;
        }

        VGTargetConfig targetConfig = new VGTargetConfig
        {
            SampleCount = sampleCount,
            DepthStencilFormat = DepthStencilFormat,
            BlendSpace = blendSpace,
        };

        using VGRenderer renderer = new VGRenderer();
        if (renderer.Initialize(device, vertex, fragment, drawFormat, 2, distanceField,
            gradRadial, gradConic, targetConfig, shadowFragment, boxVertex, boxFragment,
            layerFragment, blurVertex, blurFragment,
            unified ? unifiedVertex : ShaderModuleHandle.Invalid,
            unified ? unifiedFragment : ShaderModuleHandle.Invalid).IsError)
        {
            return null;
        }

        TextureDesc colorDesc = TextureDesc.RenderTarget(TargetFormat, Size, Size);
        colorDesc.Usage |= TextureUsage.CopySrc;
        colorDesc.AlternateViewFormat = encoded ? TextureFormat.RGBA8Unorm
            : TextureFormat.Undefined;

        if (!device.CreateTexture(colorDesc).TryGetValue(out TextureHandle target))
        {
            return null;
        }

        TextureViewHandle targetView = TextureViewHandle.Invalid;
        TextureHandle msaa = TextureHandle.Invalid;
        TextureViewHandle msaaView = TextureViewHandle.Invalid;
        TextureHandle depthStencil = TextureHandle.Invalid;
        TextureViewHandle depthStencilView = TextureViewHandle.Invalid;
        ICommandPool? pool = null;
        IFence? fence = null;

        try
        {
            TextureViewDesc targetViewDesc = new TextureViewDesc
            {
                Format = drawFormat,
            };

            if (!device.CreateTextureView(target, targetViewDesc).TryGetValue(out targetView))
            {
                return null;
            }

            if (sampleCount > 1)
            {
                TextureDesc msaaDesc =
                    TextureDesc.RenderTarget(drawFormat, Size, Size, sampleCount);
                msaaDesc.Usage = TextureUsage.RenderTarget;
                if (!device.CreateTexture(msaaDesc).TryGetValue(out msaa))
                {
                    return null;
                }

                if (!device.CreateTextureView(msaa, new TextureViewDesc())
                    .TryGetValue(out msaaView))
                {
                    return null;
                }
            }

            TextureDesc depthDesc = new TextureDesc
            {
                Dimension = TextureDimension.Texture2D,
                Format = DepthStencilFormat,
                Width = Size,
                Height = Size,
                Depth = 1,
                Usage = TextureUsage.DepthStencil,
                SampleCount = sampleCount,
            };

            if (!device.CreateTexture(depthDesc).TryGetValue(out depthStencil))
            {
                return null;
            }

            if (!device.CreateTextureView(depthStencil, new TextureViewDesc())
                .TryGetValue(out depthStencilView))
            {
                return null;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out pool))
            {
                return null;
            }

            if (!device.CreateFence(0).TryGetValue(out fence))
            {
                return null;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            VGContext context = new VGContext();
            context.SetStencilFills(true);
            context.SetPerPixelGradients(gradRadial.IsValid && gradConic.IsValid);
            context.SetAnalyticBoxes(true);
            context.SetLayers(true);
            record(context);

            if (reused)
            {
                renderer.BeginFrame(0);
                _ = renderer.Prepare(context.GetBatch(), 0, Size, Size);
            }

            renderer.BeginFrame(0);
            VGRenderSlice slice = renderer.Prepare(context.GetBatch(), 0, Size, Size);

            if (reused && (renderer.GeometryUploadCount != 1))
            {
                return null;
            }

            if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
            {
                return null;
            }

            // The layers in their own passes, before the target's.
            renderer.RenderLayers(encoder!, 0, slice);

            encoder.TransitionTexture(target, ResourceState.Undefined,
                ResourceState.RenderTarget);
            if (msaa.IsValid)
            {
                encoder.TransitionTexture(msaa, ResourceState.Undefined,
                    ResourceState.RenderTarget);
            }

            encoder.TransitionTexture(depthStencil, ResourceState.Undefined,
                ResourceState.DepthStencilWrite);

            ColorAttachment color = new ColorAttachment
            {
                View = msaaView.IsValid ? msaaView : targetView,
                ResolveTarget = msaaView.IsValid ? targetView : TextureViewHandle.Invalid,
                LoadOp = LoadOp.Clear,

                // The multisampled samples are not wanted after the resolve.
                StoreOp = msaaView.IsValid ? StoreOp.DontCare : StoreOp.Store,
                ClearValue = ClearColor.Black,
            };

            DepthStencilAttachment depth = new DepthStencilAttachment
            {
                View = depthStencilView,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.DontCare,
                StencilLoadOp = LoadOp.Clear,
                StencilStoreOp = StoreOp.DontCare,
                StencilClearValue = 0,
            };

            RenderPassDesc passDesc = new RenderPassDesc
            {
                DepthStencilAttachment = depth,
                Label = "vg.probe",
            };

            passDesc.ColorAttachments.Add(color);

            IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc);
            renderer.Render(pass, Size, Size, 0, slice);
            stats = renderer.LastRenderStats;
            pass.End();

            encoder.TransitionTexture(target, ResourceState.RenderTarget,
                ResourceState.CopySrc);

            ICommandBuffer[] buffers = [encoder.Finish()];
            queue.Submit(buffers, fence!, 1);
            _ = fence!.Wait(1, ulong.MaxValue);
            pool.DestroyEncoder(ref encoder);

            // The target is left in the copy source state; the shared substrate owns the rest.
            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            device.WaitIdle();
            return image;
        }
        finally
        {
            // Explicit where the Beef had `defer`, and in the reverse order of creation: a
            // view holds descriptor slots cut against its texture.
            if (fence != null)
            {
                device.DestroyFence(ref fence);
            }

            if (pool != null)
            {
                device.DestroyCommandPool(ref pool);
            }

            if (depthStencilView.IsValid)
            {
                device.DestroyTextureView(ref depthStencilView);
            }

            if (depthStencil.IsValid)
            {
                device.DestroyTexture(ref depthStencil);
            }

            if (msaaView.IsValid)
            {
                device.DestroyTextureView(ref msaaView);
            }

            if (msaa.IsValid)
            {
                device.DestroyTexture(ref msaa);
            }

            if (targetView.IsValid)
            {
                device.DestroyTextureView(ref targetView);
            }

            device.DestroyTexture(ref target);
        }
    }
}
