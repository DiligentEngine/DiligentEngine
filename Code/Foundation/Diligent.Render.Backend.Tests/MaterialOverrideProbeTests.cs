using System;
using System.Text;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.TestSupport;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// A mesh's own material properties (MeshRenderData.Overrides) on real devices: three cards
/// share one grey material and the middle one overrides its BaseColor. The middle card turns red
/// while its neighbours stay grey (the override is its own, not the material's); a new value (a
/// new version) turns it green; clearing it brings it back to grey, like its neighbours. Over
/// frames on one renderer, so the instance it keeps per mesh and slot is applied again, not
/// rebuilt.
public sealed class MaterialOverrideProbeTests
{
    private const uint Size = 96;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void OneMeshsOwnPropertyChangesItAloneFollowsItsVersionAndClears(ProbeBackend kind)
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
        Material material = MaterialPresets.CreatePbr("override.card",
            new Float4(0.6f, 0.6f, 0.6f, 1), 0.0f, 0.9f);

        MaterialPropertyOverride tint = new MaterialPropertyOverride
        {
            Slot = 0,
            Size = 16,
            Name = "BaseColor",
        };

        // OverrideCount is a computed property in C# (the span's length), so the count comes
        // with the array rather than beside it.
        MaterialPropertyOverride[] overrides = [tint];

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
        MeshRenderData? middle = null;

