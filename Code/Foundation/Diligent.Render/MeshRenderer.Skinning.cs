using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.Render;

/// MeshRenderer: the shared skinning pool, its staging ring and its device mirror.
public sealed partial class MeshRenderer
{
    /// Whether the skeleton whose matrices are `boneMatrices` was uploaded this frame (its meshes
    /// draw skinned; else in their bind pose).
    public bool IsSkinUploaded(ReadOnlyMemory<Float4x4> boneMatrices) =>
        m_boneStart.ContainsKey(boneMatrices);

    public override unsafe void UploadSkinning(ReadOnlySpan<ExtractedScene> scenes,
        ICommandEncoder encoder)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        using ProfileScopeToken skinningScope = GlobalProfiler.ProfileScope("mesh.skinning");
        m_boneStart.Clear();
        m_skinnedScratch.Clear();
        if (!m_ready)
        {
            return;
        }

        PrepareMaterials(scenes);

        // Their changed rows, before any pass reads one.
        m_materialTable.Upload(encoder, m_frameIndex);

        // The table's buffer or the offsets ring may be a new one since the scenes' records went up.
        foreach (MeshScene scene in m_frameMeshScenes)
        {
            if (RetainedOf(scene) is RetainedInstances retained)
            {
                EnsureMeshSceneGroup(retained);
            }
        }

        // Every plain mesh's record, before any pass reads one.
        UploadInstances(scenes, encoder);
        UploadMultiMeshes(scenes);

        // Once: bring the out of graph stand ins into the layout their descriptors expect, so
        // they are never sampled while undefined on a frame with no caster.
        if (!m_dummyDepthInit)
        {
            TransitionStandIns(encoder);
            m_dummyDepthInit = true;
        }

        // First the DISTINCT palettes across every scene of the frame, a duplicate skipped. Each
        // per entity caster costs twice its bones: the current slab and the previous one. All of
        // them at once: the pool grows (if it must) before this frame's one block is allocated,
        // the only time it may.
        uint total = 0;
        foreach (ExtractedScene scene in scenes)
        {
            foreach (uint index in scene.SkinnedMeshItems)
            {
                RenderData? data = scene.Items[(int)index];
                if ((data == null) || (data.RendererId != RendererId))
                {
                    continue;
                }

                MeshRenderData mesh = (MeshRenderData)data;
                if (mesh.BoneMatrices.IsEmpty || (mesh.BoneCount == 0))
                {
                    continue;
                }

                if ((mesh.Mesh == null) || !mesh.Mesh.IsSkinned)
                {
                    continue;
                }

                if (m_boneStart.ContainsKey(mesh.BoneMatrices))
                {
                    continue;
                }

                m_boneStart[mesh.BoneMatrices] = default;
                m_skinnedScratch.Add(new SkinnedRef
                {
                    Current = mesh.BoneMatrices,
                    Previous = mesh.PreviousBoneMatrices,
                    Count = (uint)mesh.BoneCount,
                    HasPrevious = true,
                });

                total += (uint)mesh.BoneCount * 2;
            }
        }

        // The mesh scenes' skinned objects, as the items: one palette pair each, shared by
        // palette.
        foreach (MeshScene meshScene in m_frameMeshScenes)
        {
            foreach (uint objectIndex in meshScene.Posed)
            {
                MeshPose pose = meshScene.Pose(objectIndex);
                StaticMesh? mesh = meshScene.Description(objectIndex).Mesh;
                if ((mesh == null) || !mesh.IsSkinned || m_boneStart.ContainsKey(pose.Current))
                {
                    continue;
                }

                m_boneStart[pose.Current] = default;
                m_skinnedScratch.Add(new SkinnedRef
                {
                    Current = pose.Current,
                    Previous = pose.Previous,
                    Count = pose.BoneCount,
                    HasPrevious = true,
                });

                total += pose.BoneCount * 2;
            }
        }

