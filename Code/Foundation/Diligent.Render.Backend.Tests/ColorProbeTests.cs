using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The colour pipeline on a real device: what is entered is what is seen. Authored colours are
/// sRGB, the same encoding as an sRGB image, and every path decodes them once on the way to the
/// GPU.
///
/// A debug colour drawn into an sRGB target reads back as the bytes entered (the debug shaders
/// decode their vertex colours; the target encodes on write). A material colour matches a
/// texture of the same value: an unlit quad whose BaseColor is sRGB 0.5 over a white texture,
/// beside one whose texture is sRGB 128 under a white BaseColor, render the same pixel (the
/// material upload decodes its colours as the sampler decodes the texture).
public sealed class ColorProbeTests
{
    private const uint Size = 64;

    [Fact]
    public void ADebugColourReadsBackFromAnSrgbTargetAsTheBytesEntered()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        RendererRegistry registry = new RendererRegistry();

        using TonemapPass tonemap = new TonemapPass(device, fixture.Shaders!, 2);
        Assert.False(tonemap.Initialize().IsError);

        using DebugDrawPass debugPass = new DebugDrawPass(device, fixture.Shaders!, 2);
        Assert.False(debugPass.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        // A filled overlay quad across the whole view, in an authored colour.
        DebugDraw global = new DebugDraw();
        global.DrawQuad(new Float3(-5, -5, 0), new Float3(5, -5, 0), new Float3(5, 5, 0),
            new Float3(-5, 5, 0), new Color(0.5f, 0.25f, 0.75f, 1.0f), true);
        frame.SetDebug(debugPass, global, null);

        using ExtractedScene scene = new ExtractedScene();
        CapturedImage image = RenderProbe(device, frame, scene);
        Assert.True(image.Valid);

        Span<byte> p = image.At(Size / 2, Size / 2);

        // 0.5, 0.25, 0.75 as bytes: 128, 64, 191 (not 188, 137, 225, the value read as
        // linear).
        Assert.True(System.Math.Abs(p[0] - 128) <= 2, $"red {p[0]}");
        Assert.True(System.Math.Abs(p[1] - 64) <= 2, $"green {p[1]}");
        Assert.True(System.Math.Abs(p[2] - 191) <= 2, $"blue {p[2]}");
    }

    [Fact]
    public void AMaterialColourRendersLikeATextureOfTheSameValue()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;

        using PipelineStateCache psoCache =
            new PipelineStateCache(fixture.Shaders!, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);

        using MeshRenderer meshRenderer = new MeshRenderer(device, fixture.Shaders!, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, fixture.Shaders!, 2);
        Assert.False(tonemap.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        MakeGreyTexture(device, 128, out TextureHandle grey, out TextureViewHandle greyView);
        MakeGreyTexture(device, 255, out TextureHandle white, out TextureViewHandle whiteView);

        try
        {
            // Left: the colour entered in the material (sRGB 0.502), over white. Right: white,
            // over a texture of byte 128. Unlit, so nothing but the colour reaches the pixel.
            Material tinted = MaterialPresets.CreateUnlit("probe.tinted",
                new Float4(128.0f / 255.0f, 128.0f / 255.0f, 128.0f / 255.0f, 1.0f));
            tinted.SetDefaultTexture("AlbedoMap", whiteView);

            Material textured = MaterialPresets.CreateUnlit("probe.textured",
                new Float4(1, 1, 1, 1));
            textured.SetDefaultTexture("AlbedoMap", greyView);

            StaticMesh quad = Primitives.Quad(2.0f, 2.0f);
            using ExtractedScene scene = new ExtractedScene();

            void Add(float x, Material material)
            {
                MeshRenderData data = scene.Add<MeshRenderData>();
                data.World = Float4x4.Translation(new Float3(x, 0.0f, 0.0f));
                data.WorldCenter = new Float3(x, 0.0f, 0.0f);
                data.Mesh = quad;
                data.Material = material;
                data.Category = RenderCategories.Opaque;
            }

            Add(-1.2f, tinted);
            Add(1.2f, textured);

            CapturedImage image = RenderProbe(device, frame, scene);
            Assert.True(image.Valid);

            Span<byte> left = image.At((Size / 2) - 10, Size / 2);
            Span<byte> right = image.At((Size / 2) + 10, Size / 2);
            Assert.True((left[0] > 10) && (right[0] > 10),
                $"both quads drew ({left[0]}, {right[0]})");
            Assert.True(System.Math.Abs(left[0] - right[0]) <= 2,
                $"left {left[0]}, right {right[0]}");
            Assert.True(System.Math.Abs(left[1] - right[1]) <= 2,
                $"left {left[1]}, right {right[1]}");
        }
        finally
        {
            device.WaitIdle();
            device.DestroyTextureView(ref greyView);
            device.DestroyTexture(ref grey);
            device.DestroyTextureView(ref whiteView);
            device.DestroyTexture(ref white);
        }
    }

    /// An sRGB 2 x 2 texture of one grey byte value. The caller destroys both.
    private static void MakeGreyTexture(IDevice device, byte value, out TextureHandle texture,
        out TextureViewHandle view)
    {
        TextureDesc desc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = 2,
            Height = 2,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "probe.grey",
        };

        Assert.True(device.CreateTexture(desc).TryGetValue(out texture));

        byte[] pixels = new byte[2 * 2 * 4];
        for (int i = 0; i < 4; i++)
        {
            pixels[(i * 4) + 0] = value;
            pixels[(i * 4) + 1] = value;
            pixels[(i * 4) + 2] = value;
            pixels[(i * 4) + 3] = 255;
        }

        IQueue queue = device.GetQueue(QueueType.Graphics, 0);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

        TextureDataLayout layout = new TextureDataLayout
        {
            BytesPerRow = 2 * 4,
            RowsPerImage = 2,
        };

        batch!.WriteTexture(texture, pixels, layout, new Extent3D(2, 2, 1));
        Assert.False(batch.Submit().IsError);
        queue.DestroyTransferBatch(ref batch);

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
        };

        Assert.True(device.CreateTextureView(texture, viewDesc).TryGetValue(out view));
    }

    /// Renders `scene` into a fresh sRGB target and reads it back. Tonemapping runs as in any
    /// view; the probes compare like with like, or use the debug overlay, which draws after it.
    private static CapturedImage RenderProbe(IDevice device, RenderFrame frame,
        ExtractedScene scene)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 5), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 5),
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8UnormSrgb,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "probe.target",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));

        try
        {
            Assert.True(device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8UnormSrgb,
            }).TryGetValue(out TextureViewHandle targetView));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = new ClearColor
                {
                    R = 0.0f,
                    G = 0.0f,
                    B = 0.0f,
                    A = 1.0f,
                },
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;

            for (uint i = 0; i < 2; i++)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8UnormSrgb, Size, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            device.WaitIdle();

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);
            return image;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
