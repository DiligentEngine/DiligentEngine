using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.Shaders;
using Xunit;

namespace Diligent.Render.Backend.Tests;

/// GPU picking proven at the texel on real devices, through the FULL frame chain: the pick
/// system's cropped id pass, the graph copy, and the ring retired readback.
///
/// - A near cube over a far cube at the centre: the near one answers, by its own depth test,
///   with its entity index AND generation.
/// - Three identical cubes side by side, one instanced run: each column answers its own id, the
///   ids read at SV_InstanceID being per instance, not per run.
/// - A MultiMesh set of two cubes: both answer the set's one entity (its InstanceSet's id, the
///   pick part of the set's offsets carrying ids nought).
/// - A pixel where nothing is drawn answers with no hits: the clear is nothing.
/// - A rect over the whole view answers every entity once.
/// - A second request on the same view in the same frame is answered independently.
public sealed class PickProbeTests
{
    private const uint Size = 128;

    [Theory]
    [InlineData(ProbeBackend.Vulkan)]
    [InlineData(ProbeBackend.WebGpu)]
    [InlineData(ProbeBackend.Dx12)]
    public void EntityIdsUnderAPixelAndARectNearWinsInstancesDistinct(ProbeBackend kind)
    {
        using BackendProbeFixture fixture = new BackendProbeFixture(kind);
        if (!fixture.Ready)
        {
            Assert.Skip(fixture.NotReady());
            return;
        }

        // A near red cube, entity 7 generation 3, over a far big blue cube, entity 200
        // generation 1, at the centre; three identical grey cubes, one instanced run of the
        // same mesh and material, in a row below.
        Material red = MaterialPresets.CreatePbr("pick.red", new Float4(1, 0, 0, 1), 0.0f,
            0.9f);
        Material blue = MaterialPresets.CreatePbr("pick.blue", new Float4(0, 0, 1, 1), 0.0f,
            0.9f);
        Material grey = MaterialPresets.CreatePbr("pick.grey",
            new Float4(0.5f, 0.5f, 0.5f, 1), 0.0f, 0.9f);
        StaticMesh nearMesh = Primitives.Cube(0.6f);
        StaticMesh farMesh = Primitives.Cube(3.0f);
        StaticMesh rowMesh = Primitives.Cube(1.2f);

        List<Item> items = [];
        items.Add(Cube(nearMesh, 0.6f, new Float3(0, 0, -3.0f), red, 7, 3));
        items.Add(Cube(farMesh, 3.0f, new Float3(0, 0, -8.0f), blue, 200, 1));

        Float3[] rowAt =
        [
            new Float3(-2.4f, -3.2f, -7.0f),
            new Float3(0.0f, -3.2f, -7.0f),
            new Float3(2.4f, -3.2f, -7.0f),
        ];

        for (uint k = 0; k < 3; k++)
        {
            items.Add(Cube(rowMesh, 1.2f, rowAt[k], grey, 30 + k, 2));
        }

        // A MultiMesh set of two cubes, entity 50 generation 4, in a row above: one entity for
        // both.
        Float3[] setAt =
        [
            new Float3(-1.6f, 3.2f, -7.0f),
            new Float3(1.6f, 3.2f, -7.0f),
        ];

        Item set = Cube(rowMesh, 3.0f, new Float3(0.0f, 3.2f, -7.0f), grey, 50, 4);
        set.Instances.Add(Float4x4.Translation(setAt[0]));
        set.Instances.Add(Float4x4.Translation(setAt[1]));
        items.Add(set);

        ViewCamera camera = Camera();

        List<Probe> probes =
        [
            // 0: centre.
            new Probe(new PickRect((int)(Size / 2), (int)(Size / 2), 1, 1)),

            // 1: the far cube only.
            new Probe(new PickRect((int)(Size / 2), (int)((Size / 2) - 20), 1, 1)),

            // 2, 3, 4: row left, middle and right.
            new Probe(PixelRect(camera, rowAt[0])),
            new Probe(PixelRect(camera, rowAt[1])),
            new Probe(PixelRect(camera, rowAt[2])),

            // 5: nothing.
            new Probe(new PickRect(1, 1, 1, 1)),

            // 6: everything.
            new Probe(new PickRect(0, 0, Size, Size)),

            // 7: the centre again.
            new Probe(new PickRect((int)(Size / 2), (int)(Size / 2), 1, 1)),

            // 8, 9: the set's first and second instance.
            new Probe(PixelRect(camera, setAt[0])),
            new Probe(PixelRect(camera, setAt[1])),
        ];

        Assert.True(RenderAndPick(fixture, items, camera, probes), $"{kind}: rendered");

        for (int i = 0; i < probes.Count; i++)
        {
            Assert.True(probes[i].Answered, $"{kind} probe {i}: answered");
            Assert.True(probes[i].Result.Rendered, $"{kind} probe {i}: rendered");
        }

        Assert.True(HitIs(probes[0].Result, 7, 3),
            $"{kind}: the near cube, with its generation");
        Assert.True(HitIs(probes[1].Result, 200, 1),
            $"{kind}: the far cube shows around the near one");
        Assert.True(HitIs(probes[2].Result, 30, 2),
            $"{kind}: each instance of the run answers itself");
        Assert.True(HitIs(probes[3].Result, 31, 2), $"{kind}: row middle");
        Assert.True(HitIs(probes[4].Result, 32, 2), $"{kind}: row right");
        Assert.True(probes[5].Result.Hits.Count == 0,
            $"{kind}: a corner nothing reached");
        Assert.True(probes[6].Result.Hits.Count == 6,
            $"{kind}: every entity once (the set is one)");
        Assert.True(Contains(probes[6].Result, 7, 3), $"{kind}: rect has the near cube");
        Assert.True(Contains(probes[6].Result, 200, 1), $"{kind}: rect has the far cube");
        Assert.True(Contains(probes[6].Result, 30, 2), $"{kind}: rect has row left");
        Assert.True(Contains(probes[6].Result, 31, 2), $"{kind}: rect has row middle");
        Assert.True(Contains(probes[6].Result, 32, 2), $"{kind}: rect has row right");
        Assert.True(Contains(probes[6].Result, 50, 4), $"{kind}: rect has the set");
        Assert.True(HitIs(probes[7].Result, 7, 3),
            $"{kind}: two requests, one frame, both answered");
        Assert.True(HitIs(probes[8].Result, 50, 4),
            $"{kind}: both instances of the set answer its entity");
        Assert.True(HitIs(probes[9].Result, 50, 4),
            $"{kind}: the set's second instance");
    }

