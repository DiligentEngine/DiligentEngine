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

/// The orientation probe: ONE asymmetric scene, a bright cube in the TOP half over a dim ground
/// plane in the bottom, rendered through the WHOLE frame chain on a real device, read back, and
/// checked that each object lights its own half.
///
/// This is the pixel level ground truth for the vertical flip class of bug. EVERY regression in
/// that class swaps the halves or culls the plane, so it fails here, loudly and specifically,
/// rather than in somebody's eyes a week later.
///
/// The probe runs on Vulkan here; the WebGPU backend's cross check lives with its own suite.
/// What is here catches the whole class WITHIN Vulkan.
public sealed class BackendOrientationTests
{
    private const uint Size = 128;

    /// Cross backend tolerance.
    private const double ParityTolerance = 0.05;

    /// The five runs every backend is held to. Raw forward, then with the tonemap, then with the
    /// temporal resolve as well; then each object on its own. Each historical flip shows up as a
    /// different one of these failing: a mirrored scene drops the cube on raw forward, a wrongly
    /// firing tonemap side compensation drops it on one of the tonemap runs and not the other,
    /// and a front face winding hack turns the plane only run black.
    private static ProbeRun[] Runs =>
    [
        new ProbeRun("raw-forward", new ProbeConfig { TaaEnabled = false, UseTonemap = false }),
        new ProbeRun("tonemap", new ProbeConfig { TaaEnabled = false, UseTonemap = true }),
        new ProbeRun("taa", new ProbeConfig { TaaEnabled = true, UseTonemap = true }),
        new ProbeRun("plane-only-raw", new ProbeConfig
        {
            TaaEnabled = false,
            UseTonemap = false,
            IncludeCube = false,
        }),
        new ProbeRun("cube-only-raw", new ProbeConfig
        {
            TaaEnabled = false,
            UseTonemap = false,
            IncludePlane = false,
        }),
    ];

    [Fact]
    public void EachObjectLightsItsOwnHalfAtEveryStage()
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(ProbeBackend.Vulkan);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Probe[] reference = new Probe[5];
        ProbeAll(fixture, reference);

        // And WebGPU has to agree, run for run. This is the vertical flip class at its source:
        // the cook that mirrors the scene and the winding hack that culls the plane are both
        // WebGPU side, so Vulkan alone would pass through either of them. Identical on a shared
        // GPU; the tolerance absorbs driver rounding elsewhere, while a flip or a cull is a
        // divergence of more than 100 percent.
        using BackendProbeFixture webgpu = new BackendProbeFixture(ProbeBackend.WebGpu);
        if (!webgpu.Ready)
        {
            Assert.Skip(webgpu.NotReady());
            return;
        }

        Probe[] other = new Probe[5];
        ProbeAll(webgpu, other);