        // Then the crowds' POSE POOLS: a set's palettes uploaded once, whatever its size.
        foreach (ExtractedScene scene in scenes)
        {
            foreach (uint index in scene.MultiMeshItems)
            {
                RenderData? data = scene.Items[(int)index];
                if ((data == null) || (data.RendererId != RendererId))
                {
                    continue;
                }

                MeshRenderData mesh = (MeshRenderData)data;
                if (!mesh.MultiMesh)
                {
                    continue;
                }

                MultiMeshRenderData set = (MultiMeshRenderData)mesh;
                if (set.PosePool.IsEmpty || (set.PoseCount == 0) || (set.PoseBoneCount == 0))
                {
                    continue;
                }

                if ((set.Mesh == null) || !set.Mesh.IsSkinned)
                {
                    continue;
                }

                if (m_boneStart.ContainsKey(set.PosePool))
                {
                    continue;
                }

                m_boneStart[set.PosePool] = default;
                uint poolCount = set.PoseCount * set.PoseBoneCount;
                m_skinnedScratch.Add(new SkinnedRef
                {
                    Current = set.PosePool,
                    Previous = set.PreviousPosePool,
                    Count = poolCount,
                    HasPrevious = true,
                });

                total += poolCount * 2;
            }
        }

        if (total == 0)
        {
            m_boneStart.Clear();
            return;
        }

        if ((total > m_boneRing.SlotsPerFrame) && !GrowBonePool(total))
        {
            // Over the cap, or the allocation failed: this frame's casters render unskinned.
            m_boneStart.Clear();
            return;
        }

        DynamicUniformRange block = m_boneRing.AllocateRange(total);
        if (!block.Ok)
        {
            m_boneStart.Clear();
            return;
        }

        // Then write each into the block, current slab then previous, and record its bases.
        uint cursor = 0;
        foreach (SkinnedRef entry in m_skinnedScratch)
        {
            uint count = entry.Count;
            uint slotBase = block.SlotIndex + cursor;
            Float4x4* at = (Float4x4*)block.Ptr + cursor;

            entry.Current.Span[..(int)count].CopyTo(new Span<Float4x4>(at, (int)count));

            if (entry.HasPrevious)
            {
                ReadOnlyMemory<Float4x4> previous =
                    entry.Previous.IsEmpty ? entry.Current : entry.Previous;
                previous.Span[..(int)count].CopyTo(new Span<Float4x4>(at + count, (int)count));
                m_boneStart[entry.Current] = new BoneSlot
                {
                    Base = slotBase,
                    PrevBase = slotBase + count,
                };

                cursor += count * 2;
            }
            else
            {
                m_boneStart[entry.Current] = new BoneSlot
                {
                    Base = slotBase,
                    PrevBase = slotBase,
                };

                cursor += count;
            }
        }

        // Mirror the populated range into device memory, then make it readable. The buffer goes
        // to the copy state first: last frame left it readable, and a backend that tracks states
        // (DX12) would otherwise barrier from a state the copy already left.
        encoder.TransitionBuffer(m_boneDevice, ResourceState.ShaderRead, ResourceState.CopyDst);
        encoder.CopyBufferToBuffer(m_boneRing.Buffer, block.ByteOffset, m_boneDevice,
            block.ByteOffset, (ulong)total * (ulong)Unsafe.SizeOf<Float4x4>());
        encoder.TransitionBuffer(m_boneDevice, ResourceState.CopyDst, ResourceState.ShaderRead);

        // Each skinned item's slot, written into it once: the passes read it there, not from the
        // map per instance per pass.
        foreach (ExtractedScene scene in scenes)
        {
            foreach (uint index in scene.SkinnedMeshItems)
            {
                MeshRenderData md = (MeshRenderData)scene.Items[(int)index]!;
                if (m_boneStart.TryGetValue(md.BoneMatrices, out BoneSlot slot))
                {
                    md.BoneBase = slot.Base;
                    md.PrevBoneBase = slot.PrevBase;
                    md.BoneSlotted = true;
                }
            }
        }

