namespace Diligent.Render.Backend.Tests;

using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

/// AgX keeps a grey grey: a grey wall under white light, from dim to past white, comes out of the
/// tone map with its three channels equal, on real devices. Its two matrices each keep white
/// white, so a neutral colour stays neutral through them; applied transposed, they tinted every
/// pale thing pink.
public sealed class AgxProbeTests
{
    private const uint Size = 32;

    private readonly ITestOutputHelper m_output;

    public AgxProbeTests(ITestOutputHelper output) => m_output = output;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AgxKeepsAGreyWallNeutralFromDimToPastWhite(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        int previous = -1;
        foreach (float light in new[] { 0.35f, 1.0f, 4.0f, 12.0f })
        {
            byte[]? pixel = Render(fixture, light);
            Assert.True(pixel != null, $"{kind}: the wall rendered");
            int r = pixel![0];
            int g = pixel[1];
            int b = pixel[2];
            m_output.WriteLine($"{kind}: light {light}: ({r}, {g}, {b})");

            int spread = System.Math.Max(r, System.Math.Max(g, b))
                - System.Math.Min(r, System.Math.Min(g, b));
            Assert.True(spread <= 2, $"{kind}: light {light} reads ({r}, {g}, {b})");

            // Each step brighter, short of white, so the check sees the curve, not a clip.
            Assert.True(g > previous, $"{kind}: light {light} is brighter ({g} after {previous})");
            Assert.True(g < 250, $"{kind}: light {light} is short of white ({g})");
            previous = g;
        }
    }

    /// A grey wall filling the view under a flat white ambient of `light`, through forward and
    /// the default tone map (AgX); the centre pixel, or null when the frame could not be built.
    private static byte[]? Render(BackendProbeFixture fixture, float light)
    {
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return null;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return null;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return null;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(light, light, light));
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.EntityId = 1;
        data.World = Float4x4.Scale(new Float3(20.0f, 20.0f, 0.1f));
        data.WorldCenter = new Float3(0, 0, 0);
        data.WorldRadius = 15.0f;
        data.Mesh = Primitives.Cube(1.0f);
        data.Material = MaterialPresets.CreatePbr("probe.grey",
            new Float4(0.5f, 0.5f, 0.5f, 1.0f), 0.0f, 0.9f);
        data.Category = RenderCategories.Opaque;

        ViewCamera camera = new ViewCamera
        {
            Position = new Float3(0, 0, 5),
            View = Float4x4.LookAtRH(new Float3(0, 0, 5), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f),
            FarZ = 100.0f,
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "agx.probe.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return null;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return null;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return null;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return null;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            settings.Post.BloomEnabled = false;
            settings.Post.TaaEnabled = false;
            Assert.True(settings.Post.AgxTonemap, "AgX is the default tone map");

            for (uint i = 0; i < 2; i++)
            {
                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return null;
                }

                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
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
            return image.Valid ? image.At(Size / 2, Size / 2).ToArray() : null;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
