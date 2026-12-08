using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// A light's shadow controls on a real device.
///
/// Acne: a wall the sun meets at a grazing angle (a house wall and sun of the paper route game)
/// reads uniformly lit across a sweep of normal offsets and at the default. Strength: a cube's
/// shadow on a plane darkens fully at strength one, half as much at a half and not at all at
/// nought, so the per light value reaches the sampling.
public sealed class ShadowControlProbeTests
{
    private const uint Size = 128;

    [Fact]
    public void AWallTheSunGrazesIsCleanAtTheDefaultNormalOffset()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float[] sweep =
        [
            0.02f, 0.25f, 0.5f, 1.0f, 2.0f, ShadowBiasDefaults.NormalBias,
        ];

        foreach (float normalBias in sweep)
        {
            ShadowScene spec = new ShadowScene();
            GrazingWall(spec, normalBias);
            CapturedImage image = Render(fixture, spec);
            Assert.True(image.Valid);

            double acne = AcneFraction(image, out uint median);
            Assert.True(median > 60,
                $"the wall is lit (median luma {median} at a normal offset of {normalBias})");
            Assert.True(acne < 0.005,
                $"no false shadow: {acne * 100.0}% at a normal offset of {normalBias} texels");
        }
    }

    [Fact]
    public void ALightsStrengthSetsHowDarkItsShadowGets()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // Top down: +X is to the right of the image, and the shadow falls there.
        //
        // x ~ 2: the shadow spans 1 to 3 (the cube is 2 high, the sun at 45 degrees).
        uint shadowX = (Size / 2) + 17;

        // x ~ -3.6: open plane.
        uint openX = (Size / 2) - 30;

        float[] strengths = [0.0f, 0.5f, 1.0f];
        double[] shadowed = new double[3];
        double[] open = new double[3];

        for (int i = 0; i < 3; i++)
        {
            ShadowScene spec = new ShadowScene();
            CubeOnPlane(spec, strengths[i]);
            CapturedImage image = Render(fixture, spec);
            Assert.True(image.Valid);
            open[i] = BoxLuma(image, openX, Size / 2);
            shadowed[i] = BoxLuma(image, shadowX, Size / 2);
        }

        double full = shadowed[0] - shadowed[2];
        double half = shadowed[0] - shadowed[1];
        Assert.True(full > 60.0, $"strength one: a full shadow ({full})");
        Assert.True(System.Math.Abs(half - (full * 0.5)) <= full * 0.05,
            $"strength a half: half as dark ({half} of {full})");
        Assert.True(System.Math.Abs(open[0] - open[2]) <= open[2] * 0.01,
            $"the open plane is untouched ({open[0]}, {open[2]})");
    }

    /// Renders `spec` raw (no tonemap, TAA or AO) with a shadow casting sun, and reads it back.
    private static CapturedImage Render(BackendProbeFixture fixture, ShadowScene spec)
    {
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

        using ShadowSystem shadows = new ShadowSystem(device, 2);
        Assert.False(ShadowSystem.Initialize().IsError);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null, shadows);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(0.05f, 0.05f, 0.05f));

        foreach (Item item in spec.Items)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = item.World;
            data.WorldCenter = item.Center;
            data.WorldRadius = item.Radius;
            data.Mesh = item.Mesh;
            data.Material = item.Material;
            data.Category = RenderCategories.Opaque;
        }

        GpuLight sun = new GpuLight
        {
            Type = 0.0f,
            DirectionWS = Diligent.Core.Math.Normalized(spec.SunDirection),
            Intensity = 4.0f,
            ShadowIndex = 0.0f,
            ShadowStrength = spec.Shadow.Strength,
        };

        scene.AddLight(sun);

        DirectionalShadow shadow = spec.Shadow;
        shadow.Direction = sun.DirectionWS;
        shadow.Valid = true;
        scene.SetDirectionalShadow(shadow);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "shadowprobe.target",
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
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                : ResourceState.CopySrc;
            frame.Begin(encoder!, i % 2);
            _ = frame.AddView(scene, spec.Camera, settings, targetView,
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
        device.DestroyTexture(ref target);
        return image;
    }

    private static Item Make(StaticMesh mesh, string name, Float4x4 world, Float3 center,
        float radius) => new Item
        {
            Mesh = mesh,
            Material = MaterialPresets.CreatePbr(name, new Float4(0.8f, 0.8f, 0.8f, 1), 0.0f,
                0.9f),
            World = world,
            Center = center,
            Radius = radius,
        };

    /// The paper route game's case: a house wall beside the street, facing it (+X), the camera
    /// at eye height looking down the street with its 300 m far plane (the cascades are fitted
    /// to it), and the game's sun, which meets that wall at an N.L of about 0.17.
    private static void GrazingWall(ShadowScene spec, float normalBias)
    {
        // The plane faces +Y; a quarter turn about Z faces it +X. Its 12 m run along -Z.
        Float4x4 world = Float4x4.RotationY(1.57079633f) * Float4x4.RotationZ(-1.57079633f)
            * Float4x4.Translation(new Float3(-3.0f, 2.5f, -9.0f));
        spec.Items.Add(Make(Primitives.Plane(12.0f, 5.0f), "probe.wall", world,
            new Float3(-3.0f, 2.5f, -9.0f), 7.0f));

        // The game sun's forward.
        spec.SunDirection = new Float3(-0.171f, -0.867f, -0.467f);
        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 1.6f, 0),
            new Float3(0, 1.6f, -10.0f), new Float3(0, 1, 0));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 300.0f);
        spec.Camera.Position = new Float3(0, 1.6f, 0);
        spec.Camera.FarZ = 300.0f;
        spec.Shadow.NormalBias = normalBias;
    }

    /// The share of the wall that reads darker than 85% of its median: false shadow. The wall is
    /// whatever the left half of the image drew (the rest is the black clear).
    private static double AcneFraction(CapturedImage image, out uint median)
    {
        List<uint> lumas = [];
        for (uint y = 8; y < Size - 8; y++)
        {
            for (uint x = 2; x < (Size / 2) - 4; x++)
            {
                uint v = image.Luma(x, y);
                if (v > 12)
                {
                    lumas.Add(v);
                }
            }
        }

        if (lumas.Count == 0)
        {
            median = 0;
            return 0.0;
        }

        List<uint> sorted = [.. lumas];
        sorted.Sort();
        median = sorted[sorted.Count / 2];

        int dark = 0;
        foreach (uint v in lumas)
        {
            if (v * 100 < median * 85)
            {
                dark++;
            }
        }

        return (double)dark / lumas.Count;
    }

    private static void CubeOnPlane(ShadowScene spec, float strength)
    {
        spec.Items.Add(Make(Primitives.Plane(16.0f, 16.0f), "probe.plane",
            Float4x4.Identity(), new Float3(0, 0, 0), 12.0f));
        spec.Items.Add(Make(Primitives.Cube(2.0f), "probe.cube",
            Float4x4.Translation(new Float3(0, 1, 0)), new Float3(0, 1, 0), 2.0f));

        // The shadow falls toward +X.
        spec.SunDirection = new Float3(1.0f, -1.0f, 0.0f);
        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 14, 0.01f), new Float3(0, 0, 0),
            new Float3(0, 0, -1));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f);
        spec.Camera.Position = new Float3(0, 14, 0.01f);
        spec.Camera.FarZ = 100.0f;
        spec.Shadow.Strength = strength;
    }

    /// The average luma of a small box of the plane.
    private static double BoxLuma(CapturedImage image, uint cx, uint cy)
    {
        double sum = 0.0;
        for (uint y = cy - 2; y <= cy + 2; y++)
        {
            for (uint x = cx - 2; x <= cx + 2; x++)
            {
                sum += image.Luma(x, y);
            }
        }

        return sum / 25.0;
    }

    private sealed class Item
    {
        public StaticMesh? Mesh;
        public Material? Material;
        public Float4x4 World = Float4x4.Identity();
        public Float3 Center = new Float3(0, 0, 0);
        public float Radius = 1.0f;
    }

    private sealed class ShadowScene
    {
        public List<Item> Items { get; } = [];

        public ViewCamera Camera;

        public Float3 SunDirection = new Float3(0, -1, 0);

        /// The light's biases and strength.
        public DirectionalShadow Shadow = new DirectionalShadow();
    }
}
