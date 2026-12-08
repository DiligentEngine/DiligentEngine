using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// SSGI under a small, bright, moving light, measured at the pixel on real devices through the
/// full RenderFrame chain: a lantern sized glowing cube walks along a grey wall over a grey
/// floor under a dim ambient, as the stealth sample's guard carries his lantern past a hedge.
/// The few GI rays that hit so small and bright a source flash far above the bounce around them;
/// history kept those flashes and faded them slowly on still pixels, so a speckled smear trailed
/// the lantern. Measured: the specks around the light, the floor just behind it against just
/// ahead of it, the frame to frame steadiness once it stops, and how mottled its glow on the
/// wall is then and how much its pixels flicker.
public sealed class SsgiTemporalProbeTests
{
    private const uint Size = 192;

    /// Frames before the light sets off, frames it walks, and frames it then stands.
    private const uint Settle = 30;

    private const uint Walk = 90;

    private const uint Still = 40;

    private const float Start = -1.4f;

    /// Metres a frame, about the guard's walk at 40 frames a second.
    private const float Step = 0.03f;

    /// The light's line, 0.4 m off the wall's face.
    private const float LaneZ = -1.2f;

    private readonly ITestOutputHelper m_output;

    public SsgiTemporalProbeTests(ITestOutputHelper output) => m_output = output;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ASmallBrightLightWalkingByAWallLeavesNoSpecksAndNoTrail(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // The scene alone: what the speck count reads as edges.
        bool builtOff = Run(fixture, false, out Measure off);
        bool builtOn = Run(fixture, true, out Measure on);
        Assert.True(builtOff && builtOn, $"{kind}: the lantern rendered");

        m_output.WriteLine($"{kind}: specks a frame {on.Specks} ({off.Specks} without SSGI); "
            + $"floor behind {on.Behind} vs ahead {on.Ahead}; standing: floor {on.NearStill}, "
            + $"wobble {on.Wobble}, mottling {on.Blotch} ({off.Blotch} without SSGI), shimmer "
            + $"a pixel {on.Shimmer}, bind groups built standing {on.GroupsStanding}");

        Assert.True(on.NearStill > off.NearStill + 10.0f,
            $"{kind}: the bounce is there to see");

        // No trail: behind the light no brighter than ahead of it (the trusted history left it
        // 38.6 behind against 23.7 ahead). No flashes on top of the scene's own edges, and as
        // steady as before once it stands.
        Assert.True(on.Behind <= (on.Ahead * 1.15f) + 3.0f,
            $"{kind}: a trail, {on.Behind} behind against {on.Ahead} ahead");
        Assert.True(on.Specks <= off.Specks + 5.0f,
            $"{kind}: {on.Specks} specks against {off.Specks}");
        Assert.True(on.Wobble <= 1.5f, $"{kind}: wobble {on.Wobble}");

        // No clouds: the tight clip alone held the history to a noisy neighbourhood and left the
        // glow mottled (the blotchy walls of the stealth sample); the a-trous denoise after the
        // accumulate smooths it.
        Assert.True(on.Blotch <= 2.8f, $"{kind}: mottling {on.Blotch}");

        // No flicker: with the history that close to the frame, two rays a pixel left the wall
        // beside the glow flickering once it stood; four rays of half the steps (the same taps)
        // settle it.
        Assert.True(on.Shimmer <= 0.7f, $"{kind}: shimmer {on.Shimmer}");

        // A still view's inputs all come back, so its bind groups do too. A composite sharing
        // the accumulate's cache, keyed by the same history view, threw each other's group away:
        // two built a frame.
        Assert.True(on.GroupsStanding == 0,
            $"{kind}: {on.GroupsStanding} bind groups built standing");
    }

