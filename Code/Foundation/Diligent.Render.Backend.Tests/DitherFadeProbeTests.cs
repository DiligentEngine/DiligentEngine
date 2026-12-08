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

/// A mesh's dithered fade (MeshRenderData.Fade, the cutaway's knob) on real devices: it thins
/// the mesh's pixels by a screen door pattern.
///
/// Three cards side by side, solid, faded a half and faded out, with a solid card behind the
/// faded out one. The solid card is untouched, the half faded one keeps about half its pixels,
/// and the faded out one draws none and hides none of the card behind it, so it stayed out of
/// the depth prepass too. The two faded cards share one instanced draw, each with its own fade;
/// drawn apart (each its own material), each is a lone draw by the single path, which thins them
/// the same.
public sealed class DitherFadeProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void AFadedMeshThinsByItsFadeAndHidesNothingWhenFadedOut(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // Every card solid, none in front on the right.
        uint[]? solid = RenderCards(fixture, 0.0f, -1.0f);
        Assert.True(solid != null, $"{kind}: the solid frame rendered");
        Assert.True((solid![0] > 0) && (solid[1] > 0) && (solid[2] > 0),
            $"{kind}: every card draws");

        uint[]? faded = RenderCards(fixture, 0.5f, 1.0f);
        Assert.True(faded != null, $"{kind}: the faded frame rendered");

        string report = $"{kind}: lit thirds solid {solid[0]} {solid[1]} {solid[2]}, "
            + $"faded {faded![0]} {faded[1]} {faded[2]}";

        // The solid card: untouched.
        Assert.True(faded[0] == solid[0], report);

        // Half faded: half of every 4x4 cell, so very nearly half the card.
        Assert.True(faded[1] * 10 >= solid[1] * 4, report);
        Assert.True(faded[1] * 10 <= solid[1] * 6, report);

        // Faded out: none of its pixels, and the card behind shows whole (no prepass depth).
        Assert.True(faded[2] == solid[2], report);

        // Each a lone draw (the single path): thinned exactly as in the shared instanced draw.
        uint[]? apart = RenderCards(fixture, 0.5f, 1.0f, true);
        Assert.True(apart != null, $"{kind}: the apart frame rendered");

        string apartReport = $"{report}, apart {apart![0]} {apart[1]} {apart[2]}";
        Assert.True(apart[0] == faded[0], apartReport);
        Assert.True(apart[1] == faded[1], apartReport);
        Assert.True(apart[2] == faded[2], apartReport);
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
    /// could not be built. The cards stand at three metres: solid on the left, `middleFade` in
    /// the middle, `rightFade` on the right (none when negative), and a wider solid card six
    /// metres away behind the right one. `apart`: the middle and right cards each have a
    /// material of their own, so neither batches.
    private static uint[]? RenderCards(BackendProbeFixture fixture, float middleFade,
        float rightFade, bool apart = false)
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
        Material material = MaterialPresets.CreatePbr("dither.card",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);
        Material middleMaterial = MaterialPresets.CreatePbr("dither.middle",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);
        Material rightMaterial = MaterialPresets.CreatePbr("dither.right",
            new Float4(0.9f, 0.9f, 0.9f, 1), 0.0f, 0.9f);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
        ulong nextEntity = 1;

        void Add(Float3 at, float scale, float fade, Material mat)
        {
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Scale(new Float3(scale, scale, scale))
                * Float4x4.Translation(at);
            data.Mesh = card;
            data.Material = mat;
            data.Fade = fade;
            data.RendererId = meshRenderer.RendererId;

            // As extraction routes it: a faded opaque mesh draws Masked, out of the prepass.
            data.Category = (fade > 0.0f) ? RenderCategories.Masked
                : RenderCategories.Opaque;
            data.SortBatchKey = SortKeys.BatchKey(card, mat);
            data.WorldCenter = at;
            data.WorldRadius = scale;
            data.EntityId = nextEntity++;
        }

        Add(new Float3(-1.15f, 0.0f, -3.0f), 1.0f, 0.0f, material);
        Add(new Float3(0.0f, 0.0f, -3.0f), 1.0f, middleFade,
            apart ? middleMaterial : material);
        if (rightFade >= 0.0f)
        {
            Add(new Float3(1.15f, 0.0f, -3.0f), 1.0f, rightFade,
                apart ? rightMaterial : material);
        }

        Add(new Float3(2.3f, 0.0f, -6.0f), 1.6f, 0.0f, material);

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
