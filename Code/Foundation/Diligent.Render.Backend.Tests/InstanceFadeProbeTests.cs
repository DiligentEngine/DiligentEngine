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

/// The per instance distance fade at the texel on real devices.
///
/// Three cards of ONE instanced set at three, six and twelve metres under a four to eight metre
/// window. The near one, at a density of one, draws; the middle one sits at a density of a half
/// with a rank of a half and collapses; the far one is past the window. With no window at all,
/// three draw.
///
/// The dissolve is per INSTANCE, at the instance's own distance, which is the seam free
/// replacement for the per chunk fade.
public sealed class InstanceFadeProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void ASetsCardsDissolveByTheirOwnDistanceAndRank(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // No window at all: every card draws.
        uint[]? all = RenderCards(fixture, 0.0f, 0.0f);
        Assert.True(all != null, $"{kind}: the unfaded frame rendered");
        Assert.True(all![0] > 0, $"{kind}: the near card");
        Assert.True(all[1] > 0, $"{kind}: the middle card");
        Assert.True(all[2] > 0, $"{kind}: the far card");

        uint[]? faded = RenderCards(fixture, 4.0f, 8.0f);
        Assert.True(faded != null, $"{kind}: the faded frame rendered");

        // Inside the window, so untouched.
        Assert.True(faded![0] == all[0], $"{kind}: the near card is untouched");

        // A density of a half at a rank of a half: collapsed.
        Assert.True(faded[1] == 0, $"{kind}: the middle card dissolved");

        // And past the window entirely.
        Assert.True(faded[2] == 0, $"{kind}: the far card is gone");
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

    /// The lit pixels in the left, middle and right third of the frame, or null when the frame
    /// could not be built.
    private static uint[]? RenderCards(BackendProbeFixture fixture, float fadeStart,
        float fadeEnd)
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

        StaticMesh card = Card();
        Material material = MaterialPresets.CreatePbr("fade.card",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);

        // The instance order IS the rank order: the near card ranks a sixth, the middle a half
        // and the far five sixths.
        //
        // The Beef pointed Transforms at a stack array; in C# it is a ReadOnlyMemory, which the
        // collector keeps alive for as long as the set holds it.
        Float4x4[] transforms =
        [
            Float4x4.Translation(new Float3(-1.6f, 0.0f, -3.0f)),
            Float4x4.Translation(new Float3(0.0f, 0.0f, -6.0f)),
            Float4x4.Translation(new Float3(3.2f, 0.0f, -12.0f)),
        ];

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        MultiMeshRenderData set = scene.Add<MultiMeshRenderData>();
        set.MultiMesh = true;
        set.Key = 0x7ADE;
        set.Transforms = transforms;
        set.InstanceCount = 3;
        set.UploadCount = 3;
        set.Version = 1;
        set.Mesh = card;
        set.Material = material;
        set.RendererId = meshRenderer.RendererId;
        set.Category = RenderCategories.Opaque;

        // Every producer stamps this at extraction.
        set.SortBatchKey = SortKeys.BatchKey(card, material);
        set.WorldCenter = new Float3(0, 0, -7);
        set.WorldRadius = 10.0f;
        set.FadeStart = fadeStart;
        set.FadeEnd = fadeEnd;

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
            Label = "fade.target",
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

            uint[] columns = [0, 0, 0];
            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    if (image.Luma(x, y) > 30)
                    {
                        columns[System.Math.Min(x * 3 / Size, 2)]++;
                    }
                }
            }

            return columns;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }
}
