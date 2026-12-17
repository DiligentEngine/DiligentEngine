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

/// Each SUBMESH draws with its own material's program, on real devices.
///
/// A card of two submeshes, its left half's slot a PBR material and its right half's slot the
/// `unlit` shader in green, in a scene with no light: each slot drawing its own program, the
/// left half stays dark (PBR, lit by nothing) and the right half shows its green. Every slot
/// used to draw with the mesh's program over the slot's own material group: the right half came
/// out dark, or on WebGPU not at all. Drawn alone, and as an instanced set (a crowd's per slot
/// materials).
public sealed class SubmeshShaderProbeTests
{
    private const uint Size = 96;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void EachSlotDrawsWithItsOwnMaterialsProgramAloneAndInstanced(ProbeBackend kind)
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
        Assert.False(materials.Initialize(device).IsError);

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        using RenderFrame frame = new RenderFrame(device, registry, 2);

        StaticMesh card = SplitCard();
        Material lit = MaterialPresets.CreatePbr("submesh.lit",
            new Float4(0.8f, 0.8f, 0.8f, 1), 0.0f, 0.9f);
        Material green = MaterialPresets.CreateUnlit("submesh.green",
            new Float4(0.1f, 0.9f, 0.1f, 1));

        // SubmeshMaterialCount is a computed property in C# (the span's length), so the count
        // comes with the slots rather than beside them.
        Material?[] slots = [lit, green];
        uint batchKey = SortKeys.BatchKey(card, lit);

        // Drawn alone.
        {
            using ExtractedScene scene = new ExtractedScene();

            // No light: PBR is dark, unlit is its colour.
            scene.SetAmbient(new Float3(0.0f, 0.0f, 0.0f));

            MeshRenderData md = scene.Add<MeshRenderData>();
            md.World = Float4x4.Translation(new Float3(0.0f, 0.0f, -1.5f));
            md.Mesh = card;
            md.Material = lit;
            md.SubmeshMaterials = slots;
            md.RendererId = meshRenderer.RendererId;
            md.Category = RenderCategories.Opaque;
            md.SortBatchKey = batchKey;
            md.WorldCenter = new Float3(0.0f, 0.0f, -1.5f);
            md.WorldRadius = 1.0f;
            md.EntityId = 2;

            Halves halves = Render(fixture, frame, scene);
            Assert.True(halves.Right >= 0, $"{kind}: the card rendered");
            Assert.True(halves.Right > (int)(Size * Size / 8),
                $"{kind}: alone, the right half is its own green ({halves.Right})");
            Assert.True(halves.Left == 0,
                $"{kind}: alone, the left half is PBR, unlit ({halves.Left})");
        }

