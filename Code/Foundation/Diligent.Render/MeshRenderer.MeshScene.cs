using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.Shaders;
using static Diligent.Core.Math;

namespace Diligent.Render;

/// MeshRenderer: the retained mesh scenes. Their records on the GPU, their batches grouped and
/// sorted per pass, and the batch draws the forward and the depth only passes take from them.
public sealed partial class MeshRenderer
{
    /// What GroupMeshScene hands each batch's draws to. A delegate type of its own, as a ref struct
    /// is no type argument.
    private delegate void MeshSceneDraw(in SceneBatchDraw draw);

    /// A retained mesh scene's instance records on the GPU, in a buffer of its own laid out as
    /// the instance table is, with an instance bind group over it (set one): its batches draw
    /// from it, their offsets naming its slots. Called once a frame for each mesh scene the frame
    /// draws, after the scene's sync; only the records it changed are copied.
    public void UploadMeshScene(MeshScene scene, ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(scene);

        using ProfileScopeToken uploadScope = GlobalProfiler.ProfileScope("mesh.scene.upload");
        if (!m_meshScenes.TryGetValue(scene, out RetainedInstances? retained))
        {
            retained = new RetainedInstances(m_device, m_framesInFlight);
            m_meshScenes[scene] = retained;
        }

        retained.Stats = new InstanceTableFrameStats();
        retained.Gpu.Upload(encoder, m_frameIndex, scene.Records, scene.ChangedSlots,
            ref retained.Stats);
        m_sceneBytes += retained.Stats.Bytes;
        EnsureMeshSceneGroup(retained);
    }

    /// Set one over a mesh scene's records, made again when a buffer it binds is.
    private void EnsureMeshSceneGroup(RetainedInstances retained)
    {
        BufferHandle buffer = retained.Gpu.Buffer;
        BufferHandle offsets = m_offsetsRing.Buffer;
        BufferHandle materials = MaterialRows();
        if (!buffer.IsValid || !offsets.IsValid || !materials.IsValid
            || (retained.Group.IsValid && (retained.GroupGeneration == retained.Gpu.Generation)
                && (retained.GroupOffsetsGeneration == m_offsetsRing.Generation)
                && (retained.GroupMaterials == materials)))
        {
            return;
        }

        // The same layout as the instance table's group: the shaders index the instances by the
        // offsets' slot, here a slot of the mesh scene, and read the offsets from the shared ring
        // at each draw's own run (the dynamic offset).
        ReleaseBindGroup(retained.Group);
        retained.Group = BindGroupHandle.Invalid;
        if (!CreateInstanceGroup(buffer, retained.Gpu.Capacity, offsets, materials)
            .TryGetValue(out BindGroupHandle created))
        {
            return;
        }

        retained.Group = created;
        retained.GroupGeneration = retained.Gpu.Generation;
        retained.GroupOffsetsGeneration = m_offsetsRing.Generation;
        retained.GroupMaterials = materials;
    }

    /// The instance bind group over a mesh scene's records: invalid before its first upload.
    public BindGroupHandle MeshSceneInstances(MeshScene scene) =>
        m_meshScenes.TryGetValue(scene, out RetainedInstances? retained)
            ? retained.Group : BindGroupHandle.Invalid;

    /// What the mesh scene's last upload did (for tests and measures).
    public InstanceTableFrameStats MeshSceneUploadStats(MeshScene scene) =>
        m_meshScenes.TryGetValue(scene, out RetainedInstances? retained)
            ? retained.Stats : new InstanceTableFrameStats();

    /// Lets go of a mesh scene's buffer and bind group: its scene is gone. The device keeps
    /// both for the frames in flight.
    public void ForgetMeshScene(MeshScene scene)
    {
        if (m_meshScenes.Remove(scene, out RetainedInstances? retained))
        {
            ReleaseBindGroup(retained.Group);
            retained.Gpu.Dispose();
        }

        _ = m_sceneBatches.Remove(scene);
    }

    public override void UploadMeshScenes(ReadOnlySpan<MeshScene> scenes, ICommandEncoder encoder)
    {
        m_frameMeshScenes.Clear();
        foreach (MeshScene scene in scenes)
        {
            if (scene != null)
            {
                UploadMeshScene(scene, encoder);

                // Its poses get bones in UploadSkinning.
                m_frameMeshScenes.Add(scene);
            }
        }
    }

