using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The sky's diffuse light (SH9 irradiance) on a real device.
///
/// The sky's radiance is z squared along every direction, a function within the second SH band,
/// so its cosine convolved irradiance is exact: pi/2 on a surface facing +z, pi/4 on one facing
/// +x. A white sphere lit by that sky alone (no lights, no specular IBL) must then read twice as
/// bright where it faces +z as where it faces +x. The L20 term three times too strong made it
/// ten times.
public sealed class AmbientShProbeTests
{
    private const uint Size = 128;

    /// The BRDF table and the sky's products bake on the first.
    private const uint Frames = 3;

    [Fact]
    public void ASkyOfZSquaredLightsAFaceTowardZTwiceAsMuchAsOneTowardX()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;

        // From +x +z, so the sphere's +x and +z faces both show.
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(5, 0, 5), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(0.6f, 1.0f, 0.1f, 50.0f),
            Position = new Float3(5, 0, 5),
            FarZ = 50.0f,
        };

        using PipelineStateCache psoCache =
            new PipelineStateCache(fixture.Shaders!, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);

        using MeshRenderer meshRenderer = new MeshRenderer(device, fixture.Shaders!, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using IBLSystem ibl = new IBLSystem(device, fixture.Shaders!);
        Assert.False(ibl.Initialize().IsError);

        float[] sky = SkyOfZSquared(256, 128);
        ibl.SetEquirect(256, 128, sky);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null, null, ibl);

        // Neither is IDisposable: the Beef deleted them, and in C# they are ordinary managed
        // objects the collector takes.
        StaticMesh sphere = Primitives.Sphere(1.0f, 64);
        Material white = MaterialPresets.CreatePbr("probe.white",
            new Float4(1, 1, 1, 1), 0.0f, 1.0f);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "ambientshprobe.target",
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));
        Assert.True(device.CreateTextureView(target, new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        }).TryGetValue(out TextureViewHandle targetView));
        Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
            out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        IQueue queue = device.GetQueue(QueueType.Graphics, 0);

        using ExtractedScene scene = new ExtractedScene();

        // The programmatic image above, and the diffuse alone.
        SkySnapshot skySettings = new SkySnapshot
        {
            Mode = SkyMode.HDREquirect,
            IblSpecularIntensity = 0.0f,
        };

        scene.SetSky(skySettings);

        MeshRenderData data = scene.Add<MeshRenderData>();
        data.WorldRadius = 1.0f;
        data.Mesh = sphere;
        data.Material = white;
        data.Category = RenderCategories.Opaque;

        ViewSettings settings = new ViewSettings
        {
            Clear = ClearColor.Black,
            TargetTexture = target,
            TargetFinalState = ResourceState.CopySrc,
        };

        settings.Post.TaaEnabled = false;
        settings.Post.BloomEnabled = false;

        for (uint i = 0; i < Frames; i++)
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                : ResourceState.CopySrc;
            frame.Begin(encoder!, i % 2);
            _ = frame.AddView(scene, camera, settings, targetView, TextureFormat.RGBA8Unorm,
                Size, Size);
            frame.End();

            ICommandBuffer[] buffers = [encoder.Finish()];
            queue.Submit(buffers, fence!, (ulong)i + 1);
            _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
            pool.DestroyEncoder(ref encoder);
        }

        CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
        Assert.True(image.Valid);

        // Just inside the sphere where its normal is +z and +x (both 45 degrees from the
        // camera).
        Project(camera, new Float3(0, 0, 0.98f), out uint x, out uint y);
        double facingZ = BoxLuma(image, x, y);
        Project(camera, new Float3(0.98f, 0, 0), out x, out y);
        double facingX = BoxLuma(image, x, y);
        device.WaitIdle();

        Assert.True(facingX > 30.0, $"the face toward +x is lit ({facingX})");
        double ratio = facingZ / facingX;
        Assert.True(System.Math.Abs(ratio - 2.0) <= 0.2,
            $"twice as bright toward +z as toward +x ({facingZ} against {facingX})");

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref targetView);
        device.DestroyTexture(ref target);
    }

    private static void Project(ViewCamera camera, Float3 p, out uint px, out uint py)
    {
        Float4x4 vp = camera.View * camera.Projection;
        float[] clip = new float[4];
        for (int j = 0; j < 4; j++)
        {
            clip[j] = (p.X * vp[0, j]) + (p.Y * vp[1, j]) + (p.Z * vp[2, j]) + vp[3, j];
        }

        px = (uint)(((clip[0] / clip[3] * 0.5f) + 0.5f) * Size);
        py = (uint)((0.5f - (clip[1] / clip[3] * 0.5f)) * Size);
    }

    private static double BoxLuma(CapturedImage image, uint cx, uint cy)
    {
        double sum = 0.0;
        for (uint y = cy - 1; y <= cy + 1; y++)
        {
            for (uint x = cx - 1; x <= cx + 1; x++)
            {
                sum += image.Luma(x, y);
            }
        }

        return sum / 9.0;
    }

    /// An equirect image of radiance z squared, in the mapping ibl_equirect.ps.hlsl samples
    /// with: u = atan2(z, x) / 2pi + 0.5, v = 0.5 - asin(y) / pi.
    private static float[] SkyOfZSquared(uint width, uint height)
    {
        float[] rgba = new float[(int)width * (int)height * 4];
        const double Pi = 3.14159265359;

        for (uint y = 0; y < height; y++)
        {
            double theta = (0.5 - ((y + 0.5) / height)) * Pi;
            for (uint x = 0; x < width; x++)
            {
                double phi = (((x + 0.5) / width) - 0.5) * 2.0 * Pi;
                float z = (float)(System.Math.Cos(theta) * System.Math.Sin(phi));
                int at = (((int)y * (int)width) + (int)x) * 4;
                rgba[at] = z * z;
                rgba[at + 1] = z * z;
                rgba[at + 2] = z * z;
                rgba[at + 3] = 1.0f;
            }
        }

        return rgba;
    }
}