    private static Item Cube(StaticMesh mesh, float radius, Float3 at, Material material,
        uint index, uint generation) => new Item
        {
            Mesh = mesh,
            Material = material,
            World = Float4x4.Translation(at),
            Center = at,
            Radius = radius,
            EntityIndex = index,
            Generation = generation,
        };

    private static ViewCamera Camera() => new ViewCamera
    {
        View = Float4x4.LookAtRH(new Float3(0, 0, 0), new Float3(0, 0, -1),
            new Float3(0, 1, 0)),
        Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
        Position = new Float3(0, 0, 0),
        FarZ = 100.0f,
    };

    /// The view pixel, y down, a world point lands on.
    private static PickRect PixelRect(ViewCamera camera, Float3 world)
    {
        Float4 clip = new Float4(world.X, world.Y, world.Z, 1.0f) * camera.ViewProjection;
        float ndcX = clip.X / clip.W;
        float ndcY = clip.Y / clip.W;
        float px = Diligent.Core.Math.Clamp(((ndcX * 0.5f) + 0.5f) * Size, 0.0f, Size - 1);
        float py = Diligent.Core.Math.Clamp((0.5f - (ndcY * 0.5f)) * Size, 0.0f, Size - 1);
        return new PickRect((int)px, (int)py, 1, 1);
    }

    /// Renders the scene for four frames with the probes requested before the first, and
    /// collects each probe's answer as it lands, on the ring retire two frames on.
    private static bool RenderAndPick(BackendProbeFixture fixture, List<Item> items,
        ViewCamera camera, List<Probe> probes)
    {
        IDevice device = fixture.Device!;
        ShaderSystem shaders = fixture.Shaders!;

        using PipelineStateCache psoCache = new PipelineStateCache(shaders, device);
        using MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            return false;
        }

        using MeshRenderer meshRenderer = new MeshRenderer(device, shaders, psoCache,
            materials, 2);
        if (meshRenderer.Initialize().IsError)
        {
            return false;
        }

        RendererRegistry registry = new RendererRegistry();
        registry.Register(meshRenderer);

        // Declared BEFORE the frame, so disposed after it: the readback buffers outlive the
        // graph.
        using PickSystem pick = new PickSystem(device);

        using RenderFrame frame = new RenderFrame(device, registry, 2);
        frame.SetPick(pick);

        using ExtractedScene scene = new ExtractedScene();
        scene.SetAmbient(new Float3(1.0f, 1.0f, 1.0f));

