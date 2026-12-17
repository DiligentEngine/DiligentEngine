using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.Render;

/// MeshRenderer: the instanced SETS (crowds, vegetation), their persistent per region buffers and
/// the shared offsets ramp every one of them draws through.
public sealed partial class MeshRenderer
{
    /// How many instanced sets the pool holds, for the lifecycle tests.
    public int MultiMeshSetCount => m_multiMeshSets.Count;

    /// Brings every instanced set's persistent buffer up to date and grows the shared ramp to
    /// the largest of them. A static set falls through instantly after its first upload, and
    /// that constant cost per frame is the whole point.
    ///
    /// PUBLIC for the lifecycle tests, which drive the pool directly; UploadSkinning is the
    /// frame's own caller.
    public void UploadMultiMeshes(ReadOnlySpan<ExtractedScene> scenes)
    {
        // One frame, however many scenes it draws: a set ages by frames, not by scenes.
        using ProfileScopeToken multiMeshScope = GlobalProfiler.ProfileScope("mesh.multiMeshes");
        m_multiMeshFrame++;

        // Before any early return: a frame with no sets still ages them.
        EvictStaleMultiMeshSets();

        uint maxCount = 0;
        foreach (ExtractedScene scene in scenes)
        {
            foreach (uint index in scene.MultiMeshItems)
            {
                if (SetOf(scene, index) is MultiMeshRenderData set
                    && (set.InstanceCount > maxCount))
                {
                    maxCount = set.InstanceCount;
                }
            }
        }

        if (maxCount == 0)
        {
            return;
        }

        if (!EnsureRamp(maxCount))
        {
            return;
        }

        foreach (ExtractedScene scene in scenes)
        {
            foreach (uint index in scene.MultiMeshItems)
            {
                if (SetOf(scene, index) is MultiMeshRenderData set)
                {
                    EnsureMultiMeshSet(set);
                }
            }
        }
    }

    /// A test readback of a set's first InstanceSet block for one REGION: its fade window, its
    /// count, its pick id and its own material's row.
    public unsafe bool ReadMultiMeshInstanceSet(ulong key, uint region,
        out MeshInstanceSetData block)
    {
        block = new MeshInstanceSetData();
        if (!m_multiMeshSets.TryGetValue(key, out MultiMeshSet? set))
        {
            return false;
        }

        if (!set.SetBuffer.IsValid || (region >= MultiMeshSet.MaxFramesInFlight))
        {
            return false;
        }

        byte* mapped = (byte*)m_device.Map(set.SetBuffer);
        if (mapped == null)
        {
            return false;
        }

        block = *(MeshInstanceSetData*)(mapped + (region * set.Blocks * ViewSlot));
        m_device.Unmap(set.SetBuffer);
        return true;
    }

    /// A test readback of the TINT written for one instance.
    public unsafe bool ReadMultiMeshInstanceTint(ulong key, uint region, uint index,
        out Color tint)
    {
        tint = new Color(1, 1, 1, 1);
        if (!TryMapInstances(key, region, index, out MultiMeshSet? set,
            out MeshInstanceData record))
        {
            return false;
        }

        tint = record.Tint;
        m_device.Unmap(set!.InstanceBuffer);
        return true;
    }

    /// A test readback: the world matrix uploaded for one instance of one REGION of the set
    /// keyed `key`, false when there is no such set, region or slot.
    ///
    /// Maps the buffer, so it is for a host visible test device and nothing else.
    public unsafe bool ReadMultiMeshInstance(ulong key, uint region, uint index, out Float4x4 world)
    {
        world = Float4x4.Identity();
        if (!TryMapInstances(key, region, index, out MultiMeshSet? set,
            out MeshInstanceData record))
        {
            return false;
        }

        world = record.World;
        m_device.Unmap(set!.InstanceBuffer);
        return true;
    }

    /// The set item at `index` of a scene, or null when the item is not one of this renderer's
    /// instanced sets.
    private MultiMeshRenderData? SetOf(ExtractedScene scene, uint index)
    {
        RenderData? data = scene.Items[(int)index];
        if ((data == null) || (data.RendererId != RendererId))
        {
            return null;
        }

        MeshRenderData mesh = (MeshRenderData)data;
        return mesh.MultiMesh ? (MultiMeshRenderData)mesh : null;
    }

