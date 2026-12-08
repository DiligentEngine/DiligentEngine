using System;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The tone map's bind groups on a real device: a group is kept only while every input is the
/// same view of the same texture. Auto exposure hands the tone map one of two ping pong
/// textures each frame; the group was once kept on the transients' views and one generation
/// folded from all the inputs, so two exposure textures whose numbers folded alike shared a
/// group, and every other frame showed the other texture's exposure. Here two exposure textures
/// carry the SAME generation and different levels: the second frame must show its own.
public sealed class TonemapProbeTests
{
    private const uint Size = 4;

    [Fact]
    public void AnExposureTextureWithAnothersGenerationStillGetsItsOwnBindGroup()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;

        using TonemapPass tonemap = new TonemapPass(device, fixture.Shaders!, 2);
        Assert.False(tonemap.Initialize().IsError);

        using Diligent.RenderGraph.RenderGraph graph =
            new Diligent.RenderGraph.RenderGraph(device);

        // Two adapted luminance textures (the exposure pass's format): a dim scene and a bright
        // one.
        Assert.True(MakeTarget(device, TextureFormat.R16Float, 1,
            TextureUsage.RenderTarget | TextureUsage.Sampled, out TextureHandle dim,
            out TextureViewHandle dimView));
        Assert.True(MakeTarget(device, TextureFormat.R16Float, 1,
            TextureUsage.RenderTarget | TextureUsage.Sampled, out TextureHandle bright,
            out TextureViewHandle brightView));
        Assert.True(MakeTarget(device, TextureFormat.RGBA8Unorm, Size,
            TextureUsage.RenderTarget | TextureUsage.CopySrc, out TextureHandle ldr,
            out TextureViewHandle ldrView));

        Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
            out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        IQueue queue = device.GetQueue(QueueType.Graphics, 0);

        // One frame: a grey scene tone mapped under `exposureTexture` (holding `level`), read
        // back. Every frame uses the same frame slot, the same transients and the same exposure
        // generation.
        ulong submitted = 0;

        uint Frame(TextureHandle exposureTexture, TextureViewHandle exposureView, float level,
            Float4? fade = null)
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            graph.SetOutputSize(Size, Size);
            graph.BeginFrame(0);

            RGHandle hdr = graph.CreateTransient("hdr",
                new RGTextureDesc(TextureFormat.RGBA16Float, Size, Size));
            RGHandle bloom = graph.CreateTransient("bloom",
                new RGTextureDesc(TextureFormat.RGBA16Float, Size, Size));
            RGHandle ao = graph.CreateTransient("ao",
                new RGTextureDesc(TextureFormat.RGBA8Unorm, Size, Size));
            RGHandle lum = graph.ImportTarget("lum", exposureTexture, exposureView,
                ResourceState.ShaderRead);
            RGHandle output = graph.ImportTarget("ldr", ldr, ldrView, ResourceState.CopySrc);

            void Fill(string name, RGHandle fillTarget, ClearColor colour) =>
                _ = graph.AddRenderPass(name, builder =>
                {
                    _ = builder.SetColorTarget(0, fillTarget, LoadOp.Clear, StoreOp.Store,
                        colour);
                    _ = builder.NeverCull();
                    _ = builder.SetExecute(pass => { });
                });

            Fill("fill.hdr", hdr, new ClearColor
            {
                R = 0.18f,
                G = 0.18f,
                B = 0.18f,
                A = 1.0f,
            });

            Fill("fill.bloom", bloom, ClearColor.Black);
            Fill("fill.ao", ao, ClearColor.White);
            Fill("fill.lum", lum, new ClearColor
            {
                R = level,
                G = level,
                B = level,
                A = 1.0f,
            });

            TonemapAutoExposure autoExposure = new TonemapAutoExposure
            {
                Enabled = true,
                Handle = lum,
                View = exposureView,

                // The same for both textures.
                Generation = 7,
            };

            tonemap.DeclareTonemap(graph, hdr, bloom, ao, output, true, ClearColor.Black,
                TextureFormat.RGBA8Unorm, 0, 0, Size, Size, 0, 0, 1.0f, 0.0f,
                new Float2(1, 1), new Float2(0, 0), 0.0f, false, false, false, autoExposure,
                new TonemapGrading(), false, ContentRotation.None, fade);

            Assert.False(graph.Execute(encoder).IsError);
            graph.EndFrame();

            ICommandBuffer[] buffers = [encoder!.Finish()];
            submitted++;
            queue.Submit(buffers, fence!, submitted);
            _ = fence!.Wait(submitted, ulong.MaxValue);
            pool.DestroyEncoder(ref encoder);

            CapturedImage image = RhiTestSupport.Readback(device, ldr, Size, Size);
            Assert.True(image.Valid);
            return image.At(Size / 2, Size / 2)[1];
        }

        // A dim average makes the grey bright; a bright average, dark. The second frame must not
        // keep the first frame's group, which binds the dim texture.
        uint underDim = Frame(dim, dimView, 0.05f);
        uint underBright = Frame(bright, brightView, 0.8f);
        Assert.True(underDim > underBright + 40,
            $"under the dim level {underDim}, under the bright level {underBright}");

        // And back: the first texture's level again.
        Assert.Equal(underDim, Frame(dim, dimView, 0.05f));

        // A fade mixes its colour over the finished image: all the way to red leaves no green,
        // half way to black leaves half of it.
        Assert.Equal(0u, Frame(dim, dimView, 0.05f, new Float4(1, 0, 0, 1)));
        uint halfBlack = Frame(dim, dimView, 0.05f, new Float4(0, 0, 0, 0.5f));
        Assert.True((halfBlack + 2 >= underDim / 2) && (halfBlack <= (underDim / 2) + 2),
            $"half way to black {halfBlack}, unfaded {underDim}");

        device.WaitIdle();

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref ldrView);
        device.DestroyTexture(ref ldr);
        device.DestroyTextureView(ref brightView);
        device.DestroyTexture(ref bright);
        device.DestroyTextureView(ref dimView);
        device.DestroyTexture(ref dim);
    }

    private static bool MakeTarget(IDevice device, TextureFormat format, uint size,
        TextureUsage usage, out TextureHandle texture, out TextureViewHandle view)
    {
        texture = TextureHandle.Invalid;
        view = TextureViewHandle.Invalid;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = format,
            Width = size,
            Height = size,
            Usage = usage,
            Label = "tonemap.probe",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle made))
        {
            return false;
        }

        texture = made;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = format,
        };

        if (!device.CreateTextureView(texture, viewDesc).TryGetValue(
            out TextureViewHandle madeView))
        {
            return false;
        }

        view = madeView;
        return true;
    }
}
