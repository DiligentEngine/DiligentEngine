using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Render.Tests;

/// The instanced set pool's lifecycle: eviction once a set stops being extracted, the caster
/// opt out, and the region alignment every backend needs.
///
/// It joins the shared collection: it drives a mesh renderer to FinishFrame, which publishes
/// the frame byte counters the frame bytes suite reads.
[Collection(SharedGlobals.Name)]
public sealed class MultiMeshLifecycleTests
{
    /// A dense filler, which is what a grass layer is, opts out of casting: it stays in the
    /// forward list and out of the sun's caster list.
    [Fact]
    public void CastShadowsFalseKeepsAnOpaqueItemOutOfTheCasterList()
    {
        ExtractedScene scene = new ExtractedScene();
        MeshRenderData caster = scene.Add<MeshRenderData>();
        caster.Category = RenderCategories.Opaque;
        caster.WorldRadius = 1.0f;
        MeshRenderData filler = scene.Add<MeshRenderData>();
        filler.Category = RenderCategories.Opaque;
        filler.WorldRadius = 1.0f;
        filler.CastShadows = false;

        // The default casts and the opt out does not, which is the whole contract the caster
        // list reads.
        Assert.True(caster.CastShadows);
        Assert.False(filler.CastShadows);

        int casters = 0;
        foreach (RenderData? item in scene.Items)
        {
            if (item!.CastShadows)
            {
                casters++;
            }
        }

        Assert.Equal(1, casters);
    }

    /// A region's byte offset is its capacity times the instance stride, and a backend
    /// validates that offset against its own storage buffer alignment. An odd instance count
    /// bound the second region unaligned and WebGPU refused the bind group where Vulkan had
    /// accepted it, so the capacity rounds up.
    [Fact]
    public void ARegionCapacityKeepsEveryRegionOffsetStorageAligned()
    {
        // The rounding itself.
        Assert.Equal(0u, MeshRenderer.MultiMeshRegionCapacity(0));
        Assert.Equal(16u, MeshRenderer.MultiMeshRegionCapacity(1));
        Assert.Equal(16u, MeshRenderer.MultiMeshRegionCapacity(16));
        Assert.Equal(32u, MeshRenderer.MultiMeshRegionCapacity(17));
        Assert.Equal(944u, MeshRenderer.MultiMeshRegionCapacity(941));
        Assert.Equal(4096u, MeshRenderer.MultiMeshRegionCapacity(4096));

        // Every rounded capacity puts a region boundary on a multiple of 256 bytes, which is
        // the strictest offset alignment any backend asks of a storage buffer.
        ulong stride = (ulong)Unsafe.SizeOf<MeshInstanceData>();
        foreach (uint count in (uint[])[1, 3, 17, 100, 941, 1023, 4095])
        {
            uint capacity = MeshRenderer.MultiMeshRegionCapacity(count);
            Assert.True(capacity >= count);
            Assert.True((capacity * stride % 256) == 0,
                $"count {count} leaves region one unaligned");
        }
    }

    /// A set the camera stopped seeing must not pin its buffer for the rest of the run: per
    /// chunk vegetation sets come and go, so the pool ages them out and destroys their GPU
    /// objects (the device keeps them while frames in flight use them).
    [Fact]
    public void ASetUnseenForTheWindowLeavesThePoolItsGpuObjectsDestroyed()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Float4x4[] transforms = [Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity()];

        ExtractedScene seen = new ExtractedScene();
        AddSet(seen, 0x11, cube, material, transforms, 3, renderer.RendererId);
        AddSet(seen, 0x22, cube, material, transforms, 3, renderer.RendererId);
        renderer.PrepareFrame(2, 0);
        UploadOne(renderer, seen);
        Assert.Equal(2, renderer.MultiMeshSetCount);
        NullDevice device = (NullDevice)fixture.Device!;
        uint buffersAfterUpload = device.LiveBufferCount;
        uint groupsAfterUpload = device.LiveBindGroupCount;