    public override void ResolveMeshScene(RenderRecordContext context, MeshScene scene,
        List<ResolvedDraw> outDraws)
    {
        BindGroupHandle instances = MeshSceneInstances(scene);
        if (!m_ready || !instances.IsValid)
        {
            return;
        }

        if (!PrepareForwardView(context, out uint viewOffset,
            out BindGroupHandle clusterBindGroup))
        {
            return;
        }

        RetainedInstances? retained = RetainedOf(scene);
        m_drawMerger.Clear();
        int drawnBefore = outDraws.Count;
        MeshSceneBatches batches = BatchesFor(scene);
        BeginKindDraws();
        GroupMeshScene(context, scene, false, (in SceneBatchDraw draw) =>
        {
            CollectionsMarshal.SetCount(m_runRecords, draw.Slots.Length);
            Span<MeshDrawOffsets> records = CollectionsMarshal.AsSpan(m_runRecords);

            // Each member's own fade and bones, as an item's.
            for (int k = 0; k < records.Length; k++)
            {
                BoneSlot? bones = draw.Skinned ? SceneBones(retained, draw.Objects[k]) : null;
                records[k] = new MeshDrawOffsets(draw.Slots[k],
                    (bones != null) ? bones.Value.Base : 0,
                    (bones != null) ? bones.Value.PrevBase : 0,
                    draw.Faded ? scene.Description(draw.Objects[k]).Fade : 0.0f);
            }

            RunKind kind = batches.Kinds[draw.Run];
            if (FindKindDraws(kind.Forward, draw, out ReadOnlySpan<KindDraw> kept))
            {
                foreach (KindDraw like in kept)
                {
                    uint row = batches.SlotValues[kind.FirstValue + (int)like.Slot].Row;
                    foreach (MeshDrawOffsets record in records)
                    {
                        m_drawMerger.Add(like.Group, new MeshTableDrawOffsets(record, row));
                    }
                }

                return;
            }

            // Looked up for each rather than kept: an upload may move what it points at.
            MeshRenderData head = BatchHead(scene, draw);
            if (!m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh mesh))
            {
                return;
            }

            Material? material = head.Material ?? m_defaultMaterial;
            PipelineConfig config = ConfigFor(head, context);
            if (draw.Skinned)
            {
                config.VertexLayout = VertexLayoutType.SkinnedMesh;
                config.ShaderFlags |= ShaderFlags.Skinned;
            }

            int firstDraw = m_kindDraws.Count;
            EmitInstanced(context, viewOffset, clusterBindGroup, head, mesh, config, material,
                draw.Skinned, null, instances, outDraws);
            KeepKindDraws(kind.Forward, draw, firstDraw);
        });
        EndKindDraws();
        _ = EmitMerged("forward (mesh scene)", outDraws);
        m_sceneDraws += (uint)(outDraws.Count - drawnBefore);
    }

    public override unsafe void ResolveMeshSceneDepth(RenderRecordContext context, MeshScene scene,
        MeshSceneDepthPass pass, List<ResolvedDraw> outDraws)
    {
        BindGroupHandle instances = MeshSceneInstances(scene);
        if (!m_ready || !instances.IsValid)
        {
            return;
        }

        // The pass's view, as ResolveDepthLike writes it for items.
        bool pick = pass == MeshSceneDepthPass.Pick;
        DynamicUniformRange shadowView = m_shadowViewRing.Allocate();
        if (!shadowView.Ok)
        {
            return;
        }

        if (pick)
        {
            MeshPickViewData pickView = new MeshPickViewData
            {
                ViewProj = context.ViewProj,
                SceneTime = context.TimeSeconds,
                Camera = context.CameraPos,
            };

            *(MeshPickViewData*)shadowView.Ptr = pickView;
        }
        else
        {
            MeshShadowViewData shadowData = new MeshShadowViewData(context.ViewProj)
            {
                SceneTime = context.TimeSeconds,
                Camera = context.CameraPos,
                FadeFromCamera = (context.View != null) ? 1u : 0u,
            };

            *(MeshShadowViewData*)shadowView.Ptr = shadowData;
        }

        uint shadowViewOffset = shadowView.ByteOffset;
        string label = (pass == MeshSceneDepthPass.Prepass) ? "depth (mesh scene)"
            : ((pass == MeshSceneDepthPass.Shadow) ? "shadow (mesh scene)" : "pick (mesh scene)");
        RetainedInstances? retained = RetainedOf(scene);

        // Batches whose draws are the same but for the instances they read (objects of different
        // materials that a depth like pass draws alike) are joined: one draw over all their
        // instances, which go into the offsets ring together.
        m_drawMerger.Clear();
        MeshSceneBatches batches = BatchesFor(scene);
        BeginKindDraws();
        GroupMeshScene(context, scene, pass == MeshSceneDepthPass.Shadow,
            (in SceneBatchDraw draw) =>
        {
            if ((pass == MeshSceneDepthPass.Prepass)
                && (draw.Category != RenderCategories.Opaque))
            {
                // The prepass draws opaque meshes only, as for items.
                return;
            }

            m_depthRecords.Clear();
            for (int k = 0; k < draw.Slots.Length; k++)
            {
                BoneSlot? bones = draw.Skinned ? SceneBones(retained, draw.Objects[k]) : null;
                uint boneBase = (bones != null) ? bones.Value.Base : 0;
                if (pick)
                {
                    // Each instance writes its own entity (index plus one, generation).
                    ulong entity = scene.Description(draw.Objects[k]).EntityId;
                    m_depthRecords.Add(MergedInstance.From(new MeshPickDrawOffsets(draw.Slots[k],
                        boneBase, EntityTag.Generation(entity), EntityTag.Index(entity) + 1)));
                }
                else
                {
                    m_depthRecords.Add(MergedInstance.From(new MeshDrawOffsets(draw.Slots[k],
                        boneBase, (bones != null) ? bones.Value.PrevBase : 0, 0.0f)));
                }
            }

            // The pick binds each material's own set, so it resolves each batch.
            RunKind kinds = batches.Kinds[draw.Run];
            uint kind = pick ? NoKind : kinds.Depth;
            if (FindKindDraws(kind, draw, out ReadOnlySpan<KindDraw> kept))
            {
                AddDepthRecords(batches, kinds.FirstValue, kept);
                return;
            }

            MeshRenderData head = BatchHead(scene, draw);
            if (!m_meshes.GetOrUpload(head.Mesh).TryGetValue(out GpuMesh mesh))
            {
                return;
            }

            int firstDraw = m_kindDraws.Count;
            if (OpenDepthRun(context, shadowViewOffset, head, mesh, draw.Skinned, instances, pick))
            {
                MergeDepthRun();
            }

            KeepKindDraws(kind, draw, firstDraw);
        });
        EndKindDraws();
        m_sceneDraws += EmitMerged(label, outDraws);
    }

    /// Adds m_depthRecords to a resolved kind's draws, with a batch's own materials' values.
    private void AddDepthRecords(MeshSceneBatches batches, int firstValue,
        ReadOnlySpan<KindDraw> draws)
    {
        foreach (KindDraw like in draws)
        {
            SlotValue value = batches.SlotValues[firstValue + (int)like.Slot];
            foreach (MergedInstance record in m_depthRecords)
            {
                if (like.Table)
                {
                    m_drawMerger.Add(like.Group,
                        new MeshDepthTableDrawOffsets(record, value.Cutoff, value.Row));
                }
                else
                {
                    m_drawMerger.Add(like.Group, record);
                }
            }
        }
    }

    /// A mesh scene's records on the GPU, or null before its first upload.
    private RetainedInstances? RetainedOf(MeshScene scene) =>
        m_meshScenes.TryGetValue(scene, out RetainedInstances? retained) ? retained : null;

    /// A mesh scene object's bone slot this frame, or null (not posed, or the pool was full).
    private BoneSlot? SceneBones(RetainedInstances? retained, uint objectIndex)
    {
        if ((retained == null) || (objectIndex >= (uint)retained.BonesFrame.Count)
            || (retained.BonesFrame[(int)objectIndex] != m_frameClock))
        {
            return null;
        }

        return retained.Bones[(int)objectIndex];
    }

    /// The grouping for the context's pass: a camera view's from earlier this frame when it has
    /// one, else grouped now (BuildGrouping).
    private MeshSceneGrouping GroupingFor(RenderRecordContext context, MeshScene scene,
        bool castersOnly)
    {
        if (castersOnly || (context.View == null))
        {
            // Casters are culled per cascade or tile, and a pass with no view has nothing to share
            // with: grouped again each time, in one grouping kept for its capacity.
            m_passGrouping.View = null;
            BuildGrouping(context, scene, castersOnly, m_passGrouping);
            return m_passGrouping;
        }

        // A camera view's prepass and forward cull, choose levels and sort the same way: the first
        // of them this frame groups, the other reuses it. The same view matrix and projection are
        // part of the match, so a pass that sees differently groups for itself.
        Float4x4 viewProj = context.ViewProj;
        Float4x4 viewMatrix = context.ViewMatrix;
        MeshSceneGrouping? stale = null;
        foreach (MeshSceneGrouping grouping in m_viewGroupings)
        {
            if ((grouping.Frame == m_frameClock) && ReferenceEquals(grouping.View, context.View)
                && ReferenceEquals(grouping.Scene, scene)
                && grouping.ViewProj.Equals(viewProj) && grouping.ViewMatrix.Equals(viewMatrix))
            {
                return grouping;
            }

            if ((stale == null) && (grouping.Frame != m_frameClock))
            {
                stale = grouping;
            }
        }

        if (stale == null)
        {
            stale = new MeshSceneGrouping();
            m_viewGroupings.Add(stale);
        }

        BuildGrouping(context, scene, false, stale);
        stale.Frame = m_frameClock;
        stale.View = context.View;
        stale.Scene = scene;
        stale.ViewProj = viewProj;
        stale.ViewMatrix = viewMatrix;
        return stale;
    }

    /// The mesh scene's batches the batch path draws, with their regions, chunks and chunk jobs:
    /// found by the frame's first grouping of the scene (a batch's materials asked whether the
    /// batch path draws it, its mesh looked up) and returned as they are to every other pass of
    /// the same frame (m_frameClock), since none of that differs between passes.
    private MeshSceneBatches BatchesFor(MeshScene scene)
    {
        if (!m_sceneBatches.TryGetValue(scene, out MeshSceneBatches? batches))
        {
            batches = new MeshSceneBatches();
            m_sceneBatches[scene] = batches;
        }

        if (batches.Frame == m_frameClock)
        {
            return batches;
        }

        batches.Frame = m_frameClock;

        // Each batch the batch path draws gets a region as long as its members, at the end of the
        // last.
        batches.Runs.Clear();
        uint total = 0;
        for (uint b = 0; b < scene.BatchIndexEnd; b++)
        {
            if (!scene.IsBatch(b))
            {
                continue;
            }

            MeshBatchView batch = scene.Batch(b);
            if ((batch.Mesh == null) || !MeshScene.BatchPathDraws(batch)
                || m_meshes.GetOrUpload(batch.Mesh).IsError)
            {
                continue;
            }

            batches.Runs.Add(new MeshSceneGrouping.Run(b, total, 0));
            total += (uint)scene.BatchMembers(b).Length;
        }

        // No kinds until FindRunKinds finds them.
        CollectionsMarshal.SetCount(batches.Kinds, batches.Runs.Count);
        CollectionsMarshal.AsSpan(batches.Kinds).Fill(new RunKind());
        batches.SlotValues.Clear();

        // Each batch's members in chunks of GroupChunkMembers, so one large batch spreads across
        // the job system too. A chunk writes its visible members into its own part of its batch's
        // region, from the part's start.
        batches.Chunks.Clear();
        for (uint r = 0; r < (uint)batches.Runs.Count; r++)
        {
            uint members = (uint)scene.BatchMembers(batches.Runs[(int)r].Batch).Length;
            for (uint first = 0; first < members; first += GroupChunkMembers)
            {
                batches.Chunks.Add(new MeshSceneGrouping.Chunk(r, first,
                    System.Math.Min(GroupChunkMembers, members - first)));
            }
        }

        // A job per chunk would cost a job per batch where every batch has one member (each object
        // its own material): the chunks go in jobs of about GroupChunkMembers members instead.
        DrawItemSorter.SplitByWeight((uint)batches.Chunks.Count, GroupChunkMembers,
            c => batches.Chunks[(int)c].Members, batches.ChunkJobs);
        batches.Members = total;
        return batches;
    }

    /// Culls, chooses levels of detail for and sorts (DrawItemSorter.SortMemberKeys) the members
    /// of a mesh scene's batches the batch path draws, for the context's view.
    ///
    /// Both halves go across the job system. Each batch's members split into chunks of
    /// GroupChunkMembers, and a chunk's job culls them, chooses their levels (ChooseLod, which
    /// only reads the hysteresis map) and takes their view depth, writing only its own part of
    /// the keys and of Remembered (the part starting at its first member within its batch's
    /// region, as long as its members, so no two chunks' parts overlap) and its own Chunk entry.
    /// It reads the scene, the context and the hysteresis map, which nothing writes meanwhile.
    /// This thread then closes each batch's chunks up to the start of its region and remembers
    /// their levels (RememberLod), and each batch's sort touches only its own region of the keys
    /// and the scratch (regions never overlap: each starts where the one before it ends, as long
    /// as its batch's members). Consecutive chunks, and consecutive batches' sorts, share a job up
    /// to about GroupChunkMembers members (DrawItemSorter.SplitByWeight), so a scene of one
    /// member batches does not cost a job per batch; a job runs its own range of them alone.
    private void BuildGrouping(RenderRecordContext context, MeshScene scene, bool castersOnly,
        MeshSceneGrouping grouping)
    {
        using (GlobalProfiler.ProfileScope("mesh.scene.group"))
        {
            BoundingFrustum frustum = new BoundingFrustum(context.ViewProj);

            // The frame's batches, regions and chunks, copied: this grouping counts and keeps its
            // own visible members in them.
            MeshSceneBatches batches = BatchesFor(scene);
            grouping.Runs.Clear();
            grouping.Runs.AddRange(batches.Runs);
            grouping.Chunks.Clear();
            grouping.Chunks.AddRange(batches.Chunks);
            uint total = batches.Members;
            CollectionsMarshal.SetCount(grouping.Keys, (int)total);
            CollectionsMarshal.SetCount(grouping.Scratch, (int)total);
            CollectionsMarshal.SetCount(grouping.Remembered, (int)total);

            // Each visible member at its own level of detail, chosen as an item's is (by the view's
            // coverage of its sphere, with the same hysteresis, keyed by its entity), and in a
            // camera pass its view depth. The hysteresis is only read here; what a chunk would
            // remember waits in its own part and is written after, on this thread.
            bool byDepth = !castersOnly;
            int chunkCount = grouping.Chunks.Count;
            int runCount = grouping.Runs.Count;
            bool parallel = (total >= ParallelGroupMembers) && GlobalJobSystem.Has;

            // The chunks in the frame's jobs of about GroupChunkMembers members (BatchesFor).
            int chunkJobCount = (chunkCount > 0) ? batches.ChunkJobs.Count - 1 : 0;
            if (parallel && (chunkJobCount > 1))
            {
                GroupChunksInJobs(context, scene, grouping, batches.ChunkJobs, chunkJobCount,
                    frustum, castersOnly, byDepth);
            }
            else
            {
                for (int c = 0; c < chunkCount; c++)
                {
                    GroupChunk(context, scene, grouping, c, frustum, castersOnly, byDepth);
                }
            }

            // Each batch's chunks closed up to the start of its region; the remembered levels
            // written.
            Span<MeshSceneGrouping.Run> runs = CollectionsMarshal.AsSpan(grouping.Runs);
            for (int r = 0; r < runs.Length; r++)
            {
                runs[r].Count = 0;
            }

            Span<ulong> keys = CollectionsMarshal.AsSpan(grouping.Keys);
            Span<MeshSceneGrouping.RememberedLevel> rememberedAll =
                CollectionsMarshal.AsSpan(grouping.Remembered);
            foreach (MeshSceneGrouping.Chunk chunk in grouping.Chunks)
            {
                ref MeshSceneGrouping.Run run = ref runs[(int)chunk.RunIndex];
                if (chunk.First != run.Count)
                {
                    for (uint i = 0; i < chunk.Visible; i++)
                    {
                        keys[(int)(run.Base + run.Count + i)] =
                            keys[(int)(run.Base + chunk.First + i)];
                    }
                }

                run.Count += chunk.Visible;
                for (uint i = 0; i < chunk.Remembered; i++)
                {
                    MeshSceneGrouping.RememberedLevel level =
                        rememberedAll[(int)(run.Base + chunk.First + i)];
                    RememberLod(level.Key, level.Level);
                }
            }

            if (parallel && (runCount > 1))
            {
                SortRunsInJobs(grouping, byDepth);
            }
            else
            {
                for (int r = 0; r < runCount; r++)
                {
                    SortRun(grouping, r, byDepth);
                }
            }
        }
    }

    /// BuildGrouping's chunks across the job system. A method of its own, as SortRunsInJobs is: a
    /// grouping small enough to stay on one thread then makes none of the closures.
    private void GroupChunksInJobs(RenderRecordContext context, MeshScene scene,
        MeshSceneGrouping grouping, List<uint> jobs, int jobCount, BoundingFrustum frustum,
        bool castersOnly, bool byDepth)
    {
        GlobalJobSystem.Current!.ParallelFor(jobCount, j =>
        {
            for (uint c = jobs[j]; c < jobs[j + 1]; c++)
            {
                GroupChunk(context, scene, grouping, (int)c, frustum, castersOnly, byDepth);
            }
        }, 1);
    }

    /// The batches' sorts across the job system, a job holding runs of about GroupChunkMembers
    /// visible members.
    private static void SortRunsInJobs(MeshSceneGrouping grouping, bool byDepth)
    {
        DrawItemSorter.SplitByWeight((uint)grouping.Runs.Count, GroupChunkMembers,
            r => grouping.Runs[(int)r].Count, grouping.RunJobs);
        GlobalJobSystem.Current!.ParallelFor(grouping.RunJobs.Count - 1, j =>
        {
            for (uint r = grouping.RunJobs[j]; r < grouping.RunJobs[j + 1]; r++)
            {
                SortRun(grouping, (int)r, byDepth);
            }
        }, 1);
    }

    /// One chunk of one batch's members: culled, their levels chosen and their keys written into
    /// its own part of its batch's region. This job's alone, so the spans are taken here rather
    /// than handed in.
    private void GroupChunk(RenderRecordContext context, MeshScene scene,
        MeshSceneGrouping grouping, int c, BoundingFrustum frustum, bool castersOnly,
        bool byDepth)
    {
        ReadOnlySpan<Float4> spheres = scene.Spheres;

        // Through spans, not the lists' indexers, which would touch the lists themselves: this
        // chunk's part of each is its own.
        ref MeshSceneGrouping.Chunk chunk = ref CollectionsMarshal.AsSpan(grouping.Chunks)[c];
        MeshSceneGrouping.Run run = grouping.Runs[(int)chunk.RunIndex];
        MeshBatchView batch = scene.Batch(run.Batch);
        ReadOnlySpan<uint> members = scene.BatchMembers(run.Batch);
        Span<ulong> keys =
            CollectionsMarshal.AsSpan(grouping.Keys)[(int)(run.Base + chunk.First)..];
        Span<MeshSceneGrouping.RememberedLevel> remembered =
            CollectionsMarshal.AsSpan(grouping.Remembered)[(int)(run.Base + chunk.First)..];
        ReadOnlySpan<byte> cascades = context.MeshSceneCascades.Span;

        // Counted locally and stored once: chunks sit side by side, and a count bumped in place
        // per member would bounce their shared cache lines between the threads.
        uint count = 0;
        uint rememberedCount = 0;
        for (uint k = chunk.First; k < chunk.First + chunk.Members; k++)
        {
            uint objectIndex = members[(int)k];
            MeshObjectDescription description = scene.Description(objectIndex);
            Float4 sphere = spheres[(int)objectIndex];
            Float3 center = new Float3(sphere.X, sphere.Y, sphere.Z);

            // A directional cascade draws the casters chosen for it
            // (RenderRecordContext.CascadeBit).
            bool cascadeSkips = castersOnly && !cascades.IsEmpty
                && ((objectIndex >= (uint)cascades.Length)
                    || ((cascades[(int)objectIndex] & context.CascadeBit) == 0));
            if ((sphere.W < 0.0f) || cascadeSkips || (castersOnly && !description.CastShadows)
                || !Intersects(frustum, new BoundingSphere(center, sphere.W)))
            {
                continue;
            }

            LodChoice choice = ChooseLod(context, new LodSubject(batch.Mesh, center, sphere.W,
                description.LodBias, description.ForceLod, description.EntityId));
            if (choice.Remember)
            {
                remembered[(int)rememberedCount++] =
                    new MeshSceneGrouping.RememberedLevel(choice.Key, choice.Level);
            }

            keys[(int)count++] = DrawItemSorter.MemberKey(
                System.Math.Min(choice.Level, MaxSceneLods - 1), k,
                byDepth ? DrawItemSorter.MemberDepthBits(sphere, context.ViewMatrix) : 0);
        }

        chunk.Visible = count;
        chunk.Remembered = rememberedCount;
    }

    /// Each batch's visible members by level and, in a camera pass, nearest first, as the view's
    /// sorted items draw (a shadow pass's casters are not sorted by depth, as the items' are not).
    private static void SortRun(MeshSceneGrouping grouping, int r, bool byDepth)
    {
        MeshSceneGrouping.Run run = grouping.Runs[r];
        DrawItemSorter.SortMemberKeys(
            CollectionsMarshal.AsSpan(grouping.Keys).Slice((int)run.Base, (int)run.Count),
            CollectionsMarshal.AsSpan(grouping.Scratch).Slice((int)run.Base, (int)run.Count),
            byDepth);
    }

    /// A mesh scene's batches the batch path draws (MeshScene.BatchPathDraws), culled against the
    /// context's view (shadow casters alone when castersOnly): for each batch and level of detail
    /// with visible members, a draw per opaque or masked category its slots draw in, with the
    /// members' slots and their objects, nearest first in a camera pass. A skinned batch's members
    /// with bones this frame draw `Skinned`, apart from any without. A camera view's prepass and
    /// forward share one grouping (GroupingFor).
    private void GroupMeshScene(RenderRecordContext context, MeshScene scene, bool castersOnly,
        MeshSceneDraw each)
    {
        RetainedInstances? retained = RetainedOf(scene);
        MeshSceneGrouping grouping = GroupingFor(context, scene, castersOnly);
        for (int r = 0; r < grouping.Runs.Count; r++)
        {
            MeshSceneGrouping.Run run = grouping.Runs[r];
            if (run.Count == 0)
            {
                continue;
            }

            MeshBatchView batch = scene.Batch(run.Batch);
            bool skinned = false;
            if (batch.Skinned)
            {
                if (!m_meshes.GetOrUpload(batch.Mesh).TryGetValue(out GpuMesh gpuMesh))
                {
                    continue;
                }

                skinned = gpuMesh.SkinBuffer.IsValid;
            }

            // A mesh split by category draws once per opaque or masked category, each its own
            // slots' submeshes (CategorySlots), as extraction's items of it do; its blended slots
            // are the items'.
            SceneBatchDraw draw = new SceneBatchDraw
            {
                Run = r,
                Batch = run.Batch,
                Split = MeshScene.BatchSplitsCategories(batch),
                Faded = batch.Faded,
            };
            ReadOnlySpan<uint> members = scene.BatchMembers(run.Batch);

            // The keys are sorted by level first: each level's members are together.
            for (uint first = 0; first < run.Count;)
            {
                draw.Level = DrawItemSorter.MemberKeyLevel(grouping.Keys[(int)(run.Base + first)]);
                m_sceneSlots.Clear();
                m_sceneObjects.Clear();
                for (; first < run.Count; first++)
                {
                    ulong key = grouping.Keys[(int)(run.Base + first)];
                    if (DrawItemSorter.MemberKeyLevel(key) != draw.Level)
                    {
                        break;
                    }

                    uint k = DrawItemSorter.MemberKeyIndex(key);
                    m_sceneSlots.Add(batch.FirstSlot + k);
                    m_sceneObjects.Add(members[(int)k]);
                }

                DrawBatchLevel(batch, skinned, retained, ref draw, each);
            }
        }
    }

    /// The batch's members at one level (m_sceneSlots, m_sceneObjects), a draw per opaque or masked
    /// category its slots draw in, skinned members apart from the rest.
    private void DrawBatchLevel(MeshBatchView batch, bool skinned, RetainedInstances? retained,
        ref SceneBatchDraw draw, MeshSceneDraw each)
    {
        ReadOnlySpan<ushort> drawn = [RenderCategories.Opaque, RenderCategories.Masked];
        foreach (ushort category in drawn)
        {
            if (draw.Split ? !MeshScene.BatchDrawsIn(batch, category)
                : (category != batch.Category))
            {
                continue;
            }

            draw.Category = category;
            if (!skinned)
            {
                draw.Skinned = false;
                draw.Slots = CollectionsMarshal.AsSpan(m_sceneSlots);
                draw.Objects = CollectionsMarshal.AsSpan(m_sceneObjects);
                each(draw);
                continue;
            }

            // Skinned: the members with bones this frame draw skinned; any the bone pool
            // could not take draw in the bind pose, never with another skeleton's bones.
            m_sceneSkinnedSlots.Clear();
            m_sceneSkinnedObjects.Clear();
            m_sceneBindSlots.Clear();
            m_sceneBindObjects.Clear();
            for (int k = 0; k < m_sceneObjects.Count; k++)
            {
                bool boned = SceneBones(retained, m_sceneObjects[k]) != null;
                (boned ? m_sceneSkinnedSlots : m_sceneBindSlots).Add(m_sceneSlots[k]);
                (boned ? m_sceneSkinnedObjects : m_sceneBindObjects).Add(m_sceneObjects[k]);
            }

            if (m_sceneSkinnedSlots.Count != 0)
            {
                draw.Skinned = true;
                draw.Slots = CollectionsMarshal.AsSpan(m_sceneSkinnedSlots);
                draw.Objects = CollectionsMarshal.AsSpan(m_sceneSkinnedObjects);
                each(draw);
            }

            if (m_sceneBindSlots.Count != 0)
            {
                draw.Skinned = false;
                draw.Slots = CollectionsMarshal.AsSpan(m_sceneBindSlots);
                draw.Objects = CollectionsMarshal.AsSpan(m_sceneBindObjects);
                each(draw);
            }
        }
    }

    /// A mesh scene's stand in head for a batch, shared by every member: the batch's mesh and
    /// materials, its one member's overrides when it draws alone, and the rest as a plain mesh's.
    private MeshRenderData BatchHead(MeshScene scene, MeshBatchView batch,
        ReadOnlySpan<uint> members)
    {
        MeshRenderData head = m_sceneHead;
        head.RendererId = RendererId;
        head.EntityId = 0;
        head.Scene = 0;

        // A faded batch draws dithered (ConfigFor).
        head.Fade = batch.Faded ? 1.0f : 0.0f;
        head.Mesh = batch.Mesh;
        head.Material = batch.Materials.IsEmpty ? null : batch.Materials.Span[0];
        head.SubmeshMaterials = (batch.Materials.Length > 1) ? batch.Materials : default;
        head.Overrides = default;
        head.OverrideVersion = 0;
        if (batch.Alone)
        {
            // Its one member's own properties: the forward draws with instances of its own
            // (InstanceFor), kept by its scene and entity, as its item's would be.
            MeshObjectDescription only = scene.Description(members[0]);
            head.Overrides = only.Overrides;
            head.OverrideVersion = only.OverrideVersion;
            head.Scene = only.Scene;
            head.EntityId = only.EntityId;
        }

        head.BoneMatrices = default;
        head.PreviousBoneMatrices = default;
        head.BoneSlotted = false;
        head.LodBias = 0.0f;
        head.MultiMesh = false;
        return head;
    }

    /// The same for members of it drawn together: the level forced, the category's slots alone.
    private MeshRenderData BatchHead(MeshScene scene, in SceneBatchDraw draw)
    {
        MeshRenderData head = BatchHead(scene, scene.Batch(draw.Batch),
            scene.BatchMembers(draw.Batch));
        head.ForceLod = (int)draw.Level;
        head.Category = draw.Category;
        head.CategorySlots = draw.Split;
        return head;
    }

    /// Members of one batch a pass draws together: at one level of detail, in one category, and all
    /// with bones this frame (`Skinned`) or none.
    private ref struct SceneBatchDraw
    {
        /// The batch's run in MeshSceneBatches, and its index in the scene.
        public int Run;
        public uint Batch;

        public uint Level;
        public ushort Category;

        /// Its slots draw in several categories: this one's alone.
        public bool Split;
        public bool Skinned;
        public bool Faded;

        /// The members' instance slots, and their objects.
        public ReadOnlySpan<uint> Slots;
        public ReadOnlySpan<uint> Objects;
    }

    /// A retained mesh scene's records on the GPU (UploadMeshScene).
    private sealed class RetainedInstances
    {
        public RetainedInstances(IDevice device, uint framesInFlight) =>
            Gpu = new GpuRecordBuffer<MeshInstanceData>(device, framesInFlight,
                "mesh.scene.instances");

        public GpuRecordBuffer<MeshInstanceData> Gpu { get; }

        public BindGroupHandle Group { get; set; } = BindGroupHandle.Invalid;

        public uint GroupGeneration { get; set; }

        /// The offsets ring's, which the group binds too.
        public uint GroupOffsetsGeneration { get; set; }

        /// The material table's buffer, likewise.
        public BufferHandle GroupMaterials { get; set; } = BufferHandle.Invalid;

        public InstanceTableFrameStats Stats;

        /// A posed object's bone bases this frame, by object index, valid where `BonesFrame` holds
        /// this frame's clock (UploadSkinning).
        public List<BoneSlot> Bones { get; } = [];

        public List<uint> BonesFrame { get; } = [];
    }

    /// A pass's grouping of a mesh scene: each drawn batch's visible members as member keys
    /// (DrawItemSorter.MemberKey), sorted, every batch in a region of one array.
    /// The groupings stay for their capacity, but not what they were grouped for: a view or a
    /// scene gone since (a game tab's run stopped) would be kept alive by a grouping no frame
    /// matches again, and with it everything of that scene's, a reloaded game's code included.
    /// Only a grouping of the current frame is ever matched, so the last frame's let go.
    private void ForgetLastFramesGroupings()
    {
        foreach (MeshSceneGrouping grouping in m_viewGroupings)
        {
            grouping.View = null;
            grouping.Scene = null;
        }

        m_passGrouping.View = null;
        m_passGrouping.Scene = null;
    }

    private sealed class MeshSceneGrouping
    {
        public List<ulong> Keys { get; } = [];

        public List<ulong> Scratch { get; } = [];

        public List<RememberedLevel> Remembered { get; } = [];

        public List<Run> Runs { get; } = [];

        public List<Chunk> Chunks { get; } = [];

        /// The runs as jobs of about GroupChunkMembers visible members
        /// (DrawItemSorter.SplitByWeight): each job's first, then the count.
        public List<uint> RunJobs { get; } = [];

        /// What it was grouped for (a camera view's, shared by its prepass and forward): the
        /// frame's m_frameClock, the view, the scene (BORROWED) and both matrices.
        public uint Frame { get; set; } = uint.MaxValue;

        public RenderView? View { get; set; }

        public MeshScene? Scene { get; set; }

        public Float4x4 ViewProj { get; set; } = Float4x4.Identity();

        public Float4x4 ViewMatrix { get; set; } = Float4x4.Identity();

        public struct Run
        {
            /// The scene's batch index.
            public uint Batch;

            /// Its region's first key.
            public uint Base;

            /// Its visible members.
            public uint Count;

            public Run(uint batch, uint regionBase, uint count)
            {
                Batch = batch;
                Base = regionBase;
                Count = count;
            }
        }

        /// A part of a run's members culled together (on one thread), and what it kept.
        public struct Chunk
        {
            /// Its run's index in Runs.
            public uint RunIndex;

            /// Its first member, and where in the run's region it writes.
            public uint First;
            public uint Members;

            /// The members it kept, from `First`.
            public uint Visible;

            /// The levels it would remember, from `First` in Remembered.
            public uint Remembered;

            public Chunk(uint run, uint first, uint members)
            {
                RunIndex = run;
                First = first;
                Members = members;
                Visible = 0;
                Remembered = 0;
            }
        }

        /// A level a batch's member would have remembered (ChooseLod), written once every chunk is
        /// done.
        public struct RememberedLevel
        {
            public LodKey Key;
            public uint Level;

            public RememberedLevel(LodKey key, uint level)
            {
                Key = key;
                Level = level;
            }
        }
    }

    /// A mesh scene's batches the batch path draws, each with its region of keys and its chunks:
    /// the same for every pass of a frame, so the frame's first grouping finds them (BatchesFor)
    /// and every other copies them, rather than asking each batch's materials and mesh again.
    private sealed class MeshSceneBatches
    {
        /// Each drawn batch with its region; Count stays 0 (a grouping counts its own).
        public List<MeshSceneGrouping.Run> Runs { get; } = [];

        public List<MeshSceneGrouping.Chunk> Chunks { get; } = [];

        /// The chunks as jobs of about GroupChunkMembers members (DrawItemSorter.SplitByWeight):
        /// each job's first, then the count.
        public List<uint> ChunkJobs { get; } = [];

        /// Each run's kinds, and its materials' values, a slot each.
        public List<RunKind> Kinds { get; } = [];

        public List<SlotValue> SlotValues { get; } = [];

        /// The runs' members, together.
        public uint Members { get; set; }

        /// The m_frameClock they were found in.
        public uint Frame { get; set; } = uint.MaxValue;
    }
}
