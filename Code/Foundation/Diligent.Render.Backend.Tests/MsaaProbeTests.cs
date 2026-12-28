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

/// Scene pass multisampling, accepted on a real device.
///
/// Two properties, both STRUCTURAL: that four samples fill a silhouette with partial coverage
/// pixels a single sample cannot produce, and that the resolve still composes with the post
/// stack, each of which reads the RESOLVED single sampled buffers under multisampling.
public sealed class MsaaProbeTests
{
    private const uint Size = 128;

    private readonly ITestOutputHelper m_output;

    public MsaaProbeTests(ITestOutputHelper output) => m_output = output;

    /// EVERY backend, because the resolve is a backend feature: Vulkan resolves in the pass and
    /// WebGPU through a resolveTarget, and only running all of them holds them to one property.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void FourSamplesProduceEdgeCoverageThatOneDoesNot(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        if (!Has4xMsaa(fixture.Device!))
        {
            Assert.Skip($"{kind}: no four sample colour and depth");
            return;
        }

        CapturedImage? at1x = RenderMsaa(fixture, new MsaaConfig { Samples = 1 });
        CapturedImage? at4x = RenderMsaa(fixture, new MsaaConfig { Samples = 4 });

        Assert.True((at1x != null) && at1x.Valid);
        Assert.True((at4x != null) && at4x.Valid);

        uint max1x = MaxLuma(at1x!);
        uint max4x = MaxLuma(at4x!);
        uint fringe1x = CountEdgeFringe(at1x, max1x);
        uint fringe4x = CountEdgeFringe(at4x, max4x);

        // The cube has to actually render, as a clearly lit solid, at both counts.
        Assert.True(max1x > 300, $"{kind}: the cube renders at one sample");
        Assert.True(max4x > 300, $"{kind}: the cube renders at four");

        // The property being accepted: four samples fill the silhouette with partial coverage
        // pixels that the hard edged single sampled image, every pixel wholly cube or wholly
        // background, simply does not have.
        Assert.True(fringe4x > fringe1x * 3, $"{kind}: four samples soften the silhouette");
        Assert.True(fringe4x > 40, $"{kind}: and over a real span of it");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void TheResolveComposesWithThePostStack(ProbeBackend kind)
    {
        // Each of these reads the RESOLVED single sampled buffers under multisampling, so this
        // guards the rebinding that makes that work: each still has to render a sane lit image.
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        if (!Has4xMsaa(fixture.Device!))
        {
            Assert.Skip($"{kind}: no four sample colour and depth");
            return;
        }

        EffectRun[] runs =
        [
            new EffectRun("fxaa", new MsaaConfig { Samples = 4, Fxaa = true }),
            new EffectRun("ao", new MsaaConfig { Samples = 4, AoMode = 1 }),
            new EffectRun("taa", new MsaaConfig { Samples = 4, Taa = true }),
            new EffectRun("ssr", new MsaaConfig { Samples = 4, Ssr = true }),
        ];

        foreach (EffectRun run in runs)
        {
            CapturedImage? image = RenderMsaa(fixture, run.Config);
            Assert.True((image != null) && image.Valid, $"{kind} {run.Name}: rendered");

            uint max = MaxLuma(image!);
            uint lit = image.CountWhere(static (rgba) => rgba[0] + rgba[1] + rgba[2] > 100);

            // The effect composed with the resolve without breaking it: the cube is still a
            // clearly lit solid over a real area, and the values are sane rather than
            // overflowed.
            Assert.True(max > 300, $"{kind} {run.Name}: lit");
            Assert.True(max <= 765, $"{kind} {run.Name}: not overflowed");
            Assert.True(lit > 200, $"{kind} {run.Name}: covers an area");
        }
    }

