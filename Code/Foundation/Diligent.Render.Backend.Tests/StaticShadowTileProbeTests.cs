using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// The static shadow atlas layer on a real device.
///
/// Two Static spot lights each cast a cube's shadow into their cached tiles; then a caster
/// moves inside the first light's reach only, so only that light's tile redraws, frame after
/// frame. The second light's shadow must stay: its tile is cached, not redrawn, and the pass
/// that redraws the first must not clear it. Checked with the tile clear and with the whole
/// layer fallback a renderer without the clear's shader takes.
public sealed class StaticShadowTileProbeTests
{
    private const uint Size = 128;

    /// Every static tile drawn into both frame slots, then clean.
    private const uint StillFrames = 4;

    /// The first light's tile redraws each frame.
    private const uint MovingFrames = 4;

    /// Each light stands 1.5 to the left of its cube and 2 up, aiming right and down, so the
    /// cube's shadow falls on the plane just right of the cube: x in [ox + 0.5, ox + 2.5].
    private const float LightA = -6.0f;

    private const float LightB = 4.0f;

    [Fact]
    public void ATileRedrawnBesideACachedOneLeavesTheCachedShadow()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        foreach (bool tileClear in new[] { true, false })
        {
            Readings readings = Render(fixture, tileClear);
            string mode = tileClear ? "tile clear" : "whole layer fallback";
            Assert.True(readings.LitA > 60.0,
                $"{mode}: the first light lights the plane ({readings.LitA})");
            Assert.True(readings.LitB > 60.0,
                $"{mode}: the second light lights the plane ({readings.LitB})");
            Assert.True(readings.ShadowA < readings.LitA * 0.5,
                $"{mode}: the redrawn light keeps its shadow ({readings.ShadowA} against "
                + $"{readings.LitA})");
            Assert.True(readings.ShadowB < readings.LitB * 0.5,
                $"{mode}: the cached light keeps its shadow ({readings.ShadowB} against "
                + $"{readings.LitB})");
        }
    }

    /// A world point's pixel in the top down view.
    private static void Project(ViewCamera camera, Float3 p, out uint px, out uint py)
    {
        Float4x4 vp = camera.View * camera.Projection;
        float[] clip = new float[4];
        for (int j = 0; j < 4; j++)
        {
            clip[j] = (p.X * vp[0, j]) + (p.Y * vp[1, j]) + (p.Z * vp[2, j]) + vp[3, j];
        }

        float nx = clip[0] / clip[3];
        float ny = clip[1] / clip[3];
        px = (uint)(((nx * 0.5f) + 0.5f) * Size);
        py = (uint)((0.5f - (ny * 0.5f)) * Size);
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

    private static void AddItem(ExtractedScene scene, StaticMesh mesh, Material material,
        Float3 at, float radius, ref ulong nextId)
    {
        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Translation(at);
        data.WorldCenter = at;
        data.WorldRadius = radius;
        data.Mesh = mesh;
        data.Material = material;
        data.Category = RenderCategories.Opaque;
        data.EntityId = nextId;
        nextId++;
    }

    private static Readings Render(BackendProbeFixture fixture, bool tileClear)
    {
        Readings readings = default;
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 20, 0.01f), new Float3(0, 0, 0),
                new Float3(0, 0, -1)),
            Projection = Float4x4.PerspectiveFovRH(1.0f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 20, 0.01f),
            FarZ = 100.0f,
        };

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
        shadows.SetShaderSystem(tileClear ? fixture.Shaders : null);

        // The mode under test.
        Assert.Equal(tileClear, shadows.TileClearPipeline().IsValid);

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, null, shadows);

        StaticMesh planeMesh = Primitives.Plane(24.0f, 8.0f);
        StaticMesh cubeMesh = Primitives.Cube(1.0f);
        StaticMesh moverMesh = Primitives.Cube(0.5f);
        Material grey = MaterialPresets.CreatePbr("probe.grey",
            new Float4(0.8f, 0.8f, 0.8f, 1), 0.0f, 0.9f);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "statictileprobe.target",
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

        // ONE scene object, refilled each frame: a different scene would dirty every static
        // tile, which would hide what is under test.
        using ExtractedScene scene = new ExtractedScene();
        float[] cubes = [LightA, LightB];

        for (uint i = 0; i < StillFrames + MovingFrames; i++)
        {
            scene.Reset();
            scene.SetAmbient(new Float3(0.02f, 0.02f, 0.02f));
            ulong nextId = 1;
            AddItem(scene, planeMesh, grey, new Float3(0, 0, 0), 13.0f, ref nextId);
            foreach (float ox in cubes)
            {
                AddItem(scene, cubeMesh, grey, new Float3(ox, 0.5f, 0), 0.9f, ref nextId);
            }

            if (i >= StillFrames)
            {
                // Inside the first light's reach (8 from it), far outside the second's, and a
                // little further along each frame, so the first light's tile redraws every
                // frame.
                AddItem(scene, moverMesh, grey,
                    new Float3(LightA - 4.5f, 0.25f, -3.0f + (0.2f * i)), 0.45f, ref nextId);
            }

            for (int l = 0; l < 2; l++)
            {
                Float3 position = new Float3(cubes[l] - 1.5f, 2.0f, 0.0f);
                Float3 direction = Diligent.Core.Math.Normalized(
                    new Float3(3.0f, -2.0f, 0.0f));

                GpuLight spot = new GpuLight
                {
                    Type = 2.0f,
                    PositionWS = position,
                    DirectionWS = direction,
                    Range = 8.0f,
                    Intensity = 30.0f,
                    InnerCos = (float)System.Math.Cos(0.9),
                    OuterCos = (float)System.Math.Cos(1.1),

                    // One tile each, in caster order.
                    ShadowIndex = l,
                };

                scene.AddLight(spot);

                LocalShadowCaster caster = new LocalShadowCaster
                {
                    Type = 2,
                    PositionWS = position,
                    DirectionWS = direction,
                    Range = 8.0f,
                    OuterAngle = 1.1f,
                    IsStatic = true,
                };

                scene.AddLocalShadowCaster(caster);
            }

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

        Project(camera, new Float3(LightA + 1.5f, 0, 0), out uint x, out uint y);
        readings.ShadowA = BoxLuma(image, x, y);
        Project(camera, new Float3(LightA + 1.5f, 0, 2.0f), out x, out y);
        readings.LitA = BoxLuma(image, x, y);
        Project(camera, new Float3(LightB + 1.5f, 0, 0), out x, out y);
        readings.ShadowB = BoxLuma(image, x, y);
        Project(camera, new Float3(LightB + 1.5f, 0, 2.0f), out x, out y);
        readings.LitB = BoxLuma(image, x, y);
        device.WaitIdle();

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref targetView);
        device.DestroyTexture(ref target);
        return readings;
    }

    private struct Readings
    {
        public double ShadowA;
        public double LitA;
        public double ShadowB;
        public double LitB;
    }
}