    private static ViewCamera Camera()
    {
        ViewCamera camera = new ViewCamera
        {
            Position = new Float3(0.0f, 2.0f, 2.2f),
        };

        camera.View = Float4x4.LookAtRH(camera.Position, new Float3(0.0f, 0.2f, -1.0f),
            new Float3(0, 1, 0));
        camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);
        camera.FarZ = 100.0f;
        return camera;
    }

    /// The pixel a world point lands on, rows from the top as the readback is laid out.
    private static void PixelOf(ViewCamera camera, Float3 world, out int px, out int py)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f)
            * (camera.View * camera.Projection);
        px = (int)((((clip.X / clip.W) * 0.5f) + 0.5f) * Size);
        py = (int)((0.5f - ((clip.Y / clip.W) * 0.5f)) * Size);
    }

    private static float Luma(CapturedImage image, int x, int y)
    {
        Span<byte> p = image.At(
            (uint)System.Math.Clamp(x, 0, (int)Size - 1),
            (uint)System.Math.Clamp(y, 0, (int)Size - 1));

        // Widened first: a byte sum wraps at 256.
        return p[0] + p[1] + p[2];
    }

    private static float BoxLuma(CapturedImage image, int cx, int cy, int half)
    {
        double sum = 0.0;
        for (int y = cy - half; y <= cy + half; y++)
        {
            for (int x = cx - half; x <= cx + half; x++)
            {
                sum += Luma(image, x, y);
            }
        }

        return (float)(sum / (((2 * half) + 1) * ((2 * half) + 1)));
    }

    /// Pixels in a box that stand well above the mean of their 5x5 neighbourhood: the flashes.
    private static uint Specks(CapturedImage image, int x0, int y0, int x1, int y1)
    {
        uint count = 0;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (Luma(image, x, y) > BoxLuma(image, x, y, 2) + 30.0f)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// Mottling at the scale of a few to twenty pixels: the mean gap between a 5x5 and a 21x21
    /// box average of the luma over a box. Clouds that a history held to a noisy neighbourhood
    /// leaves read here; fine pixel noise and the smooth falloff of a glow mostly do not.
    private static float Blotchiness(CapturedImage image, int x0, int y0, int x1, int y1)
    {
        double sum = 0.0;
        uint n = 0;
        for (int y = y0; y <= y1; y += 2)
        {
            for (int x = x0; x <= x1; x += 2)
            {
                sum += System.Math.Abs(BoxLuma(image, x, y, 2) - BoxLuma(image, x, y, 10));
                n++;
            }
        }

        return (n > 0) ? (float)(sum / n) : 0.0f;
    }

    /// Walks the lantern past the wall and measures what it leaves; false when the frame could
    /// not be built.
    private static bool Run(BackendProbeFixture fixture, bool ssgiOn, out Measure result)
    {
        result = default;
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return false;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return false;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return false;
        }

        using SsgiPass ssgi = new SsgiPass(device, shaders);
        if (ssgi.Initialize().IsError)
        {
            return false;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);
        frame.SetSsgi(ssgi);

        StaticMesh plane = Primitives.Plane(20.0f, 20.0f);
        StaticMesh cube = Primitives.Cube(1.0f);
        Material grey = MaterialPresets.CreatePbr("ssgi.grey",
            new Float4(0.5f, 0.5f, 0.5f, 1.0f), 0.0f, 0.95f);
        Material glass = MaterialPresets.CreatePbr("ssgi.lantern",
            new Float4(1.0f, 0.75f, 0.4f, 1.0f), 0.0f, 0.9f);

        // The guard's glass.
        glass.SetDefaultColor("EmissiveColor", new Float4(5.0f, 3.75f, 2.0f, 1.0f));

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(0.05f, 0.05f, 0.06f));

        // Each with an id of its own: the renderer keys last frame's transform (the motion
        // vectors) by it, and a shared id made every mesh look moved.
        MeshRenderData floor = scene.Add<MeshRenderData>();
        floor.EntityId = 1;
        floor.World = Float4x4.Identity();
        floor.WorldRadius = 15.0f;
        floor.Mesh = plane;
        floor.Material = grey;
        floor.Category = RenderCategories.Opaque;

        MeshRenderData wall = scene.Add<MeshRenderData>();
        wall.EntityId = 2;
        wall.World = Float4x4.Scale(new Float3(20.0f, 4.0f, 0.2f))
            * Float4x4.Translation(new Float3(0.0f, 2.0f, -1.7f));
        wall.WorldCenter = new Float3(0.0f, 2.0f, -1.7f);
        wall.WorldRadius = 11.0f;
        wall.Mesh = cube;
        wall.Material = grey;
        wall.Category = RenderCategories.Opaque;

        MeshRenderData lantern = scene.Add<MeshRenderData>();
        lantern.EntityId = 3;
        lantern.WorldRadius = 0.2f;
        lantern.Mesh = cube;
        lantern.Material = glass;
        lantern.Category = RenderCategories.Opaque;

        void Place(float at)
        {
            lantern.World = Float4x4.Scale(new Float3(0.14f, 0.2f, 0.14f))
                * Float4x4.Translation(new Float3(at, 0.45f, LaneZ));
            lantern.WorldCenter = new Float3(at, 0.45f, LaneZ);
        }

        Place(Start);

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "ssgi.lantern.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return false;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return false;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return false;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return false;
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
            settings.Post.SsgiEnabled = ssgiOn;
            settings.Post.NeedsMotion = true;

            ViewCamera camera = Camera();
            double specks = 0.0;
            double behind = 0.0;
            double ahead = 0.0;
            double wobble = 0.0;
            double still = 0.0;
            double shimmer = 0.0;
            uint shimmerSamples = 0;
            uint walkSamples = 0;
            uint stillSamples = 0;
            List<float> lastWall = [];
            float previous = -1.0f;
            float x = Start;
            ulong groupsAtStand = 0;

            for (uint i = 0; i < Settle + Walk + Still; i++)
            {
                if ((i >= Settle) && (i < Settle + Walk))
                {
                    x += Step;
                    Place(x);
                }

                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return false;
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

                if (i == Settle + Walk + 20)
                {
                    groupsAtStand = ssgi.BindGroupsBuilt;
                }

                // Past the start-up.
                bool walking = (i >= Settle + 30) && (i < Settle + Walk);
                bool standing = i >= Settle + Walk + 20;
                if (!walking && !standing)
                {
                    continue;
                }

                CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
                if (!image.Valid)
                {
                    return false;
                }

                // The floor in front of it, behind, and ahead.
                PixelOf(camera, new Float3(x, 0.0f, LaneZ + 0.3f), out int lx, out int ly);
                PixelOf(camera, new Float3(x - 0.6f, 0.0f, LaneZ + 0.1f), out int bx,
                    out int by);
                PixelOf(camera, new Float3(x + 0.6f, 0.0f, LaneZ + 0.1f), out int ax,
                    out int ay);

                if (walking)
                {
                    specks += Specks(image, lx - 30, ly - 30, lx + 30, ly + 12);
                    behind += BoxLuma(image, bx, by, 3);
                    ahead += BoxLuma(image, ax, ay, 3);
                    walkSamples++;
                    continue;
                }

                float near = BoxLuma(image, lx, ly, 3);

                // Each wall pixel around it against the last frame: a flicker a patch average
                // hides.
                PixelOf(camera, new Float3(x, 0.45f, LaneZ), out int cx, out int cy);
                int index = 0;
                bool compare = lastWall.Count != 0;

                for (int py = cy - 50; py <= cy + 10; py++)
                {
                    for (int px = cx - 50; px <= cx + 50; px++)
                    {
                        // The glowing cube itself.
                        if ((System.Math.Abs(px - cx) < 12) && (py > cy - 14))
                        {
                            continue;
                        }

                        float luma = Luma(image, px, py);
                        if (compare)
                        {
                            shimmer += System.Math.Abs(luma - lastWall[index]);
                            lastWall[index] = luma;
                            shimmerSamples++;
                        }
                        else
                        {
                            lastWall.Add(luma);
                        }

                        index++;
                    }
                }

                if (i + 1 == Settle + Walk + Still)
                {
                    // The wall and floor around it, the glowing cube itself left out.
                    result.Blotch = 0.5f
                        * (Blotchiness(image, cx - 50, cy - 50, cx - 12, cy + 30)
                            + Blotchiness(image, cx + 12, cy - 50, cx + 50, cy + 30));
                }

                if (previous >= 0.0f)
                {
                    wobble += System.Math.Abs(near - previous);
                }

                previous = near;
                still += near;
                stillSamples++;
            }

            result.Specks = (float)(specks / System.Math.Max(walkSamples, 1));
            result.Behind = (float)(behind / System.Math.Max(walkSamples, 1));
            result.Ahead = (float)(ahead / System.Math.Max(walkSamples, 1));
            result.Wobble = (float)(wobble / System.Math.Max(stillSamples - 1, 1));
            result.NearStill = (float)(still / System.Math.Max(stillSamples, 1));
            result.Shimmer = (float)(shimmer / System.Math.Max(shimmerSamples, 1));
            result.GroupsStanding = ssgi.BindGroupsBuilt - groupsAtStand;

            device.WaitIdle();
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);
            return true;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    private struct Measure
    {
        /// Mean speck pixels a frame around the moving light.
        public float Specks;

        /// Mean floor luma 0.6 m behind it while it walks, and 0.6 m ahead.
        public float Behind;
        public float Ahead;

        /// Mean frame to frame change near it once it stands.
        public float Wobble;

        /// The settled floor luma beside it once it stands.
        public float NearStill;

        /// How mottled the lit area is once it stands (Blotchiness).
        public float Blotch;

        /// Mean per pixel frame to frame change on the wall once it stands.
        public float Shimmer;

        /// Bind groups SSGI built over the standing frames, whose inputs all repeat.
        public ulong GroupsStanding;
    }
}