        ProbeRun[] runs = Runs;
        for (int i = 0; i < runs.Length; i++)
        {
            Parity($"{runs[i].Name} top", other[i].TopLuma, reference[i].TopLuma);
            Parity($"{runs[i].Name} bottom", other[i].BottomLuma, reference[i].BottomLuma);
        }
    }

    private static Probe RenderProbe(BackendProbeFixture fixture, ProbeConfig config)
    {
        Probe probe = new Probe();

        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return probe;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return probe;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using TonemapPass tonemap = new TonemapPass(device, shaders, 2);
        if (tonemap.Initialize().IsError)
        {
            return probe;
        }

        using TaaPass taa = new TaaPass(device, shaders);
        if (taa.Initialize().IsError)
        {
            return probe;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null,
            config.UseTonemap ? tonemap : null, null, null, null, null,
            config.TaaEnabled ? taa : null);

        // The per view flag turns the RESOLVE on; this is what tells the frame that motion
        // vectors are needed at all. Without it the forward pass skips them, the resolve finds
        // no velocity to read, and the target it was going to write stays at its clear.
        frame.SetTaa(config.TaaEnabled, 0.97f, 1.25f, 32.0f);

        // The asymmetric scene: a bright white cube ABOVE eye level, which projects into the
        // top half, over a wide dim ground plane below it. Flat bright ambient, so no light has
        // to be placed and nothing depends on one.
        StaticMesh cubeMesh = Primitives.Cube(1.6f);
        StaticMesh planeMesh = Primitives.Plane(24.0f, 24.0f);

        Material cubeMaterial = MaterialPresets.CreatePbr("probe.cube",
            new Float4(1, 1, 1, 1), 0.0f, 0.6f);

        // 18% grey (linear 0.18), written as the sRGB colour it is entered as.
        Material planeMaterial = MaterialPresets.CreatePbr("probe.plane",
            new Float4(0.461f, 0.461f, 0.461f, 1), 0.0f, 0.8f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        if (config.IncludeCube)
        {
            MeshRenderData cube = scene.Add<MeshRenderData>();
            cube.World = Float4x4.Translation(new Float3(0.0f, 2.2f, 0.0f));
            cube.WorldCenter = new Float3(0.0f, 2.2f, 0.0f);
            cube.Mesh = cubeMesh;
            cube.Material = cubeMaterial;
            cube.Category = RenderCategories.Opaque;
        }

        if (config.IncludePlane)
        {
            MeshRenderData plane = scene.Add<MeshRenderData>();
            plane.World = Float4x4.Translation(new Float3(0.0f, -1.0f, 0.0f));
            plane.WorldCenter = new Float3(0.0f, -1.0f, 0.0f);
            plane.Mesh = planeMesh;
            plane.Material = planeMaterial;
            plane.Category = RenderCategories.Opaque;
        }

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0.5f, 7), new Float3(0, 0.5f, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0.5f, 7),
        };

        // The offscreen target the chain resolves into, left in the copy source state for the
        // readback.
        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "probe.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return probe;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return probe;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return probe;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return probe;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
            };

            // The temporal resolve is gated on the per view CONFIG as well as the pass
            // existing.
            settings.Post.TaaEnabled = config.TaaEnabled;
            settings.Post.BloomEnabled = false;

            // The resolve READS motion vectors, and this is the per view flag that asks for
            // them.
            settings.Post.NeedsMotion = config.TaaEnabled;

            // A few frames, since the temporal resolve warms its history even on a still
            // camera.
            int frames = config.TaaEnabled ? 8 : 2;
            for (uint i = 0; i < (uint)frames; i++)
            {
                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return probe;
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

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);

            if (!image.Valid)
            {
                return probe;
            }

            for (uint y = 0; y < Size; y++)
            {
                double row = 0.0;
                for (uint x = 0; x < Size; x++)
                {
                    Span<byte> p = image.At(x, y);
                    row += p[0] + p[1] + p[2];
                }

                if (y < Size / 2)
                {
                    probe.TopLuma += row;
                }
                else
                {
                    probe.BottomLuma += row;
                }
            }

            probe.Valid = true;
            device.WaitIdle();
            return probe;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    /// Every run on one backend, each held to what its scene must look like. Fills `results` so
    /// the caller can compare one backend's numbers against another's.
    private static void ProbeAll(BackendProbeFixture fixture, Probe[] results)
    {
        ProbeRun[] runs = Runs;
        for (int i = 0; i < runs.Length; i++)
        {
            ProbeRun run = runs[i];
            Probe probe = RenderProbe(fixture, run.Config);
            results[i] = probe;
            Assert.True(probe.Valid, $"{fixture.Kind} {run.Name}: the probe rendered");

            if (run.Config.IncludeCube && run.Config.IncludePlane)
            {
                // Both: the small bright cube lights the top half, and the huge dim plane sums
                // to MORE in the bottom, area beating brightness. A flip swaps the two and the
                // dominance inverts.
                Assert.True(probe.TopLuma > 100000.0,
                    $"{fixture.Kind} {run.Name}: top lit");
                Assert.True(probe.BottomLuma > probe.TopLuma * 1.3,
                    $"{fixture.Kind} {run.Name}: the plane dominates below");
            }
            else if (run.Config.IncludeCube)
            {
                // The cube alone, above eye level: ALL of its light is in the top half.
                Assert.True(probe.TopLuma > 100000.0,
                    $"{fixture.Kind} {run.Name}: top lit");
                Assert.True(probe.BottomLuma < probe.TopLuma * 0.05,
                    $"{fixture.Kind} {run.Name}: nothing below");
            }
            else
            {
                // The plane alone: it must RENDER, a winding hack culling it to black, and it
                // must land entirely below, a flip mirroring it up.
                Assert.True(probe.BottomLuma > 100000.0,
                    $"{fixture.Kind} {run.Name}: bottom lit");
                Assert.True(probe.TopLuma < probe.BottomLuma * 0.05,
                    $"{fixture.Kind} {run.Name}: nothing above");
            }
        }
    }

    private static void Parity(string what, double actual, double expected)
    {
        Assert.True(
            System.Math.Abs(actual - expected)
                <= System.Math.Abs(expected) * ParityTolerance,
            $"WebGpu: {what} {actual} is not within {ParityTolerance} of Vulkan's {expected}");
    }

    /// What one run of the chain is configured with.
    private struct ProbeConfig
    {
        public bool TaaEnabled = false;

        /// False sends the raw forward pass straight into the target.
        public bool UseTonemap = true;
        public bool IncludeCube = true;
        public bool IncludePlane = true;

        public ProbeConfig()
        {
        }
    }

    /// One named run of the chain.
    private readonly struct ProbeRun
    {
        public ProbeRun(string name, ProbeConfig config)
        {
            Name = name;
            Config = config;
        }

        public string Name { get; }

        public ProbeConfig Config { get; }
    }

    /// What came back: the brightness summed over each half's rows.
    private struct Probe
    {
        public bool Valid = false;
        public double TopLuma = 0.0;
        public double BottomLuma = 0.0;

        public Probe()
        {
        }
    }
}
