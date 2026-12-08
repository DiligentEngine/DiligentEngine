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

/// Ambient occlusion, TAA, SSR and SSGI under an orthographic camera, at the pixel on real
/// devices through the whole frame chain. Each once assumed a perspective eye (a divide by view
/// depth, a view vector to the eye, a perspective depth linearization or march), so an
/// orthographic view ran without them.
/// - AO: an inside corner seen through an orthographic camera takes the occlusion a nearly
///   orthographic perspective view of it takes, GTAO and SSAO both.
/// - SSR and SSGI: a mirror floor's reflection and a corner's bounce, as a nearly orthographic
///   perspective view of them shows.
/// - TAA: a still orthographic view settles on what it shows without TAA, its slanted edge
///   antialiased and nothing else changed: the jitter in the row an orthographic projection
///   needs (a constant shift, not one that grows with depth) and its linear depth in the
///   disocclusion test.
public sealed class OrthographicProbeTests
{
    private const uint Size = 128;

    private readonly ITestOutputHelper m_output;

    public OrthographicProbeTests(ITestOutputHelper output) => m_output = output;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void GtaoOccludesACornerAsANearlyOrthographicPerspectiveViewDoes(
        ProbeBackend kind) => ProbeAo(kind, AoMode.GTAO);

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void SsaoOccludesACornerAsANearlyOrthographicPerspectiveViewDoes(
        ProbeBackend kind) => ProbeAo(kind, AoMode.SSAO);

    /// A still orthographic view under TAA settles on what it shows without it.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AStillOrthographicViewUnderTaaSettlesOnWhatItShowsWithoutIt(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // A red wall and a blue one: the edge between them is what the jitter antialiases.
        Spec spec = new Spec
        {
            Coloured = true,
        };

        CapturedImage? still = Render(fixture, spec);
        spec.Taa = true;
        CapturedImage? resolved = Render(fixture, spec);
        Assert.True((still != null) && (resolved != null), $"{kind}: the corner rendered");

        double diff = 0.0;

        // A pixel the history blacked out (a NaN, or a rejection gone wrong).
        uint lost = 0;

        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                Span<byte> a = still!.At(x, y);
                Span<byte> b = resolved!.At(x, y);
                int la = a[0] + a[1] + a[2];
                int lb = b[0] + b[1] + b[2];
                for (int c = 0; c < 3; c++)
                {
                    diff += System.Math.Abs(a[c] - b[c]);
                }