    /// One instance record of one region, with the buffer left MAPPED for the caller to read and
    /// unmap: the two test readbacks differ only in the field they take.
    private unsafe bool TryMapInstances(ulong key, uint region, uint index, out MultiMeshSet? set,
        out MeshInstanceData record)
    {
        record = new MeshInstanceData();
        if (!m_multiMeshSets.TryGetValue(key, out set))
        {
            return false;
        }

        if (!set.InstanceBuffer.IsValid || (region >= MultiMeshSet.MaxFramesInFlight)
            || (index >= set.Capacity))
        {
            return false;
        }

        MeshInstanceData* mapped = (MeshInstanceData*)m_device.Map(set.InstanceBuffer);
        if (mapped == null)
        {
            return false;
        }

        record = mapped[(region * set.Capacity) + index];
        return true;
    }

    /// Grows the shared ramp to hold at least this many slots. Its values are static per
    /// index, so it is filled once per allocation and never rewritten.
    private unsafe bool EnsureRamp(uint count)
    {
        if (m_rampBuffer.IsValid && (count <= m_rampCapacity))
        {
            return true;
        }

        // A frame in flight may still be reading the old one: the device keeps it until it is
        // done.
        if (m_rampBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_rampBuffer);
        }

        // The forward's ramp, then the pick pass's, each a multiple of sixteen entries so the pick
        // part starts on the strictest storage offset alignment (a set's draw binds it there).
        //
        // One ramp holds both layouts. The Beef asserted that at COMPILE time; C# has no static
        // assertion over a type's size, so the claim is checked in a debug build instead.
        Debug.Assert(Unsafe.SizeOf<MeshPickDrawOffsets>() == Unsafe.SizeOf<MeshDrawOffsets>(),
            "one ramp holds both offset layouts, so they must be the same size");

        uint capacity = MultiMeshRegionCapacity(count);
        BufferDesc desc = new BufferDesc
        {
            Size = 2 * (ulong)capacity * (ulong)Unsafe.SizeOf<MeshDrawOffsets>(),
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.multimesh.ramp",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out m_rampBuffer))
        {
            m_rampCapacity = 0;
            return false;
        }

        byte* mapped = (byte*)m_device.Map(m_rampBuffer);
        if (mapped != null)
        {
            MeshDrawOffsets* forward = (MeshDrawOffsets*)mapped;
            MeshPickDrawOffsets* pick = (MeshPickDrawOffsets*)(mapped
                + (capacity * (uint)Unsafe.SizeOf<MeshDrawOffsets>()));
            for (uint i = 0; i < capacity; i++)
            {
                forward[i] = new MeshDrawOffsets(i, 0, 0, 0.0f);
                pick[i] = new MeshPickDrawOffsets(i, 0, 0, 0);
            }

            m_device.Unmap(m_rampBuffer);
        }

        m_rampCapacity = capacity;
        return true;
    }

    /// Releases a set's bind groups, which are then made again before it draws (the device keeps
    /// them while frames in flight use them).
    private void ReleaseSetGroups(MultiMeshSet set)
    {
        foreach (BindGroupHandle made in set.Groups)
        {
            BindGroupHandle group = made;
            m_device.DestroyBindGroup(ref group);
        }

        set.Groups.Clear();
        set.GroupsOffsets = BufferHandle.Invalid;
    }

    /// Releases one set's GPU objects (the device keeps them while frames in flight use them).
    private void ReleaseMultiMeshSet(MultiMeshSet set)
    {
        ReleaseSetGroups(set);
        if (set.InstanceBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.InstanceBuffer);
        }

