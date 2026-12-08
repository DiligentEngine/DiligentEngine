using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The clustered light lists proven at the pixel: a ground seen from above, lit only by a grid
/// of small point lights, through the full RenderFrame chain with the ClusterSystem on real
/// devices. Each light's patch is lit and the ground between them is dark, so every cluster
/// found its own lights and no others. The grid has more lights than the shared index list's
/// average per cluster (it is sized by that past 16), so the compact list is what is read.
public sealed class ClusterProbeTests
{
    private const uint Size = 128;

    /// Between lights.
    private const float Spacing = 2.0f;

    /// Short of the gap between them.
    private const float Range = 0.9f;

    /// Over the ground.
    private const float Height = 0.4f;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AGridOfSmallPointLightsEachLightsItsOwnPatch(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        ViewCamera camera = TopDown();
        CapturedImage? image = RenderLights(fixture, camera);
        Assert.True((image != null) && image.Valid, $"{kind}: the lights rendered");

        // World z = 0: the middle row of lights.
        uint row = Size / 2;

        // In view: the ground shows about 6.9 either side.
        for (int gx = -2; gx <= 2; gx++)
        {
            float x = gx * Spacing;
            uint lit = image!.Luma(PixelX(camera, new Float3(x, 0, 0)), row);
            uint between = image.Luma(
                PixelX(camera, new Float3(x + (Spacing * 0.5f), 0, 0)), row);
            Assert.True(lit > 120,
                $"{kind} light {gx}: its own light found its cluster, under it {lit}");
            Assert.True(between < 30,
                $"{kind} light {gx}: no light past its range did, between {between}");
        }

        // Crowded: every cluster has the sun and all 40 point lights, more than its share. A
        // packed list cut at its region's end left the clusters past it with no lights at all,
        // the sun included: whole tiles of the ground went black.
        CapturedImage? crowded = RenderLights(fixture, camera, true);
        Assert.True((crowded != null) && crowded.Valid,
            $"{kind}: the crowded scene rendered");

        uint darkest = 765;
        for (uint y = 8; y < Size - 8; y += 4)
        {
            for (uint x = 8; x < Size - 8; x += 4)
            {
                darkest = System.Math.Min(darkest, crowded!.Luma(x, y));
            }
        }

        Assert.True(darkest > 60,
            $"{kind} crowded: the sun reaches every pixel of the ground, darkest {darkest}");
    }

    private static ViewCamera TopDown() => new ViewCamera
    {
        View = Float4x4.LookAtRH(new Float3(0, 12.0f, 0.001f), new Float3(0, 0, 0),
            new Float3(0, 0, -1)),
        Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
    };

    /// The pixel column a world point lands on (x only: the y convention is the backend's).
    private static uint PixelX(ViewCamera camera, Float3 world)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f)
            * (camera.View * camera.Projection);
        float ndcX = clip.X / clip.W;
        return (uint)Diligent.Core.Math.Clamp(((ndcX * 0.5f) + 0.5f) * Size, 0.0f,
            Size - 1);
    }

    /// The lights of the scene: a grid of small ones, or (crowded) a dim sun and 40 large point
    /// lights each reaching the whole view, more than the shared list's average per cluster.
    private static void AddLights(ExtractedScene scene, bool crowded)
    {
        if (crowded)
        {
            GpuLight sun = new GpuLight
            {
                Type = 0.0f,
                DirectionWS = Diligent.Core.Math.Normalized(new Float3(0.2f, -1.0f, 0.1f)),
                Color = new Float3(1, 1, 1),
                Intensity = 1.0f,
                ShadowIndex = -1.0f,
            };

            scene.AddLight(sun);

            for (int i = 0; i < 40; i++)
            {
                GpuLight light = new GpuLight
                {
                    Type = 1.0f,
                    PositionWS = new Float3((i % 8) - 3.5f, 30.0f, (i / 8) - 2.0f),

                    // Far above, reaching all of the ground in view, faintly.
                    Range = 60.0f,
                    Color = new Float3(1, 1, 1),
                    Intensity = 0.01f,
                    ShadowIndex = -1.0f,
                };

                scene.AddLight(light);
            }

            return;
        }

        // A 9 by 5 grid: 45 lights, past the list's average per cluster.
        for (int gz = -2; gz <= 2; gz++)
        {
            for (int gx = -4; gx <= 4; gx++)
            {
                GpuLight light = new GpuLight
                {
                    // Point.
                    Type = 1.0f,
                    PositionWS = new Float3(gx * Spacing, Height, gz * Spacing),
                    Range = Range,
                    Color = new Float3(1, 1, 1),
                    Intensity = 6.0f,
                    ShadowIndex = -1.0f,
                };

                scene.AddLight(light);
            }
        }
    }

    /// The scene's lights over a grey ground, with no ambient, read back raw.
    private static CapturedImage? RenderLights(BackendProbeFixture fixture, ViewCamera camera,
        bool crowded = false)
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

        using ClusterSystem clusters = new ClusterSystem(device, shaders, 2);
        if (clusters.Initialize().IsError)
        {
            return null;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, clusters);

        using ExtractedScene scene = new ExtractedScene();

        // Only the point lights light anything.
        scene.SetAmbient(new Float3(0.0f, 0.0f, 0.0f));

        StaticMesh plane = Primitives.Plane(30.0f, 30.0f);
        Material grey = MaterialPresets.CreatePbr("cluster.ground",
            new Float4(0.8f, 0.8f, 0.8f, 1), 0.0f, 0.9f);

        MeshRenderData ground = scene.Add<MeshRenderData>();
        ground.World = Float4x4.Identity();
        ground.WorldCenter = new Float3(0, 0, 0);
        ground.WorldRadius = 30.0f;
        ground.Mesh = plane;
        ground.Material = grey;
        ground.Category = RenderCategories.Opaque;
        AddLights(scene, crowded);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "cluster.target",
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

            settings.Post.TaaEnabled = false;
            settings.Post.BloomEnabled = false;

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
            return image;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