                if ((la > 100) && (lb < 20))
                {
                    lost++;
                }
            }
        }

        float meanDiff = (float)(diff / (Size * Size));
        m_output.WriteLine($"{kind}: orthographic TAA mean colour difference {meanDiff}, "
            + $"pixels lost {lost}");

        Assert.True(lost == 0, $"{kind}: {lost} pixels lost");

        // The jittered samples average back to the still image but for the slanted edge, which
        // they antialias (so TAA ran). A jitter that grew with depth (row 2 under orthographic,
        // 30 m back: thirty times the shift) smeared the edge over many pixels.
        Assert.True(meanDiff > 0.1f, $"{kind}: TAA ran ({meanDiff})");
        Assert.True(meanDiff < 4.0f, $"{kind}: the edge stays put ({meanDiff})");
    }

    /// The reflection mirrors the pillar about the floor, adding about as much red again, as it
    /// does in the nearly orthographic perspective view. Before, the march divided an
    /// orthographic view's x and y by its depth and stepped 1/depth along a ray whose depth is
    /// linear on screen.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void SsrReflectsAPillarInAMirrorFloorAsANearlyOrthographicPerspectiveViewDoes(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float ortho = MeasureSsr(fixture, false, out uint orthoPillar);
        float reference = MeasureSsr(fixture, true, out uint perspectivePillar);
        m_output.WriteLine($"{kind}: red with SSR on over off, orthographic {ortho} (pillar "
            + $"{orthoPillar} px), perspective {reference} (pillar {perspectivePillar} px)");

        Assert.True(orthoPillar > 40, $"{kind}: the pillar is on screen ({orthoPillar})");
        Assert.True(ortho > 1.5f, $"{kind}: its reflection is there ({ortho})");
        Assert.True(System.Math.Abs(ortho - reference) < 0.15f,
            $"{kind}: {ortho} against {reference}");
    }

    /// The rays at the inside corner's edge hit the other wall (half as bright as the sky they
    /// hide), darkening it as much as in the nearly orthographic perspective view.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void SsgiDarkensACornerAsANearlyOrthographicPerspectiveViewDoes(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        float ortho = MeasureSsgi(fixture, false);
        float reference = MeasureSsgi(fixture, true);
        m_output.WriteLine($"{kind}: corner edge with SSGI on over off, orthographic {ortho}, "
            + $"perspective {reference}");

        Assert.True(ortho < 0.97f, $"{kind}: the bounce darkens the edge ({ortho})");
        Assert.True(System.Math.Abs(ortho - reference) < 0.03f,
            $"{kind}: {ortho} against {reference}");
    }

    /// Two slabs meeting at a vertical edge (the corner of x and z at or above nought), seen from
    /// inside the corner along its bisector through an orthographic camera 4 m tall and 30 m
    /// back: the edge stands at the screen's centre column, a wall to each side. Flat white
    /// ambient, no lights. Or, with Pillar, a mirror floor and a red pillar 8 m tall twenty
    /// metres off, seen from 60 m back, tipped 20 degrees down so the floor shows, through an
    /// orthographic camera 16 m tall: the floor is dark, so what reads red below the pillar is
    /// its reflection. Rendered through forward and tonemap, plus AO, TAA, SSR or SSGI when
    /// asked; null when the frame could not be built.
    private static CapturedImage? Render(BackendProbeFixture fixture, Spec spec)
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

        using AoPass ao = new AoPass(device, shaders);
        if (ao.Initialize().IsError)
        {
            return null;
        }

        using TaaPass taa = new TaaPass(device, shaders);
        if (taa.Initialize().IsError)
        {
            return null;
        }

        using SsrPass ssr = new SsrPass(device, shaders);
        if (ssr.Initialize().IsError)
        {
            return null;
        }

        using SsgiPass ssgi = new SsgiPass(device, shaders);
        if (ssgi.Initialize().IsError)
        {
            return null;
        }

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap, null,
            null, null, null, spec.Taa ? taa : null, ao);

        if (spec.Ssr)
        {
            SsrParams parameters = new SsrParams
            {
                // One frame's trace, not an accumulation still settling.
                Temporal = false,
            };

            frame.SetSsr(ssr);
            frame.SetSsrParams(true, parameters);
        }

        if (spec.Ssgi)
        {
            frame.SetSsgi(ssgi);
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material wallX = MaterialPresets.CreatePbr("probe.wallX",
            spec.Coloured ? new Float4(0.8f, 0.05f, 0.05f, 1.0f)
                : new Float4(0.5f, 0.5f, 0.5f, 1.0f), 0.0f, 0.9f);
        Material wallZ = MaterialPresets.CreatePbr("probe.wallZ",
            spec.Coloured ? new Float4(0.05f, 0.05f, 0.8f, 1.0f)
                : new Float4(0.5f, 0.5f, 0.5f, 1.0f), 0.0f, 0.9f);
        StaticMesh plane = Primitives.Plane(200.0f, 200.0f);
        Material mirror = MaterialPresets.CreatePbr("probe.mirror",
            new Float4(0.02f, 0.02f, 0.02f, 1.0f), 0.0f, 0.02f);
        Material red = MaterialPresets.CreatePbr("probe.pillar",
            new Float4(1.0f, 0.05f, 0.05f, 1.0f), 0.0f, 0.9f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
        ulong nextEntity = 1;

        void AddDraw(StaticMesh mesh, Float4x4 world, Float3 center, float radius,
            Material material)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();

            // TAA keeps each draw's previous world by its entity.
            data.EntityId = nextEntity++;
            data.World = world;
            data.WorldCenter = center;
            data.WorldRadius = radius;
            data.Mesh = mesh;
            data.Material = material;
            data.Category = RenderCategories.Opaque;
        }

        ViewCamera camera = new ViewCamera();

        if (spec.Pillar)
        {
            AddDraw(plane, Float4x4.Identity(), new Float3(0, 0, 0), 150.0f, mirror);
            AddDraw(cube, Float4x4.Scale(new Float3(2.0f, 8.0f, 2.0f))
                * Float4x4.Translation(new Float3(0.0f, 4.0f, -20.0f)),
                new Float3(0.0f, 4.0f, -20.0f), 5.0f, red);

            Float3 at = new Float3(0.0f, 0.0f, -20.0f);
            float pitch = 20.0f * 3.14159265f / 180.0f;
            camera.Position = at + (new Float3(0.0f, (float)System.Math.Sin(pitch),
                (float)System.Math.Cos(pitch)) * 60.0f);
            camera.View = Float4x4.LookAtRH(camera.Position, at, new Float3(0, 1, 0));

            // The same 16 m at the pillar either way: seen from 60 m, about 15 degrees.
            camera.Projection = spec.Perspective
                ? Float4x4.PerspectiveFovRH(2.0f * Diligent.Core.Math.Atan2(8.0f, 60.0f),
                    1.0f, 0.1f, 200.0f)
                : Float4x4.OrthographicRH(16.0f, 16.0f, 0.1f, 200.0f);
            camera.FarZ = 200.0f;
        }
        else
        {
            AddDraw(cube, Float4x4.Scale(new Float3(0.1f, 8.0f, 8.0f))
                * Float4x4.Translation(new Float3(-0.05f, 0.0f, 4.0f)),
                new Float3(0.0f, 0.0f, 4.0f), 6.0f, wallX);
            AddDraw(cube, Float4x4.Scale(new Float3(8.0f, 8.0f, 0.1f))
                * Float4x4.Translation(new Float3(4.0f, 0.0f, -0.05f)),
                new Float3(4.0f, 0.0f, 0.0f), 6.0f, wallZ);

            camera.Position = Diligent.Core.Math.Normalized(new Float3(1.0f, 0.0f, 1.0f))
                * 30.0f;

            // Rolled a little when coloured, so the edge between the walls runs slanted across
            // the pixel centres (a pixel aligned edge gives a half pixel jitter nothing to
            // antialias).
            Float3 up = spec.Coloured
                ? Diligent.Core.Math.Normalized(new Float3(0.12f, 1.0f, -0.12f))
                : new Float3(0, 1, 0);
            camera.View = Float4x4.LookAtRH(camera.Position, new Float3(0, 0, 0), up);

            // The same 4 m at the edge either way: seen from 30 m, about 7.6 degrees.
            camera.Projection = spec.Perspective
                ? Float4x4.PerspectiveFovRH(2.0f * Diligent.Core.Math.Atan2(2.0f, 30.0f),
                    1.0f, 0.1f, 100.0f)
                : Float4x4.OrthographicRH(4.0f, 4.0f, 0.1f, 100.0f);
            camera.FarZ = 100.0f;
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "orthographic.probe.target",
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
            settings.Post.AoMode = (uint)spec.Ao;
            settings.Post.AoStrength = 1.0f;
            settings.Post.TaaEnabled = spec.Taa;
            settings.Post.SsrEnabled = spec.Ssr;
            settings.Post.SsgiEnabled = spec.Ssgi;

            // SSGI's history reprojects too.
            settings.Post.NeedsMotion = spec.Taa || spec.Ssgi;

            // TAA and SSGI settle over their history on a still camera.
            uint frames = (spec.Taa || spec.Ssgi) ? 24u : 2u;
            for (uint i = 0; i < frames; i++)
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
            return image.Valid ? image : null;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    /// Mean r+g+b over columns [x0, x1), every row.
    private static float ColumnsMean(CapturedImage image, uint x0, uint x1)
    {
        double sum = 0.0;
        uint n = 0;
        for (uint x = x0; x < x1; x++)
        {
            for (uint y = 0; y < image.Height; y++)
            {
                Span<byte> p = image.At(x, y);

                // Widened first: a byte sum wraps at 256.
                sum += p[0] + p[1] + p[2];
                n++;
            }
        }

        return (n > 0) ? (float)(sum / n) : 0.0f;
    }

    private static bool Reddish(ReadOnlySpan<byte> p) =>
        (p[0] > 60) && (p[0] > p[1] * 2) && (p[0] > p[2] * 2);

    /// Red pixels in the centre columns, where the pillar and its reflection stand.
    private static uint RedInCentre(CapturedImage image)
    {
        uint count = 0;
        for (uint x = (Size / 2) - 2; x < (Size / 2) + 2; x++)
        {
            for (uint y = 0; y < image.Height; y++)
            {
                if (Reddish(image.At(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// How much AO takes off the edge and the open wall, on over off.
    private static void MeasureAo(BackendProbeFixture fixture, AoMode mode, bool perspective,
        out float edge, out float open, out float edgeOff)
    {
        edge = 0.0f;
        open = 0.0f;
        edgeOff = 0.0f;

        Spec spec = new Spec
        {
            Perspective = perspective,
        };

        CapturedImage? off = Render(fixture, spec);
        spec.Ao = mode;
        CapturedImage? on = Render(fixture, spec);
        Assert.True((off != null) && (on != null), $"{fixture.Kind}: the corner rendered");

        uint middle = Size / 2;
        edgeOff = ColumnsMean(off!, middle - 4, middle + 4);
        edge = ColumnsMean(on!, middle - 4, middle + 4)
            / System.Math.Max(edgeOff, 1.0f);

        // The open wall, well over an AO radius (0.5 m, about 11 pixels here) from the edge.
        float openOff = ColumnsMean(off, 4, middle - 32)
            + ColumnsMean(off, middle + 32, Size - 4);
        float openOn = ColumnsMean(on, 4, middle - 32)
            + ColumnsMean(on, middle + 32, Size - 4);
        open = openOn / System.Math.Max(openOff, 1.0f);
    }

    /// The orthographic view against a perspective one that is nearly orthographic (the same 4 m
    /// across at the edge, seen from 30 m): the same occlusion. Before, the passes divided an
    /// orthographic view's x and y by its 30 m depth, and their samples landed in the wrong place
    /// (SSAO) or a pixel away (GTAO's radius).
    private void ProbeAo(ProbeBackend kind, AoMode mode)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        MeasureAo(fixture, mode, false, out float edge, out float open, out float edgeOff);
        MeasureAo(fixture, mode, true, out float referenceEdge, out float referenceOpen,
            out _);

        m_output.WriteLine($"{kind} {mode}: AO on/off at the edge {edge} (perspective "
            + $"{referenceEdge}), on the open wall {open} (perspective {referenceOpen})");

        Assert.True(edgeOff > 100.0f, $"{kind}: the walls are where we look");
        Assert.True(edge < 0.99f, $"{kind}: the corner occludes itself");

        // Tight: the fixed passes match to 0.0015 (GTAO) and 0.0001 (SSAO), and an orthographic
        // flag forced off misses by 0.017 (SSAO) and 0.039 (GTAO).
        Assert.True(System.Math.Abs(edge - referenceEdge) < 0.005f,
            $"{kind} {mode}: the edge {edge} against {referenceEdge}");
        Assert.True(System.Math.Abs(open - referenceOpen) < 0.06f,
            $"{kind} {mode}: the open wall {open} against {referenceOpen}");
    }

    /// The red down the pillar's columns, SSR on over off, and the pillar's own red.
    private static float MeasureSsr(BackendProbeFixture fixture, bool perspective,
        out uint pillar)
    {
        pillar = 0;

        Spec spec = new Spec
        {
            Pillar = true,
            Perspective = perspective,
        };

        CapturedImage? off = Render(fixture, spec);
        spec.Ssr = true;
        CapturedImage? on = Render(fixture, spec);
        Assert.True((off != null) && (on != null), $"{fixture.Kind}: the pillar rendered");

        pillar = RedInCentre(off!);
        return (float)RedInCentre(on!) / System.Math.Max(pillar, 1);
    }

    /// The corner's edge, SSGI on over off.
    private static float MeasureSsgi(BackendProbeFixture fixture, bool perspective)
    {
        Spec spec = new Spec
        {
            Perspective = perspective,
        };

        CapturedImage? off = Render(fixture, spec);
        spec.Ssgi = true;
        CapturedImage? on = Render(fixture, spec);
        Assert.True((off != null) && (on != null), $"{fixture.Kind}: the corner rendered");

        uint middle = Size / 2;
        return ColumnsMean(on!, middle - 6, middle + 6)
            / System.Math.Max(ColumnsMean(off!, middle - 6, middle + 6), 1.0f);
    }

    private struct Spec
    {
        public AoMode Ao;
        public bool Taa;
        public bool Ssr;
        public bool Ssgi;
        public bool Perspective;
        public bool Coloured;

        /// The pillar over a mirror floor rather than the corner.
        public bool Pillar;
    }
}