        for (int i = -1; i <= 1; i++)
        {
            Float3 at = new Float3(1.15f * i, 0.0f, -3.0f);
            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = Float4x4.Translation(at);
            data.Mesh = card;
            data.Material = material;
            data.RendererId = meshRenderer.RendererId;
            data.Category = RenderCategories.Opaque;

            // The three would batch.
            data.SortBatchKey = SortKeys.BatchKey(card, material);
            data.WorldCenter = at;
            data.WorldRadius = 1.0f;
            data.EntityId = (ulong)(i + 2);
            if (i == 0)
            {
                middle = data;
            }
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
            Label = "override.target",
        };

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.RGBA8Unorm,
        };

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target));
        Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
            out TextureViewHandle targetView));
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

        ulong submitted = 0;

        // Two frames (both in flight slots), then the image.
        Float3[]? Render()
        {
            for (uint i = 0; i < 2; i++)
            {
                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                settings.TargetCurrentState = (submitted == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;
                frame.Begin(encoder!, (uint)(submitted % 2));
                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                submitted++;
                queue.Submit(buffers, fence!, submitted);
                _ = fence!.Wait(submitted, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            CapturedImage image = RhiTestSupport.Readback(device, target, Size, Size);
            return image.Valid ? Measure(image) : null;
        }

        // Red, for the middle card alone.
        overrides[0].Value = new Float4(0.9f, 0.05f, 0.05f, 1.0f);
        middle!.Overrides = overrides;
        middle.OverrideVersion = 1;
        Float3[]? red = Render();
        Assert.True(red != null, $"{kind}: the red frame rendered, every card lit");

        string redReport = $"{kind}: red frame thirds{Describe(red!)}";
        Assert.True(Grey(red[0]) && Grey(red[2]), redReport);
        Assert.True(red[1].X > red[1].Y * 3.0f, redReport);

        // A new value (a new version): green.
        overrides[0].Value = new Float4(0.05f, 0.9f, 0.05f, 1.0f);
        middle.OverrideVersion = 2;
        Float3[]? green = Render();
        Assert.True(green != null, $"{kind}: the green frame rendered, every card lit");

        string greenReport = $"{kind}: green frame thirds{Describe(green!)}";
        Assert.True(green[1].Y > green[1].X * 3.0f, greenReport);
        Assert.True(Grey(green[0]), greenReport);

        // Cleared: grey, as its neighbours.
        middle.Overrides = default;
        middle.OverrideVersion = 3;
        Float3[]? cleared = Render();
        Assert.True(cleared != null, $"{kind}: the cleared frame rendered, every card lit");

        string clearedReport = $"{kind}: cleared frame thirds{Describe(cleared!)}";
        Assert.True(Grey(cleared[1]), clearedReport);
        Assert.True(System.Math.Abs(cleared[1].X - cleared[0].X) < 8.0f, clearedReport);

        // Two scenes in one frame, their middle cards on one entity handle, red in one and green
        // in the other at the same version: the override instances were keyed by entity and slot
        // alone, so the second scene drew the first's red.
        using ExtractedScene other = new ExtractedScene();
        other.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));
        MeshRenderData? otherMiddle = null;

        for (int i = -1; i <= 1; i++)
        {
            Float3 at = new Float3(1.15f * i, 0.0f, -3.0f);
            MeshRenderData data = other.Add<MeshRenderData>();
            data.World = Float4x4.Translation(at);
            data.Mesh = card;
            data.Material = material;
            data.RendererId = meshRenderer.RendererId;
            data.Category = RenderCategories.Opaque;
            data.SortBatchKey = SortKeys.BatchKey(card, material);
            data.WorldCenter = at;
            data.WorldRadius = 1.0f;
            data.EntityId = (ulong)(i + 2);
            data.Scene = 2;
            if (i == 0)
            {
                otherMiddle = data;
            }
        }

        foreach (RenderData? item in scene.Items)
        {
            if (item is MeshRenderData mesh)
            {
                mesh.Scene = 1;
            }
        }

        MaterialPropertyOverride[] greenOverrides = [tint];
        greenOverrides[0].Value = new Float4(0.05f, 0.9f, 0.05f, 1.0f);
        overrides[0].Value = new Float4(0.9f, 0.05f, 0.05f, 1.0f);
        middle.Overrides = overrides;
        middle.OverrideVersion = 7;
        otherMiddle!.Overrides = greenOverrides;
        otherMiddle.OverrideVersion = 7;

        Assert.True(device.CreateTexture(textureDesc).TryGetValue(
            out TextureHandle otherTarget));
        Assert.True(device.CreateTextureView(otherTarget, viewDesc).TryGetValue(
            out TextureViewHandle otherView));

        ViewSettings otherSettings = settings;
        otherSettings.TargetTexture = otherTarget;

        for (uint i = 0; i < 2; i++)
        {
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            settings.TargetCurrentState = ResourceState.CopySrc;
            otherSettings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                : ResourceState.CopySrc;
            frame.Begin(encoder!, (uint)(submitted % 2));
            _ = frame.AddView(scene, camera, settings, targetView, TextureFormat.RGBA8Unorm,
                Size, Size);
            _ = frame.AddView(other, camera, otherSettings, otherView,
                TextureFormat.RGBA8Unorm, Size, Size);
            frame.End();

            ICommandBuffer[] buffers = [encoder.Finish()];
            submitted++;
            queue.Submit(buffers, fence!, submitted);
            _ = fence!.Wait(submitted, ulong.MaxValue);
            pool.DestroyEncoder(ref encoder);
        }

        CapturedImage firstImage = RhiTestSupport.Readback(device, target, Size, Size);
        CapturedImage secondImage = RhiTestSupport.Readback(device, otherTarget, Size, Size);
        Float3[]? first = firstImage.Valid ? Measure(firstImage) : null;
        Float3[]? second = secondImage.Valid ? Measure(secondImage) : null;
        Assert.True((first != null) && (second != null), $"{kind}: both scenes rendered");

        string twoReport = $"{kind}: first{Describe(first!)} second{Describe(second!)}";

        // The first scene's card: red.
        Assert.True(first[1].X > first[1].Y * 3.0f, twoReport);

        // The second's: green, its own.
        Assert.True(second[1].Y > second[1].X * 3.0f, twoReport);

        device.WaitIdle();

        device.DestroyTextureView(ref otherView);
        device.DestroyTexture(ref otherTarget);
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

    /// The mean colour of each third's lit pixels (left, middle and right card), or null when a
    /// third has none.
    private static Float3[]? Measure(CapturedImage image)
    {
        Float3[] mean = [new Float3(0, 0, 0), new Float3(0, 0, 0), new Float3(0, 0, 0)];
        uint[] count = [0, 0, 0];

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
                mean[c] += new Float3(p[0], p[1], p[2]);
                count[c]++;
            }
        }

        for (int c = 0; c < 3; c++)
        {
            if (count[c] == 0)
            {
                return null;
            }

            mean[c] *= 1.0f / count[c];
        }

        return mean;
    }

    /// Grey: its channels within a few steps of each other.
    private static bool Grey(Float3 c) =>
        (System.Math.Abs(c.X - c.Y) < 8.0f) && (System.Math.Abs(c.Y - c.Z) < 8.0f)
        && (c.X > 40.0f);

    private static string Describe(Float3[] thirds)
    {
        StringBuilder into = new StringBuilder();
        foreach (Float3 c in thirds)
        {
            _ = into.Append($" ({c.X:F0}, {c.Y:F0}, {c.Z:F0})");
        }

        return into.ToString();
    }
}
