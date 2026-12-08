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

/// Screen-space reflections and GI, proven at the pixel on real devices through the full
/// RenderFrame chain (structural assertions, no golden images).
///  - SSR reach: a mirror floor seen from low above it reflects the WHOLE of a tall pillar
///    twenty metres away, down to where it stands. A ray length tied to the pixel's own depth
///    cut the reflection off near the pillar's base (the reflected ray climbs only as steeply as
///    the view ray came down).
///  - SSGI occlusion: an inside corner under flat ambient darkens toward its edge, where the
///    rays hit the other wall instead of the sky the forward lit it with. A purely additive
///    composite lifted it instead (counting the sky twice).
///  - SSGI albedo: a blue wall beside a red one takes no red bounce (blue reflects none). A unit
///    albedo composite added the red light at full strength and washed the blue out.
public sealed class ScreenSpaceProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AMirrorFloorSeenFromLowReflectsTheWholeOfATallPillar(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        ProbeScene offScene = PillarOverMirror(false);
        ProbeScene onScene = PillarOverMirror(true);

        CapturedImage? off = Render(fixture, offScene);
        CapturedImage? on = Render(fixture, onScene);
        Assert.True((off != null) && off.Valid, $"{kind}: rendered without SSR");
        Assert.True((on != null) && on.Valid, $"{kind}: rendered with SSR");

        uint x = PixelX(offScene.Camera, new Float3(0.0f, 4.0f, -20.0f));
        uint pillar = RedInColumn(off!, x);
        uint withReflection = RedInColumn(on!, x);
        Assert.True(pillar > 10, $"{kind}: the pillar itself is on screen ({pillar} red)");

        // The reflection mirrors the pillar about the floor: as tall as the pillar on screen, so
        // the column holds about twice as much red (less the last rows Fresnel fades). A ray cut
        // at the pixel's depth added none; a fixed hit band let the far reflection break into a
        // dither; the start pixel read as a hit left a gap where the reflection meets the
        // pillar.
        Assert.True(withReflection >= pillar * 18 / 10,
            $"{kind}: red in the pillar's column, SSR off {pillar}, on {withReflection}");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AnInsideCornerDarkensTowardItsEdgeWhereTheBounceReplacesTheSky(
        ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Float4 grey = new Float4(0.5f, 0.5f, 0.5f, 1.0f);
        ProbeScene offScene = Corner(false, grey, grey);
        ProbeScene onScene = Corner(true, grey, grey);

        CapturedImage? off = Render(fixture, offScene);
        CapturedImage? on = Render(fixture, onScene);
        Assert.True((off != null) && off.Valid, $"{kind}: rendered without SSGI");
        Assert.True((on != null) && on.Valid, $"{kind}: rendered with SSGI");

        uint edge = PixelX(offScene.Camera, new Float3(0.0f, 0.0f, 0.0f));
        float litOff = ColumnsMean(off!, edge - 6, edge + 6, 3);
        float litOn = ColumnsMean(on!, edge - 6, edge + 6, 3);

        // The rays near the edge hit the other wall (half as bright as the sky they hide):
        // darker.
        Assert.True(litOn < litOff * 0.97f,
            $"{kind}: corner luma, SSGI off {litOff}, on {litOn}");
    }

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AWallTakesTheBounceTintedByItsOwnAlbedo(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        Float4 red = new Float4(0.9f, 0.05f, 0.05f, 1.0f);
        Float4 blue = new Float4(0.05f, 0.05f, 0.9f, 1.0f);
        ProbeScene offScene = Corner(false, red, blue);
        ProbeScene onScene = Corner(true, red, blue);

        CapturedImage? off = Render(fixture, offScene);
        CapturedImage? on = Render(fixture, onScene);
        Assert.True((off != null) && off.Valid, $"{kind}: rendered without SSGI");
        Assert.True((on != null) && on.Valid, $"{kind}: rendered with SSGI");

        WallColumns(offScene.Camera, true, out uint x0, out uint x1);
        float redOff = ColumnsMean(off!, x0, x1, 0);
        float redOn = ColumnsMean(on!, x0, x1, 0);
        float blueOff = ColumnsMean(off, x0, x1, 2);
        Assert.True(blueOff > 100.0f, $"{kind}: the blue wall is where we look ({blueOff})");

        // Blue reflects almost no red: the red bounce must not tint it (unit albedo added it
        // whole).
        Assert.True(redOn <= redOff + 3.0f,
            $"{kind}: blue wall red channel, SSGI off {redOff}, on {redOn} (blue {blueOff})");
    }

    /// Renders `spec` through the frame chain (forward and tonemap, plus SSR or SSGI when asked;
    /// no TAA, no bloom) and reads the LDR pixels back.
    private static CapturedImage? Render(BackendProbeFixture fixture, ProbeScene spec)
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

        using RenderFrame frame = new RenderFrame(device, registry, 2, null, tonemap);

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

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(spec.Ambient);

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

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "screenspace.probe.target",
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
            settings.Post.SsrEnabled = spec.Ssr;
            settings.Post.SsgiEnabled = spec.Ssgi;

            // The GI history reprojects by the motion vectors.
            settings.Post.NeedsMotion = spec.Ssgi;

            // SSGI's few noisy rays converge over its temporal accumulation on a still camera.
            int frames = spec.Ssgi ? 24 : 2;
            for (uint i = 0; i < (uint)frames; i++)
            {
                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return null;
                }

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
            return image;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    /// The pixel column a world point lands on. X only: the y convention differs per backend,
    /// which the orientation probe owns.
    private static uint PixelX(ViewCamera camera, Float3 world)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f)
            * (camera.View * camera.Projection);
        float ndcX = clip.X / clip.W;
        return (uint)Diligent.Core.Math.Clamp(((ndcX * 0.5f) + 0.5f) * Size, 0.0f, Size - 1);
    }

    private static bool Reddish(ReadOnlySpan<byte> p) =>
        (p[0] > 60) && (p[0] > p[1] * 2) && (p[0] > p[2] * 2);

    /// Red pixels down one column.
    private static uint RedInColumn(CapturedImage image, uint x)
    {
        uint count = 0;
        for (uint y = 0; y < image.Height; y++)
        {
            if (Reddish(image.At(x, y)))
            {
                count++;
            }
        }

        return count;
    }

    /// A mirror floor, a camera half a metre above it looking along it, and a red pillar 8 m
    /// tall twenty metres away. The floor is dark, so what reads red below the pillar is its
    /// reflection.
    private static ProbeScene PillarOverMirror(bool ssr)
    {
        ProbeScene spec = new ProbeScene
        {
            Ssr = ssr,
        };

        Item floor = new Item
        {
            Mesh = Primitives.Plane(200.0f, 200.0f),
            Material = MaterialPresets.CreatePbr("probe.mirror",
                new Float4(0.02f, 0.02f, 0.02f, 1.0f), 0.0f, 0.02f),
            Radius = 150.0f,
        };

        spec.Items.Add(floor);

        Item pillar = new Item
        {
            Mesh = Primitives.Cube(1.0f),
            Material = MaterialPresets.CreatePbr("probe.pillar",
                new Float4(1.0f, 0.05f, 0.05f, 1.0f), 0.0f, 0.9f),
            World = Float4x4.Scale(new Float3(2.0f, 8.0f, 2.0f))
                * Float4x4.Translation(new Float3(0.0f, 4.0f, -20.0f)),
            Center = new Float3(0.0f, 4.0f, -20.0f),
            Radius = 5.0f,
        };

        spec.Items.Add(pillar);

        spec.Camera.View = Float4x4.LookAtRH(new Float3(0, 0.5f, 0), new Float3(0, 0.5f, -1),
            new Float3(0, 1, 0));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 500.0f);
        spec.Camera.Position = new Float3(0, 0.5f, 0);
        return spec;
    }

    /// Two big slabs meeting at a vertical edge (the corner of x >= 0, z >= 0), seen from inside
    /// the corner along its bisector: the edge stands at the screen's centre column, wall X (the
    /// x = 0 slab) to one side and wall Z (the z = 0 slab) to the other. Flat white ambient, no
    /// lights: each wall reads as its albedo, until SSGI.
    private static ProbeScene Corner(bool ssgi, Float4 wallX, Float4 wallZ)
    {
        ProbeScene spec = new ProbeScene
        {
            Ssgi = ssgi,
        };

        Item x = new Item
        {
            Mesh = Primitives.Cube(1.0f),
            Material = MaterialPresets.CreatePbr("probe.wallX", wallX, 0.0f, 0.9f),
            World = Float4x4.Scale(new Float3(0.1f, 8.0f, 8.0f))
                * Float4x4.Translation(new Float3(-0.05f, 0.0f, 4.0f)),
            Center = new Float3(0.0f, 0.0f, 4.0f),
            Radius = 6.0f,
        };

        spec.Items.Add(x);

        Item z = new Item
        {
            Mesh = Primitives.Cube(1.0f),
            Material = MaterialPresets.CreatePbr("probe.wallZ", wallZ, 0.0f, 0.9f),
            World = Float4x4.Scale(new Float3(8.0f, 8.0f, 0.1f))
                * Float4x4.Translation(new Float3(4.0f, 0.0f, -0.05f)),
            Center = new Float3(4.0f, 0.0f, 0.0f),
            Radius = 6.0f,
        };

        spec.Items.Add(z);

        spec.Camera.Position = new Float3(2.5f, 0.0f, 2.5f);
        spec.Camera.View = Float4x4.LookAtRH(spec.Camera.Position, new Float3(0, 0, 0),
            new Float3(0, 1, 0));
        spec.Camera.Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f);
        return spec;
    }

    /// The mean of one channel (or of r+g+b with channel 3) over columns [x0, x1), every row.
    private static float ColumnsMean(CapturedImage image, uint x0, uint x1, int channel)
    {
        double sum = 0.0;
        uint count = 0;
        for (uint x = x0; x < x1; x++)
        {
            for (uint y = 0; y < image.Height; y++)
            {
                Span<byte> p = image.At(x, y);
                sum += (channel < 3) ? p[channel] : p[0] + p[1] + p[2];
                count++;
            }
        }

        return (count > 0) ? (float)(sum / count) : 0.0f;
    }

    /// The columns of one wall beside the edge: from a few pixels off the edge to a quarter
    /// screen.
    private static void WallColumns(ViewCamera camera, bool zWall, out uint x0, out uint x1)
    {
        uint edge = PixelX(camera, new Float3(0.0f, 0.0f, 0.0f));
        uint onWall = PixelX(camera, zWall ? new Float3(1.0f, 0.0f, 0.0f)
            : new Float3(0.0f, 0.0f, 1.0f));

        if (onWall > edge)
        {
            x0 = edge + 3;
            x1 = edge + (Size / 4);
        }
        else
        {
            x0 = edge - (Size / 4);
            x1 = edge - 3;
        }
    }

    private struct Item
    {
        public StaticMesh? Mesh = null;
        public Material? Material = null;
        public Float4x4 World = Float4x4.Identity();
        public Float3 Center = new Float3(0, 0, 0);
        public float Radius = 1.0f;

        public Item()
        {
        }
    }

    /// A probe's scene: its items, the camera and the effects asked for.
    private sealed class ProbeScene
    {
        public List<Item> Items { get; } = [];

        public ViewCamera Camera;

        public Float3 Ambient = new Float3(1.0f, 1.0f, 1.0f);

        public bool Ssr { get; set; }

        public bool Ssgi { get; set; }
    }
}