        if (set.OffsetsBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.OffsetsBuffer);
        }

        if (set.SetBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.SetBuffer);
        }

        set.Capacity = 0;
        set.OffsetsCapacity = 0;
        set.Blocks = 0;
    }

    /// The material a set's InstanceSet block is for, and the slot its overrides are by: the set's
    /// own for block nought (the default one when it has none), its submesh slot's for the rest,
    /// null for an empty slot.
    private Material? SetBlockMaterial(MultiMeshRenderData multiMesh, uint block, out uint slot)
    {
        slot = (block == 0) ? 0 : block - 1;
        return (block == 0)
            ? multiMesh.Material ?? m_defaultMaterial
            : multiMesh.SubmeshMaterials.Span[(int)slot];
    }

    /// Drops the sets whose last extraction is further back than the eviction window.
    private void EvictStaleMultiMeshSets()
    {
        if (m_multiMeshSets.Count == 0)
        {
            return;
        }

        List<ulong> stale = [];
        foreach (KeyValuePair<ulong, MultiMeshSet> pair in m_multiMeshSets)
        {
            if ((m_multiMeshFrame - pair.Value.LastFrame) > MultiMeshEvictFrames)
            {
                stale.Add(pair.Key);
            }
        }

        foreach (ulong key in stale)
        {
            if (m_multiMeshSets.Remove(key, out MultiMeshSet? set))
            {
                ReleaseMultiMeshSet(set);
            }
        }
    }

    /// Brings one set's persistent buffer and its per region groups up to date, reallocating
    /// on first sight or a grow and re-uploading only when the version has moved.
    private unsafe void EnsureMultiMeshSet(MultiMeshRenderData multiMesh)
    {
        if (!m_multiMeshSets.TryGetValue(multiMesh.Key, out MultiMeshSet? set))
        {
            set = new MultiMeshSet();
            m_multiMeshSets[multiMesh.Key] = set;
        }

        set.LastFrame = m_multiMeshFrame;

        uint regions = System.Math.Min(m_framesInFlight, MultiMeshSet.MaxFramesInFlight);
        uint region = m_frameIndex % regions;
        set.Region = region;

        // The whole list when the item carries one: a faded set draws a prefix of it.
        uint uploadCount = System.Math.Max(multiMesh.InstanceCount, multiMesh.UploadCount);

        if (!set.InstanceBuffer.IsValid || (uploadCount > set.Capacity))
        {
            if (!GrowMultiMeshSet(set, uploadCount, regions))
            {
                return;
            }
        }

        set.Count = multiMesh.InstanceCount;
        uint blocks = 1 + (uint)multiMesh.SubmeshMaterialCount;
        if ((!set.SetBuffer.IsValid || (set.Blocks != blocks)) && !MakeSetBlocks(set, blocks))
        {
            return;
        }

        // This frame's InstanceSet, in its own region so the GPU's read of the last frame's is
        // untouched: the fade window, the count each instance's rank divides by (the whole list,
        // of which a faded set draws a prefix), the one entity the set picks as, and the row of the
        // block's material.
        CollectionsMarshal.SetCount(set.Rows, (int)blocks);
        CollectionsMarshal.AsSpan(set.Rows).Clear();
        {
            byte* mapped = (byte*)m_device.Map(set.SetBuffer);
            if (mapped != null)
            {
                MeshInstanceSetData block = new MeshInstanceSetData
                {
                    FadeStart = multiMesh.FadeStart,
                    FadeEnd = multiMesh.FadeEnd,
                    InstanceCount = System.Math.Max(uploadCount, 1u),
                    PickIndex = EntityTag.Index(multiMesh.EntityId) + 1,
                    PickGeneration = EntityTag.Generation(multiMesh.EntityId),
                };

                for (uint b = 0; b < blocks; b++)
                {
                    block.MaterialRow = 0;
                    if (SetBlockMaterial(multiMesh, b, out uint slot) is Material material)
                    {
                        MaterialInstance instance = InstanceFor(multiMesh, slot, material);
                        block.MaterialRow = InTable(instance)
                            ? instance.Table.ConstantsRow + 1
                            : 0;
                    }

                    set.Rows[(int)b] = block.MaterialRow;
                    *(MeshInstanceSetData*)(mapped + (((region * blocks) + b) * ViewSlot)) = block;
                }

                m_device.Unmap(set.SetBuffer);
            }
        }

        // A frame writes ONLY its own region while the GPU reads the previous one, which is
        // what makes this hazard free, and only when that region is behind the item: a new
        // version, so a static set writes once per region and a per frame dynamic one every
        // frame, or a draw count above what the region was last written with, whose tail
        // would otherwise be stale bytes, and stale differently per region.
        bool behind = (set.RegionVersion[(int)region] != multiMesh.Version)
            || (set.RegionCount[(int)region] < uploadCount);
        if (behind && set.InstanceBuffer.IsValid && !multiMesh.Transforms.IsEmpty)
        {
            MeshInstanceData* mapped = (MeshInstanceData*)m_device.Map(set.InstanceBuffer);
            if (mapped != null)
            {
                ReadOnlySpan<Float4x4> transforms = multiMesh.Transforms.Span;
                ReadOnlySpan<Color> tints = multiMesh.Tints.Span;
                MeshInstanceData* destination = mapped + (region * set.Capacity);
                for (uint i = 0; i < uploadCount; i++)
                {
                    Color tint = !tints.IsEmpty ? tints[(int)i] : multiMesh.Color;

                    // Static content has no motion, so the previous world is the current one.
                    destination[i] = new MeshInstanceData(transforms[(int)i],
                        transforms[(int)i], tint);
                }

                m_device.Unmap(set.InstanceBuffer);
                set.RegionVersion[(int)region] = multiMesh.Version;
                set.RegionCount[(int)region] = uploadCount;
            }
        }

        // A skinned crowd needs its own offsets buffer, whose bone bases change every frame.
        // It is allocated here and FILLED once the pool's base is known.
        set.Skinned = !multiMesh.PosePool.IsEmpty && (multiMesh.PoseCount > 0)
            && (multiMesh.PoseBoneCount > 0);

        if (set.Skinned
            && (!set.OffsetsBuffer.IsValid || (multiMesh.InstanceCount > set.OffsetsCapacity))
            && !GrowMultiMeshOffsets(set, multiMesh.InstanceCount))
        {
            return;
        }

        // Set one groups per region, each over its own slice of the instance buffer so the
        // shader's Instances[i] indexes within the bound region, one for each InstanceSet block,
        // with the set's draw offsets: its own when skinned, the shared ramp when not, a window of
        // one part bound at the draw's part by its dynamic offset. Made again when any of them
        // changes.
        BufferHandle offsets = set.Skinned ? set.OffsetsBuffer : m_rampBuffer;
        ulong window = (ulong)(set.Skinned ? set.OffsetsCapacity : m_rampCapacity)
            * (ulong)Unsafe.SizeOf<MeshDrawOffsets>();
        if (set.InstanceBuffer.IsValid && offsets.IsValid
            && ((set.GroupsOffsets != offsets) || (set.GroupsWindow != window)
                || (set.GroupsMaterials != MaterialRows())))
        {
            MakeMultiMeshGroups(set, offsets, window, regions);
        }
    }

    /// The set's InstanceSet blocks, one per material slot in each region. False when the device
    /// refused the buffer: the set draws nothing this frame.
    private bool MakeSetBlocks(MultiMeshSet set, uint blocks)
    {
        ReleaseSetGroups(set);
        if (set.SetBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.SetBuffer);
        }

        set.Blocks = blocks;
        BufferDesc desc = new BufferDesc
        {
            Size = MultiMeshSet.MaxFramesInFlight * blocks * ViewSlot,
            Usage = BufferUsage.Uniform | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.multimesh.instance-set",
        };

        return m_device.CreateBuffer(desc).TryGetValue(out set.SetBuffer);
    }

    /// The set's instance buffer, large enough for `uploadCount` in every region. False when the
    /// device refused it: the set draws nothing this frame.
    private bool GrowMultiMeshSet(MultiMeshSet set, uint uploadCount, uint regions)
    {
        // A frame in flight may still reference the old buffer and groups: the device keeps
        // them until it is done.
        ReleaseSetGroups(set);
        if (set.InstanceBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.InstanceBuffer);
        }

        // The capacity is ROUNDED so region r's byte offset meets every backend's storage
        // buffer offset alignment.
        uint capacity = MultiMeshRegionCapacity(uploadCount);
        ulong regionBytes = (ulong)capacity * (ulong)Unsafe.SizeOf<MeshInstanceData>();
        BufferDesc desc = new BufferDesc
        {
            Size = regions * regionBytes,
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.multimesh.instances",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            set.Capacity = 0;
            return false;
        }

        set.InstanceBuffer = buffer;

        set.Capacity = capacity;

        // Fresh bytes, so every region is behind.
        for (int r = 0; r < MultiMeshSet.MaxFramesInFlight; r++)
        {
            set.RegionVersion[r] = 0;
            set.RegionCount[r] = 0;
        }

        return true;
    }

    /// A skinned set's own per instance offsets buffer: one region per frame in flight, each the
    /// forward's part then the pick pass's.
    private bool GrowMultiMeshOffsets(MultiMeshSet set, uint instanceCount)
    {
        if (set.OffsetsBuffer.IsValid)
        {
            m_device.DestroyBuffer(ref set.OffsetsBuffer);
        }

        // One region per frame in flight: these are rewritten EVERY frame, so each writes
        // its own while the GPU reads the previous, never the same bytes. Each region holds
        // the forward's part, then the pick pass's, each a multiple of sixteen entries so every
        // part starts on the strictest storage offset alignment (a draw binds it there).
        uint offsetsCapacity = MultiMeshRegionCapacity(instanceCount);
        BufferDesc desc = new BufferDesc
        {
            Size = (ulong)m_framesInFlight * 2 * offsetsCapacity
                * (ulong)Unsafe.SizeOf<MeshDrawOffsets>(),
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.multimesh.offsets",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            set.OffsetsCapacity = 0;
            return false;
        }

        set.OffsetsBuffer = buffer;
        set.OffsetsCapacity = offsetsCapacity;
        return true;
    }

    /// The set's set one groups over `offsets`, one per InstanceSet block. When the device refused
    /// one there are none: tried again next frame, and the set draws nothing until then.
    private void MakeMultiMeshGroups(MultiMeshSet set, BufferHandle offsets, ulong window,
        uint regions)
    {
        ReleaseSetGroups(set);
        BufferHandle materials = MaterialRows();
        ulong regionBytes = (ulong)set.Capacity * (ulong)Unsafe.SizeOf<MeshInstanceData>();
        for (uint at = 0; at < regions * set.Blocks; at++)
        {
            BindGroupEntry[] entries =
            [
                BindGroupEntry.BufferEntry(set.InstanceBuffer,
                    (at / set.Blocks) * regionBytes, regionBytes),
                BindGroupEntry.BufferEntry(set.SetBuffer, at * ViewSlot,
                    (ulong)Unsafe.SizeOf<MeshInstanceSetData>()),
                BindGroupEntry.BufferEntry(offsets, 0, window),
                MaterialRowsEntry(materials),
            ];

            BindGroupDesc bindGroupDesc = new BindGroupDesc
            {
                Layout = m_instanceLayout,
                Entries = entries,
            };

            if (!m_device.CreateBindGroup(bindGroupDesc).TryGetValue(out BindGroupHandle group))
            {
                ReleaseSetGroups(set);
                return;
            }

            set.Groups.Add(group);
        }

        set.GroupsOffsets = offsets;
        set.GroupsMaterials = materials;
        set.GroupsWindow = window;
    }

    /// Fills each skinned set's per instance offsets: the instance's index into its own buffer,
    /// and its pose's base in the shared pool. Once per frame, shared by every pass.
    private unsafe void FillSkinnedMultiMeshOffsets(ExtractedScene scene)
    {
        uint region = m_frameIndex % m_framesInFlight;

        foreach (RenderData? data in scene.Items)
        {
            if ((data == null) || (data.RendererId != RendererId))
            {
                continue;
            }

            MeshRenderData mesh = (MeshRenderData)data;
            if (!mesh.MultiMesh)
            {
                continue;
            }

            MultiMeshRenderData multiMesh = (MultiMeshRenderData)mesh;
            if (multiMesh.PosePool.IsEmpty || (multiMesh.PoseCount == 0)
                || (multiMesh.PoseBoneCount == 0))
            {
                continue;
            }

            if (!m_multiMeshSets.TryGetValue(multiMesh.Key, out MultiMeshSet? set))
            {
                continue;
            }

            if (!set.OffsetsBuffer.IsValid || (set.OffsetsCapacity == 0))
            {
                continue;
            }

            if (!m_boneStart.TryGetValue(multiMesh.PosePool, out BoneSlot pool))
            {
                continue;
            }

            // Write ONLY this frame's region, the GPU reading the previous one: its forward part,
            // then its pick part, OffsetsCapacity entries on.
            uint regionBase = region * 2 * set.OffsetsCapacity;
            MeshDrawOffsets* mapped = (MeshDrawOffsets*)m_device.Map(set.OffsetsBuffer);
            if (mapped == null)
            {
                continue;
            }

            MeshPickDrawOffsets* pickMapped =
                (MeshPickDrawOffsets*)(mapped + regionBase + set.OffsetsCapacity);
            ReadOnlySpan<uint> clips = multiMesh.InstanceClips.Span;

            fixed (uint* poseIndices = multiMesh.PoseIndices.Span)
            {
                for (uint i = 0; i < multiMesh.InstanceCount; i++)
                {
                    // This instance's pose out of the shared palettes, by the caller's policy. The
                    // slot is stable per instance across frames, so the previous pose lines up and
                    // the motion vectors stay right.
                    uint pose = PoseSelection.SelectPose(multiMesh.PoseAssignment, i,
                        multiMesh.PoseCount, poseIndices,
                        !clips.IsEmpty ? clips[(int)i] : 0, multiMesh.PosesPerClip);
                    uint bucket = pose * multiMesh.PoseBoneCount;
                    mapped[regionBase + i] = new MeshDrawOffsets(i, pool.Base + bucket,
                        pool.PrevBase + bucket, 0.0f);

                    // Ids nought: the set's own.
                    pickMapped[i] = new MeshPickDrawOffsets(i, pool.Base + bucket, 0, 0);
                }
            }

            m_device.Unmap(set.OffsetsBuffer);
            set.OffsetsByteOffset = regionBase * (uint)Unsafe.SizeOf<MeshDrawOffsets>();
        }
    }
}