        // As an instanced set of one.
        {
            Float4x4[] transforms = [Float4x4.Translation(new Float3(0.0f, 0.0f, -1.5f))];
            using ExtractedScene scene = new ExtractedScene();
            scene.SetAmbient(new Float3(0.0f, 0.0f, 0.0f));

            MultiMeshRenderData set = scene.Add<MultiMeshRenderData>();
            set.MultiMesh = true;
            set.Key = 0x5AB5;
            set.Transforms = transforms;
            set.InstanceCount = 1;
            set.UploadCount = 1;
            set.Version = 1;
            set.Mesh = card;
            set.Material = lit;
            set.SubmeshMaterials = slots;
            set.RendererId = meshRenderer.RendererId;
            set.Category = RenderCategories.Opaque;
            set.SortBatchKey = batchKey;
            set.WorldCenter = new Float3(0.0f, 0.0f, -1.5f);
            set.WorldRadius = 1.0f;

            Halves halves = Render(fixture, frame, scene);
            Assert.True(halves.Right >= 0, $"{kind}: the set rendered");
            Assert.True(halves.Right > (int)(Size * Size / 8),
                $"{kind}: instanced, the right half is its own green ({halves.Right})");
            Assert.True(halves.Left == 0,
                $"{kind}: instanced, the left half is PBR, unlit ({halves.Left})");
        }
    }

    /// A set of two PBR slots draws the same picture with its materials' constants in the material
    /// table as with each slot's in a buffer of its own.
    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ASetsSlotsDrawTheSameFromTheMaterialTableAsFromTheirOwnBuffers(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        IDevice device = fixture.Device!;
        using PipelineStateCache psoCache = new PipelineStateCache(fixture.Shaders!, device);
        using MaterialSystem materials = new MaterialSystem();
        Assert.False(materials.Initialize(device).IsError);
        using MeshRenderer meshRenderer = new MeshRenderer(device, fixture.Shaders!, psoCache,
            materials, 2);
        Assert.False(meshRenderer.Initialize().IsError);
        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);
        using RenderFrame frame = new RenderFrame(device, registry, 2);
        fixture.RegisterBufferShader();
        StaticMesh card = SplitCard();

        Halves Draw(string shader, ulong key)
        {
            Float4x4[] transforms =
            [
                Float4x4.Translation(new Float3(0.0f, 0.6f, -2.5f)),
                Float4x4.Translation(new Float3(0.0f, -0.6f, -2.5f)),
            ];
            Material red = MaterialPresets.CreatePbr("submesh.red",
                new Float4(0.9f, 0.1f, 0.1f, 1), 0.0f, 0.9f, shader);
            Material green = MaterialPresets.CreatePbr("submesh.lit green",
                new Float4(0.1f, 0.9f, 0.1f, 1), 0.0f, 0.4f, shader);
            using ExtractedScene scene = new ExtractedScene();
            scene.SetAmbient(new Float3(0.9f, 0.9f, 0.9f));
            MultiMeshRenderData set = scene.Add<MultiMeshRenderData>();
            set.MultiMesh = true;
            set.Key = key;
            set.Transforms = transforms;
            set.InstanceCount = 2;
            set.UploadCount = 2;
            set.Version = 1;
            set.Mesh = card;
            set.Material = red;
            set.SubmeshMaterials = new Material?[] { red, green };
            set.RendererId = meshRenderer.RendererId;
            set.Category = RenderCategories.Opaque;
            set.SortBatchKey = SortKeys.BatchKey(card, red);
            set.WorldCenter = new Float3(0.0f, 0.0f, -2.5f);
            set.WorldRadius = 2.0f;
            Halves halves = Render(fixture, frame, scene);
            Assert.True(meshRenderer.ReadMultiMeshInstanceSet(key, 0,
                out MeshInstanceSetData block));
            Assert.Equal(shader == "forward", block.MaterialRow != 0);
            return halves;
        }

        Halves buffer = Draw(BackendProbeFixture.BufferShader, 0x5AB6);
        Halves table = Draw("forward", 0x5AB7);
        Assert.Equal((int)(Size * Size * 4), buffer.Pixels.Length);
        Assert.Equal(buffer.Pixels.Length, table.Pixels.Length);

        // Each half is its own slot's colour.
        Assert.True(table.Right > (int)(Size * Size / 32), $"{kind}: green right ({table.Right})");
        Assert.Equal(0, table.Left);
        int worst = 0;
        for (int i = 0; i < buffer.Pixels.Length; i++)
        {
            worst = int.Max(worst, int.Abs(buffer.Pixels[i] - table.Pixels[i]));
        }

        Assert.True(worst <= 1, $"{kind}: the table draws another picture ({worst})");
    }

    /// A unit card in the XY plane facing +Z, its left half submesh 0 (slot 0) and its right
    /// half submesh 1 (slot 1).
    private static StaticMesh SplitCard()
    {
        StaticMesh mesh = new StaticMesh();
        const uint White = 0xFFFFFFFF;

        for (int half = 0; half < 2; half++)
        {
            float x0 = (half == 0) ? -0.5f : 0.0f;
            float x1 = x0 + 0.5f;
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x0, -0.5f, 0),
                new Float3(0, 0, 1), new Float2(0, 1), White, new Float4(1, 0, 0, 1)));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x1, -0.5f, 0),
                new Float3(0, 0, 1), new Float2(1, 1), White, new Float4(1, 0, 0, 1)));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x1, 0.5f, 0),
                new Float3(0, 0, 1), new Float2(1, 0), White, new Float4(1, 0, 0, 1)));
            mesh.Vertices.Add(new StaticMeshVertex(new Float3(x0, 0.5f, 0),
                new Float3(0, 0, 1), new Float2(0, 0), White, new Float4(1, 0, 0, 1)));
        }

        // The buffer appends through its own cursor within the count, so the count comes first.
        mesh.Indices.Resize(12);
        for (uint half = 0; half < 2; half++)
        {
            uint a = half * 4;
            mesh.Indices.AddTriangle(a, a + 1, a + 2);
            mesh.Indices.AddTriangle(a, a + 2, a + 3);
        }

        mesh.GenerateTangents();
        mesh.Bounds = AABB.FromCenterExtents(new Float3(0, 0, 0),
            new Float3(0.5f, 0.5f, 0.01f));
        mesh.SubMeshes.Add(new SubMesh(0, 6, 0, PrimitiveType.Triangles));
        mesh.SubMeshes.Add(new SubMesh(6, 6, 1, PrimitiveType.Triangles));
        return mesh;
    }

    /// Renders the scene twice (the second frame's history is its own) and counts the green
    /// pixels in each half.
    private static Halves Render(BackendProbeFixture fixture, RenderFrame frame,
        ExtractedScene scene)
    {
        IDevice device = fixture.Device!;
        Halves halves = new Halves();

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
            Label = "submesh.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return halves;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return halves;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return halves;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return halves;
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
                    return halves;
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

            if (!image.Valid)
            {
                return halves;
            }

            halves.Left = 0;
            halves.Right = 0;
            halves.Pixels = [.. image.Rgba];
            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    Span<byte> p = image.At(x, y);
                    if ((p[1] > 80) && (p[1] > p[0] + 40) && (p[1] > p[2] + 40))
                    {
                        if (x < Size / 2)
                        {
                            halves.Left++;
                        }
                        else
                        {
                            halves.Right++;
                        }
                    }
                }
            }

            return halves;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    /// Green pixels either side of the frame's middle; both -1 when the frame could not be
    /// rendered.
    private struct Halves
    {
        public int Left = -1;
        public int Right = -1;
        public byte[] Pixels = [];

        public Halves()
        {
        }
    }
}