        // Each posed mesh scene object's bases, read by its batch's draws this frame.
        foreach (MeshScene meshScene in m_frameMeshScenes)
        {
            if (!m_meshScenes.TryGetValue(meshScene, out RetainedInstances? retained))
            {
                continue;
            }

            foreach (uint objectIndex in meshScene.Posed)
            {
                if (!m_boneStart.TryGetValue(meshScene.Pose(objectIndex).Current,
                    out BoneSlot slot))
                {
                    continue;
                }

                while (objectIndex >= (uint)retained.Bones.Count)
                {
                    retained.Bones.Add(default);
                    retained.BonesFrame.Add(0);
                }

                retained.Bones[(int)objectIndex] = slot;
                retained.BonesFrame[(int)objectIndex] = m_frameClock;
            }
        }

        foreach (ExtractedScene scene in scenes)
        {
            FillSkinnedMultiMeshOffsets(scene);
        }
    }

    /// Grows the pool to hold this many matrices per frame: the next power of two, capped.
    ///
    /// Safe mid frame ONLY here, before this frame's block is allocated. The ring has not
    /// mapped yet, mapping being lazy; the old buffers are destroyed (the device keeps them for
    /// frames in flight); and the mirror's generation bump makes every set 0 bind group rebuild
    /// at record time.
    private bool GrowBonePool(uint needed)
    {
        if (needed > MaxBoneMatrices)
        {
            return false;
        }

        uint wanted = System.Math.Max(m_boneSlotsWanted, InitialBoneMatrices);
        while (wanted < needed)
        {
            wanted = (wanted >= (MaxBoneMatrices >> 1)) ? MaxBoneMatrices : wanted * 2;
        }

        m_boneSlotsWanted = wanted;
        if (!m_boneRing.Reserve(wanted))
        {
            return false;
        }

        // The region base moved with the capacity.
        m_boneRing.BeginFrame(m_frameIndex);
        return EnsureBoneDevice();
    }

    /// The device local mirror of the staging ring, recreated when the ring's capacity moves.
    private bool EnsureBoneDevice()
    {
        ulong want = m_boneRing.ByteCapacity;
        if (m_boneDevice.IsValid && (m_boneDeviceBytes == want))
        {
            return true;
        }

        if (m_boneDevice.IsValid)
        {
            m_device.DestroyBuffer(ref m_boneDevice);
        }

        BufferDesc desc = new BufferDesc
        {
            Size = want,
            Usage = BufferUsage.Storage | BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuOnly,
            Label = "mesh.bones.device",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out m_boneDevice))
        {
            m_boneDeviceBytes = 0;
            return false;
        }

        m_boneDeviceBytes = want;

        // Invalidate the groups that bind it.
        m_boneDeviceGeneration++;
        return true;
    }

    private void TransitionStandIns(ICommandEncoder encoder)
    {
        if (m_dummyShadowTexture.IsValid)
        {
            encoder.TransitionTexture(m_dummyShadowTexture, ResourceState.Undefined,
                ResourceState.DepthStencilRead);
        }

        if (m_dummyAtlasTexture.IsValid)
        {
            encoder.TransitionTexture(m_dummyAtlasTexture, ResourceState.Undefined,
                ResourceState.DepthStencilRead);
        }

        if (m_dummyCube.IsValid)
        {
            encoder.TransitionTexture(m_dummyCube, ResourceState.Undefined,
                ResourceState.ShaderRead);
        }

        if (m_dummyBrdf.IsValid)
        {
            encoder.TransitionTexture(m_dummyBrdf, ResourceState.Undefined,
                ResourceState.ShaderRead);
        }

        if (m_dummyProbeCube.IsValid)
        {
            encoder.TransitionTexture(m_dummyProbeCube, ResourceState.Undefined,
                ResourceState.ShaderRead);
        }
    }
}