    /// A flat surface has NO ambient occlusion: a floor seen at a grazing angle comes out as
    /// bright with SSAO, and with GTAO, as with AO off.
    ///
    /// SSAO compared each sample's scene depth against the CENTRE pixel and drew its kernel from
    /// a sphere, so an oblique floor's own depth gradient read as occlusion and the darkening
    /// moved with the camera.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AFlatSurfaceIsNotSelfOccluded(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        CapturedImage? off = RenderMsaa(fixture, new MsaaConfig { ObliquePlane = true });
        Assert.True((off != null) && off.Valid, $"{kind}: the plane rendered");

        uint unoccluded = MeanLuma(off!, 32, 32, 96, 96);
        Assert.True(unoccluded > 100,
            $"{kind}: the plane fills the probe region and is lit");

        EffectRun[] runs =
        [
            new EffectRun("gtao", new MsaaConfig { AoMode = 1, ObliquePlane = true }),
            new EffectRun("ssao", new MsaaConfig { AoMode = 2, ObliquePlane = true }),
        ];

        foreach (EffectRun run in runs)
        {
            CapturedImage? image = RenderMsaa(fixture, run.Config);
            Assert.True((image != null) && image.Valid, $"{kind} {run.Name}: rendered");

            uint lit = MeanLuma(image!, 32, 32, 96, 96);

            // Within two percent of the unoccluded surface: a plane never occludes itself.
            // Measured here at 521 against 524 fixed, and 506 with the kernel left as a full
            // sphere, so the band separates those with room on both sides. A five percent band
            // would not, this scene darkening little. The per sample comparison moves it by one
            // unit, which no band could separate: the hemisphere half is what this probe guards.
            // GTAO sits at 523 throughout.
            Assert.True(lit * 100 >= unoccluded * 98,
                $"{kind} {run.Name}: flat surface mean luma {lit} against {unoccluded} with AO "
                + "off");
        }
    }

    /// One side of a split screen takes the AO its view takes drawn alone: a box sunk into the
    /// oblique slab, drawn in the right half of the target, against the same view drawn into a
    /// target that size. AO mapped the whole texture's uv through the view's projection, so the
    /// half's surfaces reconstructed at the wrong place and the crease's occlusion moved and
    /// stretched.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void OneSideOfASplitScreenTakesTheAoItsViewTakesDrawnAlone(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        CapturedImage? noAo = RenderMsaa(fixture, new MsaaConfig
        {
            ObliquePlane = true,
            HalfWidthTarget = true,
            SunkBox = true,
        });

        Assert.True((noAo != null) && noAo.Valid, $"{kind}: rendered without AO");

        EffectRun[] runs =
        [
            new EffectRun("gtao", new MsaaConfig
            {
                AoMode = 1,
                ObliquePlane = true,
                RightHalf = true,
                SunkBox = true,
            }),
            new EffectRun("ssao", new MsaaConfig
            {
                AoMode = 2,
                ObliquePlane = true,
                RightHalf = true,
                SunkBox = true,
            }),
        ];

        foreach (EffectRun run in runs)
        {
            CapturedImage? split = RenderMsaa(fixture, run.Config);
            MsaaConfig aloneConfig = run.Config;
            aloneConfig.RightHalf = false;
            aloneConfig.HalfWidthTarget = true;
            CapturedImage? alone = RenderMsaa(fixture, aloneConfig);
            Assert.True((split != null) && split.Valid && (alone != null) && alone.Valid,
                $"{kind} {run.Name}: rendered");

            ulong difference = 0;
            ulong darkened = 0;
            uint count = 0;

            for (uint y = 4; y + 4 < Size; y++)
            {
                for (uint x = 4; x + 4 < Size / 2; x++)
                {
                    uint a = split!.Luma((Size / 2) + x, y);
                    uint b = alone!.Luma(x, y);
                    uint c = noAo!.Luma(x, y);
                    difference += (a > b) ? a - b : b - a;
                    darkened += (c > b) ? c - b : 0u;
                    count++;
                }
            }

            double meanDifference = (double)difference / count;
            double meanDarkening = (double)darkened / count;
            m_output.WriteLine($"[ao-split] {kind} {run.Name}: split against alone "
                + $"{meanDifference:F2}, AO darkening {meanDarkening:F2}");

            Assert.True(meanDarkening > 1.0,
                $"{kind} {run.Name}: the crease is occluded ({meanDarkening}), so there is AO "
                + "to compare");
            Assert.True(meanDifference < meanDarkening * 0.15,
                $"{kind} {run.Name}: the split side takes the same AO ({meanDifference} "
                + $"against {meanDarkening})");
        }
    }

    /// A flat lit rotated cube on black through the whole chain, read back.
    private static CapturedImage? RenderMsaa(BackendProbeFixture fixture, MsaaConfig config)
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

        using MsaaResolvePass msaaResolve = new MsaaResolvePass(device, shaders);
        if (msaaResolve.Initialize().IsError)
        {
            return null;
        }

        using TaaPass taa = new TaaPass(device, shaders);
        if (taa.Initialize().IsError)
        {
            return null;
        }

        using FxaaPass fxaa = new FxaaPass(device, shaders, 2);
        if (fxaa.Initialize().IsError)
        {
            return null;
        }

        using AoPass ao = new AoPass(device, shaders);
        if (ao.Initialize().IsError)
        {
            return null;
        }

        using SsrPass ssr = new SsrPass(device, shaders);
        if (ssr.Initialize().IsError)
        {
            return null;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap, null,
            null, null, null, config.Taa ? taa : null, (config.AoMode != 0) ? ao : null,
            config.Fxaa ? fxaa : null);
        frame.SetMsaaResolve(msaaResolve);

        if (config.Ssr)
        {
            frame.SetSsr(ssr);
            frame.SetSsrParams(true, new SsrParams());
        }

        // A bright white cube, ROTATED so its silhouette runs diagonally: long edges are a clear
        // coverage signal. Flat bright ambient, so no light has to be placed.
        StaticMesh cubeMesh = Primitives.Cube(2.2f);
        Material cubeMaterial = MaterialPresets.CreatePbr("msaa.cube",
            new Float4(1, 1, 1, 1), 0.0f, 0.6f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        MeshRenderData cube = scene.Add<MeshRenderData>();

        // The slab is 40 by 0.2 by 40, tilted 0.35 radians about X and pushed back to z = -8, so
        // its top face spans the view with its normal about seventy degrees off the view
        // direction.
        cube.World = config.ObliquePlane
            ? Float4x4.Scale(new Float3(40.0f, 0.2f, 40.0f)) * Float4x4.RotationX(0.35f)
                * Float4x4.Translation(new Float3(0, 0, -8))
            : Float4x4.RotationY(0.6f) * Float4x4.RotationX(0.5f);
        cube.WorldCenter = config.ObliquePlane ? new Float3(0.0f, 0.0f, -8.0f)
            : new Float3(0.0f, 0.0f, 0.0f);
        cube.WorldRadius = config.ObliquePlane ? 30.0f : 2.0f;
        cube.Mesh = cubeMesh;
        cube.Material = cubeMaterial;
        cube.Category = RenderCategories.Opaque;

        if (config.SunkBox)
        {
            MeshRenderData sunk = scene.Add<MeshRenderData>();
            sunk.World = Float4x4.RotationY(0.5f) * Float4x4.RotationX(0.35f)
                * Float4x4.Translation(new Float3(0.0f, 0.0f, -8.0f));
            sunk.WorldCenter = new Float3(0.0f, 0.0f, -8.0f);
            sunk.WorldRadius = 2.0f;
            sunk.Mesh = cubeMesh;
            sunk.Material = cubeMaterial;
            sunk.Category = RenderCategories.Opaque;
        }

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 6), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f,
                (config.RightHalf || config.HalfWidthTarget) ? 0.5f : 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 6),
        };

        uint targetWidth = config.HalfWidthTarget ? Size / 2 : Size;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = targetWidth,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "msaa.probe.target",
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
            settings.Post.TaaEnabled = config.Taa;
            settings.Post.FxaaEnabled = config.Fxaa;
            settings.Post.SsrEnabled = config.Ssr;
            settings.Post.AoMode = config.AoMode;

            // At full strength, so the occlusion the split side is compared by stands well clear
            // of the rounding to bytes.
            settings.Post.AoStrength = 1.0f;

            // The temporal resolve and a temporal reflection both read motion vectors.
            settings.Post.NeedsMotion = config.Taa || config.Ssr;
            settings.Post.MsaaSamples = (byte)config.Samples;

            if (config.RightHalf)
            {
                settings.ViewportX = (int)(Size / 2);
                settings.ViewportY = 0;
                settings.ViewportWidth = Size / 2;
                settings.ViewportHeight = Size;
            }

            // The temporal resolve warms its history over a few frames even on a still camera.
            int frames = config.Taa ? 8 : 2;
            for (uint i = 0; i < (uint)frames; i++)
            {
                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return null;
                }

                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;

                frame.Begin(encoder!, i % 2);
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, targetWidth, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, targetWidth, Size);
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

    private static uint MaxLuma(CapturedImage image)
    {
        uint max = 0;
        for (uint y = 0; y < image.Height; y++)
        {
            for (uint x = 0; x < image.Width; x++)
            {
                max = System.Math.Max(max, image.Luma(x, y));
            }
        }

        return max;
    }

    /// The partial coverage pixels: brightness strictly BETWEEN the background and the solid
    /// cube.
    ///
    /// The band is relative to the image's OWN maximum, so it isolates the silhouette's fringe
    /// whatever the tone map decided white should be: the solid cube sits near the top of the
    /// range and the background near the bottom, and both are excluded.
    private static uint CountEdgeFringe(CapturedImage image, uint maxLuma)
    {
        uint low = maxLuma * 15 / 100;
        uint high = maxLuma * 85 / 100;

        return image.CountWhere((rgba) =>
        {
            uint luma = (uint)(rgba[0] + rgba[1] + rgba[2]);
            return (luma > low) && (luma < high);
        });
    }

    private static bool Has4xMsaa(IDevice device) =>
        (device.MaxColorDepthSampleCount >= 4) && device.SupportsSampleCount(4);

    /// The mean luminance over a rectangle, which is what a flat surface's brightness is
    /// measured by: a maximum would miss a uniform darkening.
    private static uint MeanLuma(CapturedImage image, uint x0, uint y0, uint x1, uint y1)
    {
        ulong sum = 0;
        for (uint y = y0; y < y1; y++)
        {
            for (uint x = x0; x < x1; x++)
            {
                sum += image.Luma(x, y);
            }
        }

        return (uint)(sum / ((x1 - x0) * (y1 - y0)));
    }

    private struct MsaaConfig
    {
        public uint Samples = 1;
        public bool Taa = false;
        public bool Fxaa = false;
        public bool Ssr = false;

        /// Nought is off, one GTAO, two SSAO.
        public uint AoMode = 0;

        /// A large thin slab tilted so its top face crosses the whole view at a grazing angle, a
        /// floor seen from just above it, in place of the small rotated cube: the flat surface AO
        /// probe. Thin, so the camera at z=6 is never inside it.
        public bool ObliquePlane = false;

        /// Draw the view into the right half of the target only (one side of a split screen),
        /// with a projection for that half's aspect.
        public bool RightHalf = false;

        /// A target half as wide (the half's view drawn alone, to compare a split side against).
        public bool HalfWidthTarget = false;

        /// A box sunk into the oblique slab: the crease around it is what AO darkens.
        public bool SunkBox = false;

        public MsaaConfig()
        {
        }
    }

    private readonly struct EffectRun
    {
        public EffectRun(string name, MsaaConfig config)
        {
            Name = name;
            Config = config;
        }

        public string Name { get; }

        public MsaaConfig Config { get; }
    }
}
