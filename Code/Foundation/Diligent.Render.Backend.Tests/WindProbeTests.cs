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

/// The WIND vertex sway at the texel on real devices.
///
/// A tall card whose material's Wind group is on is rendered at two frame times: its top rows,
/// where the height mask is one, shift sideways between them, while its bottom rows, below the
/// root and so at a mask of nought, do not; on PBR and on Phong, the wind being an effect with a
/// block of its own, so any shader that declares WIND sways. The same card whose group's
/// Strength is nought renders identically at both times, the variant never being selected.
public sealed class WindProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ACardsTipsSwayWithTheFrameTimeAndItsRootsStay(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // The engine's Wind table, as the shader system serves it from wind.hlsli: what a
        // material built in code takes its group from.
        ShaderEffect? wind = fixture.Shaders!.EffectForFlag(ShaderFlags.Wind);
        Assert.True(wind != null, $"{kind}: the shader system serves the Wind effect");

        StaticMesh card = SegmentedCard(16);

        Material pbr = MaterialPresets.CreatePbr("wind.card",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);
        Material phong = MaterialPresets.CreatePhong("wind.phong",
            new Float4(0.9f, 0.9f, 0.9f, 1), new Float4(0, 0, 0, 1));

        // Each one's twin with its group's gate at nought.
        Material stillPbr = MaterialPresets.CreatePbr("still.card",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);
        Material stillPhong = MaterialPresets.CreatePhong("still.phong",
            new Float4(0.9f, 0.9f, 0.9f, 1), new Float4(0, 0, 0, 1));

        Material[] windies = [pbr, phong];
        Material[] stills = [stillPbr, stillPhong];

        // Phong sways as PBR does: the block is the effect's, whatever the material's layout.
        for (int i = 0; i < 2; i++)
        {
            Material windy = windies[i];
            windy.AddEffectGroup(wind!);
            stills[i].AddEffectGroup(wind!);

            // A metre of sway, which is around eighteen texels at this framing.
            windy.SetDefaultFloat("Wind.Strength", 1.0f);
            windy.SetDefaultFloat("Wind.Speed", 1.0f);

            // Full at the card's top edge.
            windy.SetDefaultFloat("Wind.Height", 2.0f);
            ProbeCard(fixture, kind, card, windy, stills[i]);
        }
    }

    /// A one by four metre card in the XY plane with `rows` rows of vertices, its local y
    /// running from -2 to +2.
    ///
    /// The height mask is per VERTEX, so the rows below y nought carry no mask and stay put
    /// while the ones above sway. A two triangle quad would instead interpolate the top
    /// vertices' sway all the way down.
    private static StaticMesh SegmentedCard(uint rows)
    {
        StaticMesh mesh = new StaticMesh();
        const uint White = 0xFFFFFFFF;

        for (uint r = 0; r <= rows; r++)
        {
            float t = (float)r / rows;
            float y = -2.0f + (4.0f * t);
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(-0.5f, y, 0.0f),
                new Float3(0, 0, 1), new Float2(0.0f, 1.0f - t), White,
                new Float4(1, 0, 0, 1)));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(0.5f, y, 0.0f),
                new Float3(0, 0, 1), new Float2(1.0f, 1.0f - t), White,
                new Float4(1, 0, 0, 1)));
        }

        // The buffer appends through its own cursor within the count, so the count comes first.
        mesh.Indices.Resize(rows * 6);
        for (uint r = 0; r < rows; r++)
        {
            uint a = r * 2;
            mesh.Indices.AddTriangle(a, a + 1, a + 3);
            mesh.Indices.AddTriangle(a, a + 3, a + 2);
        }

        mesh.GenerateTangents();
        mesh.Bounds = AABB.FromCenterExtents(new Float3(0, 0, 0),
            new Float3(0.5f, 2.0f, 0.01f));
        mesh.SubMeshes.Add(new SubMesh(0, (int)mesh.IndexCount, 0, PrimitiveType.Triangles));
        return mesh;
    }

    /// Renders the card twice at one frame time and reads the target back.
    ///
    /// Twice because the second frame is the one whose previous time equals its own: nothing in
    /// the image then depends on which ring slot it landed in.
    ///
    /// Null means the frame could not be built.
    private static Capture? RenderCard(BackendProbeFixture fixture, StaticMesh card,
        Material material, float time)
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

        using RenderFrame frame = new RenderFrame(device, registry, 2);

        // The card six metres in front of the camera, its centre at local y nought, so the top
        // half carries the height mask and the bottom half none.
        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        MeshRenderData data = scene.Add<MeshRenderData>();
        data.World = Float4x4.Translation(new Float3(0.0f, 0.0f, -6.0f));
        data.WorldCenter = new Float3(0.0f, 0.0f, -6.0f);
        data.WorldRadius = 3.0f;
        data.Mesh = card;
        data.Material = material;
        data.Category = RenderCategories.Opaque;

        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, 0),
            FarZ = 100.0f,
        };

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "wind.target",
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

                // The same clock both frames, so the previous time equals this one and the sway
                // holds still across the pair.
                frame.SetTime(time);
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

            if (!image.Valid)
            {
                return null;
            }

            Capture capture = new Capture();
            capture.Pixels.AddRange(image.Rgba);

            for (uint y = 0; y < Size; y++)
            {
                int leftmost = -1;
                for (uint x = 0; x < Size; x++)
                {
                    if ((image.Luma(x, y) > 30) && (leftmost < 0))
                    {
                        leftmost = (int)x;
                    }
                }

                capture.Leftmost.Add(leftmost);
            }

            return capture;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    private static void ProbeCard(BackendProbeFixture fixture, ProbeBackend kind,
        StaticMesh card, Material windy, Material still)
    {
        Capture? a = RenderCard(fixture, card, windy, 0.0f);
        Capture? b = RenderCard(fixture, card, windy, 1.5f);
        Assert.True((a != null) && (b != null),
            $"{kind} {windy.ShaderName}: the windy card rendered");

        // The card's rows, y downward: it spans the middle of the frame. The top quarter of its
        // lit rows are tips and the bottom quarter roots.
        int first = -1;
        int last = -1;
        for (int y = 0; y < (int)Size; y++)
        {
            if ((a!.Leftmost[y] >= 0) && (b!.Leftmost[y] >= 0))
            {
                if (first < 0)
                {
                    first = y;
                }

                last = y;
            }
        }

        Assert.True(first >= 0, $"{kind} {windy.ShaderName}: the card is lit");

        // A four metre card fills most of the frame's height.
        Assert.True((last - first) > 40,
            $"{kind} {windy.ShaderName}: the card fills the frame");

        int span = last - first;
        bool tipsMoved = false;
        bool rootsMoved = false;

        // The screen's top is the card's local plus y.
        for (int y = first; y <= first + (span / 4); y++)
        {
            tipsMoved |= a!.Leftmost[y] != b!.Leftmost[y];
        }

        // And its bottom is below local y nought, where the mask is nought.
        for (int y = last - (span / 4); y <= last; y++)
        {
            rootsMoved |= a!.Leftmost[y] != b!.Leftmost[y];
        }

        Assert.True(tipsMoved, $"{kind} {windy.ShaderName}: the tips sway with the clock");
        Assert.True(!rootsMoved, $"{kind} {windy.ShaderName}: the roots stay put");

        // A material whose strength is nought never selects the variant, so the clock reaches
        // nothing and the two frames are identical.
        Capture? c = RenderCard(fixture, card, still, 0.0f);
        Capture? d = RenderCard(fixture, card, still, 1.5f);
        Assert.True((c != null) && (d != null),
            $"{kind} {windy.ShaderName}: the still card rendered");
        Assert.True(c!.Pixels.Count == d!.Pixels.Count,
            $"{kind} {windy.ShaderName}: the same image size");

        bool identical = true;
        for (int i = 0; i < c.Pixels.Count; i++)
        {
            identical &= c.Pixels[i] == d.Pixels[i];
        }

        Assert.True(identical,
            $"{kind} {windy.ShaderName}: a still material renders the same at both times");

        // And its roots sit where the windy card's roots sit, the root rows being the same
        // geometry unmoved.
        Assert.True(c.Leftmost[last] == a!.Leftmost[last],
            $"{kind} {windy.ShaderName}: the roots share a column");
    }

    /// One rendered frame: the pixels, and the leftmost lit column of each row, which is what
    /// moves when the card sways.
    private sealed class Capture
    {
        public List<byte> Pixels { get; } = [];

        /// Nought or above is the column; below nought means the row is dark.
        public List<int> Leftmost { get; } = [];
    }
}