        // One set keeps being extracted while the other vanishes, its chunk having left the
        // camera's range.
        ExtractedScene partial = new ExtractedScene();
        AddSet(partial, 0x22, cube, material, transforms, 3, renderer.RendererId);
        for (uint f = 0; f < MeshRenderer.MultiMeshEvictFrames; f++)
        {
            renderer.PrepareFrame(2, f % 2);
            UploadOne(renderer, partial);

            // Not yet: exactly the window.
            Assert.Equal(2, renderer.MultiMeshSetCount);
        }

        renderer.PrepareFrame(2, 0);

        // One past the window.
        UploadOne(renderer, partial);
        Assert.Equal(1, renderer.MultiMeshSetCount);

        // Its buffer and both region bind groups left the device's tables (destroyed, not
        // leaked).
        Assert.True(device.LiveBufferCount < buffersAfterUpload);
        Assert.True(device.LiveBindGroupCount + 2 <= groupsAfterUpload);

        // An empty frame still ages, so the survivor goes once unseen long enough.
        ExtractedScene empty = new ExtractedScene();
        for (uint f = 0; f <= MeshRenderer.MultiMeshEvictFrames; f++)
        {
            renderer.PrepareFrame(2, f % 2);
            UploadOne(renderer, empty);
        }

        Assert.Equal(0, renderer.MultiMeshSetCount);