        foreach (Item item in items)
        {
            if (item.Instances.Count != 0)
            {
                MultiMeshRenderData multi = scene.Add<MultiMeshRenderData>();
                multi.MultiMesh = true;
                multi.Key = 0x51C0 + item.EntityIndex;
                multi.Transforms = item.Instances.ToArray();
                multi.InstanceCount = (uint)item.Instances.Count;
                multi.UploadCount = (uint)item.Instances.Count;
                multi.Version = 1;
                multi.Mesh = item.Mesh;
                multi.Material = item.Material;
                multi.RendererId = meshRenderer.RendererId;
                multi.Category = RenderCategories.Opaque;

                // Every producer stamps this at extraction.
                multi.SortBatchKey = SortKeys.BatchKey(item.Mesh, item.Material);
                multi.WorldCenter = item.Center;
                multi.WorldRadius = item.Radius;
                multi.EntityId = EntityTag.Pack(item.EntityIndex, item.Generation);
                continue;
            }

            MeshRenderData data = scene.Add<MeshRenderData>();
            data.World = item.World;
            data.WorldCenter = item.Center;
            data.WorldRadius = item.Radius;
            data.Mesh = item.Mesh;
            data.Material = item.Material;
            data.Category = RenderCategories.Opaque;
            data.EntityId = EntityTag.Pack(item.EntityIndex, item.Generation);
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = Size,
            Height = Size,
            Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            Label = "pick.target",
        };

        if (!device.CreateTexture(textureDesc).TryGetValue(out TextureHandle target))
        {
            return false;
        }

        try
        {
            if (!device.CreateTextureView(target, new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            }).TryGetValue(out TextureViewHandle targetView))
            {
                return false;
            }

            if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool))
            {
                return false;
            }

            if (!device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                return false;
            }

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            // The Beef keyed the viewport by the address of a local; in C# ViewportKey is an
            // object, so any instance of one serves as that identity.
            object viewportKey = new object();

            ViewSettings settings = new ViewSettings
            {
                Clear = ClearColor.Black,
                TargetTexture = target,
                TargetFinalState = ResourceState.CopySrc,
                ViewportKey = viewportKey,
            };

            settings.Post.TaaEnabled = false;
            settings.Post.BloomEnabled = false;

            foreach (Probe probe in probes)
            {
                probe.Id = pick.Request(viewportKey, probe.Rect);
                if (probe.Id == PickSystem.InvalidRequest)
                {
                    return false;
                }
            }

            // Frame nought declares the passes; frame one is the other ring slot; frame two's
            // Begin retires them. One spare frame proves nothing answers twice.
            for (uint i = 0; i < 4; i++)
            {
                if (!pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                {
                    return false;
                }

                settings.TargetCurrentState = (i == 0) ? ResourceState.Undefined
                    : ResourceState.CopySrc;

                frame.Begin(encoder!, i % 2);
                foreach (Probe probe in probes)
                {
                    if (!probe.Answered && pick.TryTakeResult(probe.Id, probe.Result))
                    {
                        probe.Answered = true;
                    }
                }

                _ = frame.AddView(scene, camera, settings, targetView,
                    TextureFormat.RGBA8Unorm, Size, Size);
                frame.End();

                ICommandBuffer[] buffers = [encoder.Finish()];
                queue.Submit(buffers, fence!, (ulong)i + 1);
                _ = fence!.Wait((ulong)i + 1, ulong.MaxValue);
                pool.DestroyEncoder(ref encoder);
            }

            device.WaitIdle();

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref targetView);
            return true;
        }
        finally
        {
            device.DestroyTexture(ref target);
        }
    }

    private static bool HitIs(PickResult r, uint index, uint generation) =>
        (r.Hits.Count == 1) && (r.Hits[0].EntityIndex == index)
        && (r.Hits[0].Generation == generation);

    private static bool Contains(PickResult r, uint index, uint generation)
    {
        foreach (PickHit h in r.Hits)
        {
            if ((h.EntityIndex == index) && (h.Generation == generation))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class Item
    {
        public StaticMesh? Mesh;
        public Material? Material;
        public Float4x4 World = Float4x4.Identity();
        public Float3 Center = new Float3(0, 0, 0);
        public float Radius = 1.0f;
        public uint EntityIndex;
        public uint Generation;

        /// Not empty: a MultiMesh set of these, one entity.
        public List<Float4x4> Instances { get; } = [];
    }

    private sealed class Probe
    {
        public Probe(PickRect rect) => Rect = rect;

        public PickRect Rect { get; }

        public uint Id { get; set; } = PickSystem.InvalidRequest;

        public PickResult Result { get; } = new PickResult();

        public bool Answered { get; set; }
    }
}
