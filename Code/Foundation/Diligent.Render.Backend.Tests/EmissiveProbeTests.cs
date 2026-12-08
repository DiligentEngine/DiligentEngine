using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.Shaders;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// A material's glow on real devices, in a scene with no light at all: one whose EmissiveColor
/// is set and that has no emissive texture glows its colour (glTF: emission is factor times
/// texture, the texture white when absent), and one with the default black EmissiveColor stays
/// black. Three cards: plain, glowing orange, glowing orange at twice the intensity.
///
/// An unbound emissive map used to be black, so every glow authored as a colour alone (each
/// glTF emissive factor the importer copies into EmissiveColor) never showed.
public sealed class EmissiveProbeTests
{
    private const uint Size = 96;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AColourAloneGlowsWithoutAnEmissiveTextureAndBlackStaysDark(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError, $"{kind}: materials");

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError, $"{kind}: mesh renderer");

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using RenderFrame frame = new RenderFrame(device, registry, 2);

        StaticMesh card = Card();
        Material plain = MaterialPresets.CreatePbr("emissive.plain",
            new Float4(0.6f, 0.6f, 0.6f, 1), 0.0f, 0.9f);
        Material glow = MaterialPresets.CreatePbr("emissive.glow",
            new Float4(0.6f, 0.6f, 0.6f, 1), 0.0f, 0.9f);

        // sRGB, intensity in w.
        glow.SetDefaultColor("EmissiveColor", new Float4(1.0f, 0.5f, 0.2f, 0.5f));

        Material bright = MaterialPresets.CreatePbr("emissive.bright",
            new Float4(0.6f, 0.6f, 0.6f, 1), 0.0f, 0.9f);
        bright.SetDefaultColor("EmissiveColor", new Float4(1.0f, 0.5f, 0.2f, 1.0f));

        using ExtractedScene scene = new ExtractedScene();

        // No light: only what glows shows.
        scene.SetAmbient(new Float3(0.0f, 0.0f, 0.0f));

        Material[] cardMaterials = [plain, glow, bright];
        for (int i = -1; i <= 1; i++)
        {
            Float3 at = new Float3(1.15f * i, 0.0f, -3.0f);
            Material material = cardMaterials[i + 1];
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Translation(at);
            data.Mesh = card;
            data.Material = material;
            data.RendererId = meshRenderer.RendererId;
            data.Category = RenderCategories.Opaque;

            // The OBJECT overload, where the Beef took each one's address through
            // Internal.UnsafeCastToPtr: SortKeys has one for exactly this.
            data.SortBatchKey = SortKeys.BatchKey(card, material);
            data.WorldCenter = at;
            data.WorldRadius = 1.0f;
            data.EntityId = (ulong)(i + 2);
        }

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
            Label = "emissive.target",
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
            _ = frame.AddView(scene, camera, settings, targetView, TextureFormat.RGBA8Unorm,
                Size, Size);
            frame.End();

            ICommandBuffer[] buffers = [encoder.Finish()];
            queue.Submit(buffers, fence!, (ulong)i + 1);
            _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
            pool.DestroyEncoder(ref encoder);
        }

        CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
        device.WaitIdle();
        Assert.True(image.Valid, $"{kind}: read back");

        // Lit pixels per third: none for the plain card, the glowing ones orange.
        uint[] lit = [0, 0, 0];
        Float3[] sum = [new Float3(0, 0, 0), new Float3(0, 0, 0), new Float3(0, 0, 0)];

        for (uint y = 0; y < Size; y++)
        {
            for (uint x = 0; x < Size; x++)
            {
                Span<byte> p = image.At(x, y);
                if (p[0] + p[1] + p[2] <= 30)
                {
                    continue;
                }

                uint c = System.Math.Min(x * 3 / Size, 2);
                lit[c]++;
                sum[c] += new Float3(p[0], p[1], p[2]);
            }
        }

        string report = $"{kind}: lit thirds {lit[0]} {lit[1]} {lit[2]}";

        // A black EmissiveColor in the dark: nothing.
        Assert.True(lit[0] == 0, report);

        // A glow authored as a colour alone shows.
        Assert.True((lit[1] > 0) && (lit[2] > 0), report);

        Float3 glowMean = sum[1] * (1.0f / lit[1]);
        Float3 brightMean = sum[2] * (1.0f / lit[2]);
        string colours = $"{report}, glow mean ({glowMean.X}, {glowMean.Y}, {glowMean.Z}), "
            + $"bright red {brightMean.X}";

        // Its colour: orange.
        Assert.True(glowMean.X > glowMean.Z * 2.0f, colours);

        // Twice the intensity, brighter.
        Assert.True(brightMean.X > glowMean.X, colours);

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroyTextureView(ref targetView);
        device.DestroyTexture(ref target);
    }

    /// A unit card in the XY plane facing plus Z, toward a camera looking down minus Z.
    private static StaticMesh Card()
    {
        StaticMesh mesh = new StaticMesh();
        const uint White = 0xFFFFFFFF;
        Float3 n = new Float3(0, 0, 1);
        Float4 t = new Float4(1, 0, 0, 1);

        mesh.Vertices.Add(new StaticMeshVertex(new Float3(-0.5f, -0.5f, 0), n,
            new Float2(0, 1), White, t));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0.5f, -0.5f, 0), n,
            new Float2(1, 1), White, t));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(0.5f, 0.5f, 0), n,
            new Float2(1, 0), White, t));
        mesh.Vertices.Add(new StaticMeshVertex(new Float3(-0.5f, 0.5f, 0), n,
            new Float2(0, 0), White, t));

        // The buffer appends through its own cursor within the count, so the count comes first.
        mesh.Indices.Resize(6);
        mesh.Indices.AddTriangle(0, 1, 2);
        mesh.Indices.AddTriangle(0, 2, 3);
        mesh.GenerateTangents();
        mesh.Bounds = AABB.FromCenterExtents(new Float3(0, 0, 0),
            new Float3(0.5f, 0.5f, 0.01f));
        mesh.SubMeshes.Add(new SubMesh(0, 6, 0, PrimitiveType.Triangles));
        return mesh;
    }
}