        // A returning key rebuilds a fresh set.
        renderer.PrepareFrame(2, 0);
        UploadOne(renderer, seen);
        Assert.Equal(2, renderer.MultiMeshSetCount);
    }

    /// A draw count that grows within the capacity rewrites the region it outgrew.
    ///
    /// The vegetation fade draws a PREFIX of a set's instances that moves with the camera
    /// under one unchanged version. A region written with a short prefix and then drawn with
    /// a longer one showed stale bytes for the tail, and stale differently per region, so the
    /// tail blinked between frames in flight.
    [Fact]
    public void ADrawCountThatGrowsRewritesTheRegionItOutgrew()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);

        // Eight distinct translations, one set.
        Float4x4[] transforms = new Float4x4[8];
        for (int i = 0; i < 8; i++)
        {
            transforms[i] = Float4x4.Translation(new Float3(i, 0.0f, 0.0f));
        }

        void Frame(uint index, uint count, uint version)
        {
            ExtractedScene scene = new ExtractedScene();
            AddSet(scene, 0x77, cube, material, transforms, count, renderer.RendererId, version);
            renderer.PrepareFrame(2, index % 2);
            UploadOne(renderer, scene);
        }

        // Frame nought draws three, being far away, and frame one all eight, so region one
        // holds them all.
        Frame(0, 3, 1);
        Frame(1, 8, 1);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 1, 7, out Float4x4 farWorld));
        Assert.True(System.Math.Abs(farWorld.M[3][0] - 7.0f) < 0.001f);

        // And frame two draws eight from region nought, which only ever held three: rewritten.
        Frame(2, 8, 1);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 0, 7, out Float4x4 nearWorld));
        Assert.True(System.Math.Abs(nearWorld.M[3][0] - 7.0f) < 0.001f);

        // A new version rewrites each region on its next frame, even at the same count.
        for (int i = 0; i < transforms.Length; i++)
        {
            transforms[i].M[3][2] = 5.0f;
        }

        Frame(3, 8, 2);
        Frame(4, 8, 2);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 0, 0, out Float4x4 bumped0));
        Assert.True(System.Math.Abs(bumped0.M[3][2] - 5.0f) < 0.001f);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 1, 0, out Float4x4 bumped1));
        Assert.True(System.Math.Abs(bumped1.M[3][2] - 5.0f) < 0.001f);

        // A shrink under the same version writes nothing: the regions already hold the longer
        // prefix. A change the renderer was not told about stays invisible to it.
        transforms[7].M[3][1] = 9.0f;
        Frame(5, 4, 2);
        Frame(6, 4, 2);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 1, 7, out Float4x4 untouched1));
        Assert.True(System.Math.Abs(untouched1.M[3][1]) < 0.001f);
        Assert.True(renderer.ReadMultiMeshInstance(0x77, 0, 7, out Float4x4 untouched0));
        Assert.True(System.Math.Abs(untouched0.M[3][1]) < 0.001f);
    }

    /// A set carrying an upload count holds its WHOLE list from the first frame, and the draw
    /// prefix never re-uploads: the GPU buffer holds the full chunk once and only the draw
    /// count moves with distance.
    [Fact]
    public void AnUploadCountHoldsTheWholeListFromTheFirstFrame()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Float4x4[] transforms = new Float4x4[8];
        for (int i = 0; i < 8; i++)
        {
            transforms[i] = Float4x4.Translation(new Float3(i, 0.0f, 0.0f));
        }

        void Frame(uint index, uint drawCount)
        {
            ExtractedScene scene = new ExtractedScene();
            AddSet(scene, 0x99, cube, material, transforms, drawCount, renderer.RendererId, 1, 8);
            renderer.PrepareFrame(2, index % 2);
            UploadOne(renderer, scene);
        }

        // Far away: it draws three and holds eight.
        Frame(0, 3);
        Assert.True(renderer.ReadMultiMeshInstance(0x99, 0, 7, out Float4x4 held));
        Assert.True(System.Math.Abs(held.M[3][0] - 7.0f) < 0.001f);
        Frame(1, 3);

        // The camera comes closer, so the prefix grows to eight under the same version.
        // Nothing is rewritten, a change the renderer was not told about being invisible.
        transforms[7].M[3][1] = 9.0f;
        Frame(2, 8);
        Frame(3, 8);
        Assert.True(renderer.ReadMultiMeshInstance(0x99, 0, 7, out Float4x4 quiet0));
        Assert.True(System.Math.Abs(quiet0.M[3][1]) < 0.001f);
        Assert.True(renderer.ReadMultiMeshInstance(0x99, 1, 7, out Float4x4 quiet1));
        Assert.True(System.Math.Abs(quiet1.M[3][1]) < 0.001f);
    }

    /// A faded set's InstanceSet carries its window, the whole list's count and its entity, and
    /// every tint keeps its alpha.
    ///
    /// The vertex shaders dissolve an instance whose rank, (index + 0.5) over the count, is above
    /// the density at its own distance (instance_fade.hlsli); the window and the count are the
    /// set's InstanceSet, so no instance's tint carries anything but its colour.
    [Fact]
    public void AFadedSetsInstanceSetCarriesItsWindowTheWholeListsCountAndItsEntity()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Float4x4[] transforms =
            [Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity()];

        ExtractedScene scene = new ExtractedScene();
        AddSet(scene, 0x51, cube, material, transforms, 4, renderer.RendererId);

        MultiMeshRenderData faded = scene.Add<MultiMeshRenderData>();
        faded.MultiMesh = true;
        faded.Key = 0x52;
        faded.Transforms = transforms;

        // The prefix: the far half is already out.
        faded.InstanceCount = 2;

        // The whole list: the count each rank divides by.
        faded.UploadCount = 4;
        faded.Version = 1;
        faded.Mesh = cube;
        faded.Material = material;
        faded.RendererId = renderer.RendererId;
        faded.Category = RenderCategories.Opaque;
        faded.WorldRadius = 2.0f;
        faded.FadeStart = 40.0f;
        faded.FadeEnd = 80.0f;
        faded.EntityId = EntityTag.Pack(6, 3);

        renderer.PrepareFrame(2, 0);
        UploadOne(renderer, scene);

        // Unfaded: the shared colour, its alpha untouched.
        Assert.True(renderer.ReadMultiMeshInstanceTint(0x51, 0, 0, out Color plain));
        Assert.True(System.Math.Abs(plain.A - 1.0f) < 0.001f);

        for (uint i = 0; i < 4; i++)
        {
            Assert.True(renderer.ReadMultiMeshInstanceTint(0x52, 0, i, out Color tint));
            Assert.True(System.Math.Abs(tint.A - 1.0f) < 0.001f,
                $"instance {i}: faded too, the colour and not a rank");
        }

        Assert.True(renderer.ReadMultiMeshInstanceSet(0x52, 0, out MeshInstanceSetData block));
        Assert.True(System.Math.Abs(block.FadeStart - 40.0f) < 0.001f);
        Assert.True(System.Math.Abs(block.FadeEnd - 80.0f) < 0.001f);
        Assert.Equal(4u, block.InstanceCount); // the whole list, not the drawn prefix
        Assert.Equal(7u, block.PickIndex); // the entity's index plus one
        Assert.Equal(3u, block.PickGeneration);
        Assert.True(renderer.ReadMultiMeshInstanceSet(0x51, 0,
            out MeshInstanceSetData plainBlock));
        Assert.True(System.Math.Abs(plainBlock.FadeEnd) < 0.001f, "unfaded");
    }

    /// A probe's faces each get a view slot, and a view's runs share one: the view ring was sized
    /// by the frame's draws and took a slot per renderer run, so one mesh and a probe capturing
    /// its six faces asked for seven slots of a ring holding one, the faces past the first drew
    /// nothing and the probe baked empty.
    [Fact]
    public void AProbesFacesEachGetAViewSlotAndAViewsRunsShareOne()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        ExtractedScene scene = new ExtractedScene();
        MeshRenderData rd = scene.Add<MeshRenderData>();
        rd.WorldRadius = 1.0f;
        rd.Mesh = cube;
        rd.Material = material;
        rd.RendererId = renderer.RendererId;
        rd.Category = RenderCategories.Opaque;
        DrawItem[] items = [new DrawItem(0, rd)];
        ExtractedScene[] scenes = [scene];

        // A first frame of one view teaches the ring one view.
        renderer.SetCaptureFacePasses(0);
        renderer.PrepareFrame(1, 0);
        renderer.UploadSkinning(scenes, fixture.Encoder);
        List<ResolvedDraw> draws = [];
        renderer.Resolve(new RenderRecordContext(), items, draws);
        renderer.FinishFrame();
        Assert.Single(draws);

        // A lone mesh draws as an instanced draw of one: its record in the instance table at set
        // one, its slot in the draw offsets that set binds at the draw's own run (a dynamic
        // offset, on the device's storage alignment), and no vertex stream beside the mesh's;
        // there is no per object path.
        uint align = System.Math.Max(16u,
            fixture.Device!.Features.MinStorageBufferOffsetAlignment);
        Assert.Equal(1u, draws[0].InstanceCount);
        Assert.True(draws[0].DrawDynamic);
        Assert.Equal(0u, draws[0].DrawOffset % align);
        Assert.False(draws[0].VertexBuffer1.IsValid);

        // The capture frame: the main view, three runs of it, then six faces, each its own
        // camera.
        const uint Faces = 6;
        renderer.SetCaptureFacePasses(Faces);
        renderer.PrepareFrame(1, 1);
        renderer.UploadSkinning(scenes, fixture.Encoder);
        draws.Clear();
        for (int run = 0; run < 3; run++)
        {
            renderer.Resolve(new RenderRecordContext(), items, draws);
        }

        for (uint face = 0; face < Faces; face++)
        {
            RenderRecordContext faceContext = new RenderRecordContext
            {
                ViewProj = Float4x4.Translation(new Float3(face + 1, 0, 0)),
            };

            renderer.Resolve(faceContext, items, draws);
        }

        Assert.Equal(1 + Faces, renderer.ViewSlotsUsed);
        renderer.FinishFrame();
        Assert.Equal((int)(3 + Faces), draws.Count);
    }

    /// A skinned crowd picks each instance's pose through its draw offsets: a set that never got
    /// the buffer drew every instance without a pose, standing still. A skinned set makes its draw
    /// offsets, its pick offsets in the same buffer; an unskinned one makes none.
    [Fact]
    public void ASkinnedSetGetsItsPerInstanceDrawOffsetsAnUnskinnedOneNone()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Float4x4[] transforms =
            [Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity()];

        // Two palettes of three bones.
        Float4x4[] poses = new Float4x4[6];
        for (int i = 0; i < poses.Length; i++)
        {
            poses[i] = Float4x4.Identity();
        }

        NullDevice device = (NullDevice)fixture.Device!;

        // A first frame makes what the renderer makes once; the sets after it are measured alone.
        renderer.PrepareFrame(2, 0);
        ExtractedScene warm = new ExtractedScene();
        AddSet(warm, 0x30, cube, material, transforms, 4, renderer.RendererId);
        UploadOne(renderer, warm);

        renderer.PrepareFrame(2, 1);
        ExtractedScene plain = new ExtractedScene();
        AddSet(plain, 0x30, cube, material, transforms, 4, renderer.RendererId);
        AddSet(plain, 0x31, cube, material, transforms, 4, renderer.RendererId);
        uint before = device.LiveBufferCount;
        UploadOne(renderer, plain);
        uint plainBuffers = device.LiveBufferCount - before;

        renderer.PrepareFrame(2, 0);
        ExtractedScene crowd = new ExtractedScene();
        AddSet(crowd, 0x30, cube, material, transforms, 4, renderer.RendererId);
        AddSet(crowd, 0x31, cube, material, transforms, 4, renderer.RendererId);
        AddSet(crowd, 0x32, cube, material, transforms, 4, renderer.RendererId);
        MultiMeshRenderData skinned = (MultiMeshRenderData)crowd.Items[2]!;
        skinned.PosePool = poses;
        skinned.PreviousPosePool = poses;
        skinned.PoseCount = 2;
        skinned.PoseBoneCount = 3;
        uint beforeCrowd = device.LiveBufferCount;
        UploadOne(renderer, crowd);

        // The skinned set: its instances, plus one buffer of draw offsets (each region's forward
        // part, then its pick part).
        Assert.Equal(plainBuffers + 1, device.LiveBufferCount - beforeCrowd);
    }

    /// A set's draw offsets hold the forward's part, then the pick pass's: a pick draw binds the
    /// pick part, past the depth draw's forward part, so its instances pick as the set's entity.
    [Fact]
    public void ASetsPickDrawBindsThePickPartOfItsOffsets()
    {
        using RenderFrameFixture fixture = new RenderFrameFixture(64, 64);
        using MeshRenderer? renderer = fixture.MakeMeshRenderer();
        if (renderer == null)
        {
            return;
        }

        StaticMesh cube = Primitives.Cube(1.0f);
        Material material = MaterialPresets.CreatePbr("lit", new Float4(1, 1, 1, 1), 0.0f, 0.5f);
        Float4x4[] transforms =
            [Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity(), Float4x4.Identity()];
        renderer.PrepareFrame(1, 0);
        ExtractedScene scene = new ExtractedScene();
        AddSet(scene, 0x40, cube, material, transforms, 4, renderer.RendererId);
        UploadOne(renderer, scene);

        DrawItem[] items = [new DrawItem(0, scene.Items[0])];
        List<ResolvedDraw> depth = [];
        renderer.ResolveDepthOnly(new RenderRecordContext(), items, depth);
        List<ResolvedDraw> picks = [];
        renderer.ResolvePickIds(new RenderRecordContext(), items, picks);
        renderer.FinishFrame();
        Assert.Single(depth);
        Assert.Single(picks);
        Assert.True(depth[0].DrawDynamic && picks[0].DrawDynamic);
        Assert.True(picks[0].DrawOffset > depth[0].DrawOffset,
            $"pick at {picks[0].DrawOffset}, depth at {depth[0].DrawOffset}");
        uint align = System.Math.Max(16u,
            fixture.Device!.Features.MinStorageBufferOffsetAlignment);
        Assert.Equal(0u, picks[0].DrawOffset % align);
    }

    /// A frame drawing the one scene (the upload takes every scene a frame draws).
    private static void UploadOne(MeshRenderer renderer, ExtractedScene scene)
    {
        ExtractedScene[] one = [scene];
        renderer.UploadMultiMeshes(one);
    }

    private static void AddSet(ExtractedScene scene, ulong key, StaticMesh mesh, Material material,
        ReadOnlyMemory<Float4x4> transforms, uint count, ushort rendererId, uint version = 1,
        uint uploadCount = 0)
    {
        MultiMeshRenderData rd = scene.Add<MultiMeshRenderData>();
        rd.MultiMesh = true;
        rd.Key = key;
        rd.Transforms = transforms;
        rd.InstanceCount = count;
        rd.UploadCount = uploadCount;
        rd.Version = version;
        rd.Mesh = mesh;
        rd.Material = material;
        rd.Category = RenderCategories.Opaque;
        rd.RendererId = rendererId;
    }
}
