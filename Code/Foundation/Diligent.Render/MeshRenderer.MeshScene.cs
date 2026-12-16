using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
    /// What GroupMeshScene hands each drawable batch, level of detail and category to.
    ///
    /// A DELEGATE TYPE of its own, where the Beef wrote the signature inline: a span is a ref
    /// struct, which C# allows as a delegate's parameter but not as a type argument, so
    /// Action&lt;...&gt; could not carry these.
    private delegate void MeshSceneDraw(MeshRenderData head, GpuMesh mesh, bool skinned,
        ReadOnlySpan<uint> slots, ReadOnlySpan<uint> objects);

    /// A kind's group not resolved yet this pass. The merger's own -1 is a kind that resolved to
    /// nothing, whose batches are skipped.
    private const int KindUnresolved = -2;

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
        BufferHandle buffer = retained.Gpu.Buffer;
        BufferHandle offsets = m_offsetsRing.Buffer;
        if (!buffer.IsValid || !offsets.IsValid
            || (retained.Group.IsValid && (retained.GroupGeneration == retained.Gpu.Generation)
                && (retained.GroupOffsetsGeneration == m_offsetsRing.Generation)))
        {
            return;
        }

        // The same layout as the instance table's group: the shaders index the instances by the
        // offsets' slot, here a slot of the mesh scene, and read the offsets from the shared ring
        // at each draw's own run (the dynamic offset).
        ReleaseBindGroup(retained.Group);
        retained.Group = BindGroupHandle.Invalid;
        if (!CreateInstanceGroup(buffer, retained.Gpu.Capacity, offsets)
            .TryGetValue(out BindGroupHandle created))
        {
            return;
        }

        retained.Group = created;
        retained.GroupGeneration = retained.Gpu.Generation;
        retained.GroupOffsetsGeneration = m_offsetsRing.Generation;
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

        // Batches are by material. Those whose constants the material table serves draw alike when
        // their textures do, and are drawn together (InstancedDrawMerger compares what they resolve
        // to). Room for all of them first: the table growing between two of its groups would let
        // the earlier one go.
        InstancedDrawMerger merger = m_drawMerger;
        merger.Clear();
        MeshSceneBatches batches = BatchesFor(scene);
        FindForwardKinds(scene, batches);
        GroupMeshScene(context, scene, false, batches.ForwardKinds, batches.ForwardKindCount, null,
            (head, mesh, skinned, slots, objects) =>
        {
            Material? material = head.Material ?? m_defaultMaterial;
            PipelineConfig config = ConfigFor(head, context);
            if (skinned)
            {
                config.VertexLayout = VertexLayoutType.SkinnedMesh;
                config.ShaderFlags |= ShaderFlags.Skinned;
            }

            // One material over the whole mesh: an instance carries one index.
            uint tableIndex = 0;
            BindGroupHandle tableGroup = BindGroupHandle.Invalid;
            if (!skinned && (material != null) && head.SubmeshMaterials.IsEmpty
                && !head.CategorySlots && MaterialTable.Serves(material, config)
                && m_materialTable.TryUse(InstanceFor(head, 0, material), m_frameClock,
                    out tableIndex, out tableGroup))
            {
                config.ShaderFlags |= ShaderFlags.MaterialTable;
            }

            EmitInstanced(context, viewOffset, clusterBindGroup, head, mesh, config, material,
                skinned, 0, 0, instances, merger.Open(), tableGroup);
            int group = merger.Join();
            NoteKindGroup(head, group);
            if (group < 0)
            {
                return;
            }

            // Each member's own fade (0 in an unfaded batch) and bones, as an item's; the table's
            // index in the place of the bones a mesh it serves has none of.
            for (int k = 0; k < slots.Length; k++)
            {
                BoneSlot? bones = skinned ? SceneBones(retained, objects[k]) : null;
                merger.Add(group, new MeshDrawOffsets(slots[k],
                    (bones != null) ? bones.Value.Base : tableIndex,
                    (bones != null) ? bones.Value.PrevBase : 0,
                    scene.Description(objects[k]).Fade));
            }
        });

        m_materialTable.Flush();
        EmitMerged(merger, "forward (mesh scene)", outDraws);
    }

    /// Writes the merger's instances into the offsets ring, a run a group, and appends its draws.
    private unsafe void EmitMerged(InstancedDrawMerger merger, string label,
        List<ResolvedDraw> outDraws)
    {
        for (int g = 0; g < merger.GroupCount; g++)
        {
            uint count = merger.CountOf(g);
            DynamicUniformRange offsets = m_offsetsRing.AllocateRange(count, m_offsetsAlign);
            if (!offsets.Ok)
            {
                WarnInstanceRingFull(label, count);
                continue;
            }

            merger.Place(g, (MeshDrawOffsets*)offsets.Ptr, offsets.ByteOffset);
        }

        m_sceneDraws += merger.Emit(outDraws);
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

        // Batches are by material, which most of these draws do not read: those that resolve alike
        // are drawn together (InstancedDrawMerger).
        InstancedDrawMerger merger = m_drawMerger;
        merger.Clear();
        MeshSceneBatches batches = BatchesFor(scene);
        GroupMeshScene(context, scene, pass == MeshSceneDepthPass.Shadow, batches.DepthKinds,
            batches.DepthKindCount, pass,
            (head, mesh, skinned, slots, objects) =>
        {
            if ((pass == MeshSceneDepthPass.Prepass)
                && (head.Category != RenderCategories.Opaque))
            {
                // The prepass draws opaque meshes only, as for items.
                NoteKindGroup(head, -1);
                return;
            }

            EmitDepthInstanced(context, shadowViewOffset, head, mesh, skinned, 0, 0, instances,
                pick, merger.Open());
            int group = merger.Join();
            NoteKindGroup(head, group);
            if (group < 0)
            {
                return;
            }

            for (int k = 0; k < slots.Length; k++)
            {
                BoneSlot? bones = skinned ? SceneBones(retained, objects[k]) : null;
                uint boneBase = (bones != null) ? bones.Value.Base : 0;
                if (pick)
                {
                    // Each instance writes its own entity (index plus one, generation).
                    merger.Add(group, PickOffsets(slots[k], boneBase,
                        scene.DescriptionAt(objects[k]).EntityId));
                }
                else
                {
                    merger.Add(group, new MeshDrawOffsets(slots[k], boneBase,
                        (bones != null) ? bones.Value.PrevBase : 0, 0.0f));
                }
            }
        });

        EmitMerged(merger, label, outDraws);
    }

    /// A pick instance's offsets: its slot and bones, and the entity it writes (index plus one,
    /// generation).
    private static MeshDrawOffsets PickOffsets(uint slot, uint boneBase, ulong entity) =>
        Unsafe.BitCast<MeshPickDrawOffsets, MeshDrawOffsets>(new MeshPickDrawOffsets(slot,
            boneBase, EntityTag.Generation(entity), EntityTag.Index(entity) + 1));

    /// Keeps the group the kind being resolved draws in (m_sceneKind; none for a batch of no
    /// kind), at the level its head forces.
    private void NoteKindGroup(MeshRenderData head, int group)
    {
        if (m_sceneKind >= 0)
        {
            m_kindGroups[(m_sceneKind * (int)MaxSceneLods) + head.ForceLod] = group;
        }
    }

    /// Adds a run's visible members to the groups its kind draws in, with nothing resolved. False,
    /// and nothing added, when one of its members' levels has not been resolved this pass: the
    /// run then goes the whole way, which resolves it for the rest of its kind. `pass` is null in
    /// the forward pass, whose instances carry the run's entry in the material table.
    private bool AddPlainRun(MeshScene scene, MeshSceneGrouping grouping,
        MeshSceneGrouping.Run run, int kind, uint tableIndex, MeshSceneDepthPass? pass)
    {
        ReadOnlySpan<int> groups = CollectionsMarshal.AsSpan(m_kindGroups)
            .Slice(kind * (int)MaxSceneLods, (int)MaxSceneLods);
        ReadOnlySpan<ulong> keys = CollectionsMarshal.AsSpan(grouping.Keys)
            .Slice((int)run.Base, (int)run.Count);
        foreach (ulong key in keys)
        {
            if (groups[(int)DrawItemSorter.MemberKeyLevel(key)] == KindUnresolved)
            {
                return false;
            }
        }

        ReadOnlySpan<uint> members = scene.BatchMembers(run.Batch);
        foreach (ulong key in keys)
        {
            int group = groups[(int)DrawItemSorter.MemberKeyLevel(key)];
            if (group < 0)
            {
                continue;
            }

            uint k = DrawItemSorter.MemberKeyIndex(key);
            uint slot = run.FirstSlot + k;
            MeshDrawOffsets offsets = pass switch
            {
                null => new MeshDrawOffsets(slot, tableIndex, 0,
                    scene.DescriptionAt(members[(int)k]).Fade),
                MeshSceneDepthPass.Pick => PickOffsets(slot, 0,
                    scene.DescriptionAt(members[(int)k]).EntityId),
                _ => new MeshDrawOffsets(slot, 0, 0, 0.0f),
            };
            m_drawMerger.Add(group, offsets);
        }

        return true;
    }

    /// The kind a batch's depth like draws are of, or -1 when its own materials must be asked: two
    /// batches of one kind resolve to the same draws in any depth prepass, shadow or pick pass.
    /// That holds for a rigid mesh under one opaque material that binds nothing in those passes
    /// (DepthLikeFor), of which only the faces count.
    private static int DepthKindOf(MeshSceneBatches batches, MeshBatchView batch)
    {
        Material? material = (batch.Materials.Length == 1) ? batch.Materials.Span[0] : null;
        if ((material == null) || batch.Skinned
            || (material.Pipeline.BlendMode != BlendMode.Opaque)
            || (material.EffectGroupCount != 0)
            || !string.IsNullOrEmpty(material.DepthShaderName)
            || !string.IsNullOrEmpty(material.PickShaderName)
            || (RenderCategories.MeshSlotCategory(material, batch.Faded ? 1.0f : 0.0f)
                != batch.Category))
        {
            return -1;
        }

        DepthKind key = new DepthKind(batch.Mesh!.Uid, batch.Category, batch.Faded,
            material.Pipeline.CullMode);
        if (!batches.DepthKindOf.TryGetValue(key, out int kind))
        {
            kind = batches.DepthKindCount++;
            batches.DepthKindOf[key] = kind;
        }

        return kind;
    }

    /// Each run's forward kind (-1: none) and its material's entry in the table: batches of one
    /// depth kind whose materials have the same pipeline state and the same maps forward draw
    /// alike too. Found by the frame's first forward pass of the scene and kept for its others,
    /// unless the table grew meanwhile and its groups with it.
    private void FindForwardKinds(MeshScene scene, MeshSceneBatches batches)
    {
        // Room for every batch first: the table growing between two of its groups would let the
        // earlier one go.
        m_materialTable.Reserve(scene.BatchIndexEnd);
        if ((batches.ForwardFrame == m_frameClock)
            && (batches.ForwardGeneration == m_materialTable.Generation))
        {
            return;
        }

        batches.ForwardFrame = m_frameClock;
        batches.ForwardGeneration = m_materialTable.Generation;
        batches.ForwardKinds.Clear();
        batches.TableIndices.Clear();
        batches.ForwardKindOf.Clear();
        batches.ForwardKindStates.Clear();
        MeshRenderData head = m_sceneHead;
        for (int r = 0; r < batches.Runs.Count; r++)
        {
            int kind = -1;
            uint tableIndex = 0;
            int depthKind = batches.DepthKinds[r];
            if (depthKind >= 0)
            {
                MeshBatchView batch = scene.Batch(batches.Runs[r].Batch);
                Material material = batch.Materials.Span[0]!;
                SetOwnProperties(head, scene, batch, scene.BatchMembers(batches.Runs[r].Batch));
                if (MaterialTable.Serves(material, material.Pipeline)
                    && m_materialTable.TryUse(InstanceFor(head, 0, material), m_frameClock,
                        out tableIndex, out BindGroupHandle group))
                {
                    kind = ForwardKindOf(batches, (depthKind, group.Key), material.Pipeline);
                }
            }

            batches.ForwardKinds.Add(kind);
            batches.TableIndices.Add(tableIndex);
        }
    }

    /// The forward kind of a depth kind drawn with one table group under `state`, compared whole.
    private static int ForwardKindOf(MeshSceneBatches batches, (int Depth, ulong Group) key,
        in PipelineConfig state)
    {
        int first = batches.ForwardKindOf.TryGetValue(key, out int found) ? found : -1;
        Span<MeshSceneBatches.ForwardState> states =
            CollectionsMarshal.AsSpan(batches.ForwardKindStates);
        for (int kind = first; kind >= 0; kind = states[kind].Next)
        {
            if (states[kind].Pipeline.Equals(state))
            {
                return kind;
            }
        }

        batches.ForwardKindStates.Add(new MeshSceneBatches.ForwardState(state, first));
        batches.ForwardKindOf[key] = batches.ForwardKindCount - 1;
        return batches.ForwardKindCount - 1;
    }

    /// Gives a stand in head what its batch's one member overrides, or nothing.
    private static void SetOwnProperties(MeshRenderData head, MeshScene scene,
        MeshBatchView batch, ReadOnlySpan<uint> members)
    {
        head.EntityId = 0;
        head.Scene = 0;
        head.Overrides = default;
        head.OverrideVersion = 0;
        if (batch.Alone)
        {
            // Its one member's own properties: the forward draws with instances of its own
            // (InstanceFor), kept by its scene and entity, as its item's would be.
            ref readonly MeshObjectDescription only = ref scene.DescriptionAt(members[0]);
            head.Overrides = only.Overrides;
            head.OverrideVersion = only.OverrideVersion;
            head.Scene = only.Scene;
            head.EntityId = only.EntityId;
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
        batches.DepthKinds.Clear();
        batches.DepthKindOf.Clear();
        batches.DepthKindCount = 0;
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

            batches.Runs.Add(new MeshSceneGrouping.Run(b, batch.FirstSlot, total, 0));
            batches.DepthKinds.Add(DepthKindOf(batches, batch));
            total += (uint)scene.BatchMembers(b).Length;
        }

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
                GlobalJobSystem.Current!.ParallelFor(chunkJobCount, j =>
                {
                    // The level's stand in is this job's own: chunks choose on many threads at
                    // once.
                    MeshRenderData lodItem = new MeshRenderData();
                    for (uint c = batches.ChunkJobs[j]; c < batches.ChunkJobs[j + 1]; c++)
                    {
                        GroupChunk(context, scene, grouping, (int)c, frustum, castersOnly,
                            byDepth, lodItem);
                    }
                }, 1);
            }
            else
            {
                MeshRenderData lodItem = new MeshRenderData();
                for (int c = 0; c < chunkCount; c++)
                {
                    GroupChunk(context, scene, grouping, c, frustum, castersOnly, byDepth,
                        lodItem);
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

            // The sorts likewise, a job holding runs of about GroupChunkMembers visible members.
            DrawItemSorter.SplitByWeight((uint)runCount, GroupChunkMembers,
                r => grouping.Runs[(int)r].Count, grouping.RunJobs);
            int runJobCount = (runCount > 0) ? grouping.RunJobs.Count - 1 : 0;
            if (parallel && (runJobCount > 1))
            {
                GlobalJobSystem.Current!.ParallelFor(runJobCount, j =>
                {
                    for (uint r = grouping.RunJobs[j]; r < grouping.RunJobs[j + 1]; r++)
                    {
                        SortRun(grouping, (int)r, byDepth);
                    }
                }, 1);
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

    /// One chunk of one batch's members: culled, their levels chosen and their keys written into
    /// its own part of its batch's region. This job's alone, so the spans are taken here rather
    /// than handed in. `lodItem` is the job's stand in for choosing a level.
    private void GroupChunk(RenderRecordContext context, MeshScene scene,
        MeshSceneGrouping grouping, int c, BoundingFrustum frustum, bool castersOnly,
        bool byDepth, MeshRenderData lodItem)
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
            ref readonly MeshObjectDescription description = ref scene.DescriptionAt(objectIndex);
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

            lodItem.Mesh = batch.Mesh;
            lodItem.WorldCenter = center;
            lodItem.WorldRadius = sphere.W;
            lodItem.LodBias = description.LodBias;
            lodItem.ForceLod = description.ForceLod;
            lodItem.EntityId = description.EntityId;
            LodChoice choice = ChooseLod(context, lodItem);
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
    /// with visible members, a stand in head (the batch's mesh and materials, the level forced) per
    /// opaque or masked category its slots draw in, the members' slots and their objects, nearest
    /// first in a camera pass. A skinned batch's members with bones this frame draw `skinned`,
    /// apart from any without. A camera view's prepass and forward share one grouping
    /// (GroupingFor).
    ///
    /// `kinds` names each run's kind (-1: none), of `kindCount`: only the first run of a kind to
    /// show a level goes to `each`, which notes the group it joined (NoteKindGroup); the rest of
    /// the kind is added to that group here (AddPlainRun). `pass` is null for the forward.
    private void GroupMeshScene(RenderRecordContext context, MeshScene scene, bool castersOnly,
        List<int> kinds, int kindCount, MeshSceneDepthPass? pass, MeshSceneDraw each)
    {
        CollectionsMarshal.SetCount(m_kindGroups, kindCount * (int)MaxSceneLods);
        CollectionsMarshal.AsSpan(m_kindGroups).Fill(KindUnresolved);
        List<uint>? tableIndices = (pass == null) ? m_sceneBatches[scene].TableIndices : null;
        RetainedInstances? retained = RetainedOf(scene);
        while (m_sceneLodSlots.Count < (int)MaxSceneLods)
        {
            m_sceneLodSlots.Add([]);
        }

        while (m_sceneLodObjects.Count < (int)MaxSceneLods)
        {
            m_sceneLodObjects.Add([]);
        }

        MeshSceneGrouping grouping = GroupingFor(context, scene, castersOnly);
        for (int r = 0; r < grouping.Runs.Count; r++)
        {
            MeshSceneGrouping.Run run = grouping.Runs[r];
            if (run.Count == 0)
            {
                continue;
            }

            m_sceneKind = kinds[r];
            if ((m_sceneKind >= 0) && AddPlainRun(scene, grouping, run, m_sceneKind,
                (tableIndices != null) ? tableIndices[r] : 0, pass))
            {
                continue;
            }

            MeshBatchView batch = scene.Batch(run.Batch);

            // Looked up again rather than kept: an upload between the passes may move what it
            // points at.
            if (!m_meshes.GetOrUpload(batch.Mesh).TryGetValue(out GpuMesh gpuMesh))
            {
                continue;
            }

            ReadOnlySpan<uint> members = scene.BatchMembers(run.Batch);
            for (int lod = 0; lod < (int)MaxSceneLods; lod++)
            {
                m_sceneLodSlots[lod].Clear();
                m_sceneLodObjects[lod].Clear();
            }

            for (uint i = 0; i < run.Count; i++)
            {
                ulong key = grouping.Keys[(int)(run.Base + i)];
                uint k = DrawItemSorter.MemberKeyIndex(key);
                int lod = (int)DrawItemSorter.MemberKeyLevel(key);
                m_sceneLodSlots[lod].Add(batch.FirstSlot + k);
                m_sceneLodObjects[lod].Add(members[(int)k]);
            }

            for (int lod = 0; lod < (int)MaxSceneLods; lod++)
            {
                List<uint> slots = m_sceneLodSlots[lod];
                if (slots.Count == 0)
                {
                    continue;
                }

                EmitBatchLod(scene, batch, members, gpuMesh, lod, retained, each);
            }
        }
    }

    /// One batch's one level of detail: the stand in head every member of it shares, then a draw
    /// per opaque or masked category its slots draw in, skinned members apart from the rest.
    private void EmitBatchLod(MeshScene scene, MeshBatchView batch, ReadOnlySpan<uint> members,
        GpuMesh gpuMesh, int lod, RetainedInstances? retained, MeshSceneDraw each)
    {
        List<uint> slots = m_sceneLodSlots[lod];
        List<uint> objects = m_sceneLodObjects[lod];

        // What every member shares: the batch's mesh and materials, the level forced; the
        // category per draw below; the rest as a plain mesh's.
        MeshRenderData head = m_sceneHead;
        head.RendererId = RendererId;

        // A faded batch draws dithered (ConfigFor).
        head.Fade = batch.Faded ? 1.0f : 0.0f;
        head.Mesh = batch.Mesh;
        head.Material = batch.Materials.IsEmpty ? null : batch.Materials.Span[0];
        head.SubmeshMaterials = (batch.Materials.Length > 1) ? batch.Materials : default;
        SetOwnProperties(head, scene, batch, members);
        head.BoneMatrices = default;
        head.PreviousBoneMatrices = default;
        head.BoneSlotted = false;
        head.LodBias = 0.0f;
        head.ForceLod = lod;
        head.MultiMesh = false;

        // A mesh split by category draws once per opaque or masked category, each its own
        // slots' submeshes (CategorySlots), as extraction's items of it do; its blended
        // slots are the items'.
        bool split = MeshScene.BatchSplitsCategories(batch);
        ReadOnlySpan<ushort> drawn = [RenderCategories.Opaque, RenderCategories.Masked];
        foreach (ushort category in drawn)
        {
            if (split ? !MeshScene.BatchDrawsIn(batch, category) : (category != batch.Category))
            {
                continue;
            }

            head.Category = category;
            head.CategorySlots = split;
            if (!batch.Skinned || !gpuMesh.SkinBuffer.IsValid)
            {
                each(head, gpuMesh, false, CollectionsMarshal.AsSpan(slots),
                    CollectionsMarshal.AsSpan(objects));
                continue;
            }

            // Skinned: the members with bones this frame draw skinned; any the bone pool
            // could not take draw in the bind pose, never with another skeleton's bones.
            m_sceneSkinnedSlots.Clear();
            m_sceneSkinnedObjects.Clear();
            m_sceneBindSlots.Clear();
            m_sceneBindObjects.Clear();
            for (int k = 0; k < objects.Count; k++)
            {
                if (SceneBones(retained, objects[k]) != null)
                {
                    m_sceneSkinnedSlots.Add(slots[k]);
                    m_sceneSkinnedObjects.Add(objects[k]);
                }
                else
                {
                    m_sceneBindSlots.Add(slots[k]);
                    m_sceneBindObjects.Add(objects[k]);
                }
            }

            if (m_sceneSkinnedSlots.Count != 0)
            {
                each(head, gpuMesh, true, CollectionsMarshal.AsSpan(m_sceneSkinnedSlots),
                    CollectionsMarshal.AsSpan(m_sceneSkinnedObjects));
            }

            if (m_sceneBindSlots.Count != 0)
            {
                each(head, gpuMesh, false, CollectionsMarshal.AsSpan(m_sceneBindSlots),
                    CollectionsMarshal.AsSpan(m_sceneBindObjects));
            }
        }
    }

    /// A retained mesh scene's records on the GPU (UploadMeshScene).
    private sealed class RetainedInstances
    {
        public RetainedInstances(IDevice device, uint framesInFlight) =>
            Gpu = new GpuInstanceBuffer(device, framesInFlight, "mesh.scene.instances");

        public GpuInstanceBuffer Gpu { get; }

        public BindGroupHandle Group { get; set; } = BindGroupHandle.Invalid;

        public uint GroupGeneration { get; set; }

        /// The offsets ring's, which the group binds too.
        public uint GroupOffsetsGeneration { get; set; }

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

            /// The batch's first slot, which its members' follow.
            public uint FirstSlot;

            /// Its region's first key.
            public uint Base;

            /// Its visible members.
            public uint Count;

            public Run(uint batch, uint firstSlot, uint regionBase, uint count)
            {
                Batch = batch;
                FirstSlot = firstSlot;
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

        /// The runs' members, together.
        public uint Members { get; set; }

        /// The m_frameClock they were found in.
        public uint Frame { get; set; } = uint.MaxValue;

        /// Each run's kind in the depth like passes, or -1 (DepthKindOf). Asked again every frame
        /// rather than kept: a material can be changed at any time, and tells nobody.
        public List<int> DepthKinds { get; } = [];

        public Dictionary<DepthKind, int> DepthKindOf { get; } = [];

        public int DepthKindCount { get; set; }

        /// Each run's kind in the forward pass, or -1, and its material's entry in the table
        /// (FindForwardKinds), as of the frame and the table's generation below.
        public List<int> ForwardKinds { get; } = [];

        public List<uint> TableIndices { get; } = [];

        /// The first kind of a depth kind and a table group; the rest follow by Next.
        public Dictionary<(int Depth, ulong Group), int> ForwardKindOf { get; } = [];

        public List<ForwardState> ForwardKindStates { get; } = [];

        public int ForwardKindCount => ForwardKindStates.Count;

        public uint ForwardFrame { get; set; } = uint.MaxValue;

        public uint ForwardGeneration { get; set; }

        /// A forward kind's pipeline state, as its materials have it, and the next kind of the
        /// same depth kind and group, or -1.
        public readonly struct ForwardState
        {
            public readonly PipelineConfig Pipeline;
            public readonly int Next;

            public ForwardState(in PipelineConfig pipeline, int next)
            {
                Pipeline = pipeline;
                Next = next;
            }
        }
    }

    /// What a plain batch's depth like draws follow from (MeshRenderer.DepthKindOf).
    private readonly record struct DepthKind(ulong Mesh, ushort Category, bool Faded,
        CullModeConfig CullMode);
}
