using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Profiling;
using Diligent.RHI;

namespace Diligent.Render;

/// MeshRenderer: the instance table, the per frame records every mesh draw reads by slot.
public sealed partial class MeshRenderer
{
    /// The frame's items into the instance table, each given its slot, then the copy into it.
    private void UploadInstances(ReadOnlySpan<ExtractedScene> scenes, ICommandEncoder encoder)
    {
        using (GlobalProfiler.ProfileScope("mesh.instances"))
        {
            m_instanceTable.BeginFrame(m_frameIndex);
            using (GlobalProfiler.ProfileScope("mesh.instances.claim"))
            {
                foreach (ExtractedScene scene in scenes)
                {
                    if (scene == null)
                    {
                        continue;
                    }

                    foreach (RenderData? data in scene.Items)
                    {
                        if ((data == null) || (data.RendererId != RendererId))
                        {
                            continue;
                        }

                        MeshRenderData md = (MeshRenderData)data;
                        if (md.MultiMesh)
                        {
                            // A set keeps its own instances.
                            continue;
                        }

                        InstanceTable.Claimed claimed = m_instanceTable.Claim(md.Scene,
                            md.EntityId, md.World, md.Color);
                        md.InstanceSlot = claimed.Slot;
                        if (claimed.Refresh)
                        {
                            m_refreshItems.Add(md);
                        }
                    }
                }
            }

            // The records of the meshes the table already held, compared and written across the
            // job system (each slot is one item's), then marked in item order so the copy makes
            // few runs.
            int count = m_refreshItems.Count;
            CollectionsMarshal.SetCount(m_refreshed, count);
            using (GlobalProfiler.ProfileScope("mesh.instances.refresh"))
            {
                if ((count >= ParallelRefreshItems) && GlobalJobSystem.Has)
                {
                    GlobalJobSystem.Current!.ParallelFor(count, RefreshItem,
                        ParallelRefreshItems / 4);
                }
                else
                {
                    for (int i = 0; i < count; i++)
                    {
                        RefreshItem(i);
                    }
                }
            }

            using (GlobalProfiler.ProfileScope("mesh.instances.mark"))
            {
                // The written slots from a flat array: through the items it was a cache miss each.
                foreach (uint slot in m_refreshed)
                {
                    if (slot != InstanceTable.NoSlot)
                    {
                        m_instanceTable.MarkChanged(slot);
                    }
                }
            }

            m_refreshItems.Clear();
            using (GlobalProfiler.ProfileScope("mesh.instances.end"))
            {
                m_instanceTable.EndScenes();
            }

            using (GlobalProfiler.ProfileScope("mesh.instances.upload"))
            {
                m_instanceTable.Upload(encoder);
            }

            _ = EnsureInstanceBindGroup();
        }
    }

    private void RefreshItem(int i)
    {
        MeshRenderData md = m_refreshItems[i];

        // Through a span: the list indexer's setter bumps a version counter every writer shares.
        CollectionsMarshal.AsSpan(m_refreshed)[i] =
            m_instanceTable.Refresh(md.InstanceSlot, md.World, md.Color)
                ? md.InstanceSlot : InstanceTable.NoSlot;
    }

    /// Set one of the instanced draws over the instance table and the draw offsets ring, made
    /// again when either is.
    private bool EnsureInstanceBindGroup()
    {
        BufferHandle table = m_instanceTable.Buffer;
        if (!table.IsValid)
        {
            return false;
        }

        BufferHandle offsets = m_offsetsRing.Buffer;
        if (!offsets.IsValid)
        {
            return false;
        }

        BufferHandle materials = MaterialRows();
        if (m_instanceBindGroup.IsValid
            && (m_instanceBindGroupGeneration == m_instanceTable.Generation)
            && (m_instanceBindGroupOffsetsGeneration == m_offsetsRing.Generation)
            && (m_instanceBindGroupMaterials == materials))
        {
            return true;
        }

        // The old one may still be referenced by a frame in flight: the device keeps it.
        if (m_instanceBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_instanceBindGroup);
        }

        if (!CreateInstanceGroup(table, m_instanceTable.Capacity, offsets, materials)
            .TryGetValue(out m_instanceBindGroup))
        {
            return false;
        }

        m_instanceBindGroupGeneration = m_instanceTable.Generation;
        m_instanceBindGroupOffsetsGeneration = m_offsetsRing.Generation;
        m_instanceBindGroupMaterials = materials;
        return true;
    }

    /// Set one over a table of instance records: the records whole, the unfaded InstanceSet, a
    /// frame region of the offsets ring bound at each draw's own run (the dynamic offset), and the
    /// material table. The instance table's group and each retained mesh scene's are the same shape,
    /// so they are made in one place.
    private Result<BindGroupHandle> CreateInstanceGroup(BufferHandle records, uint capacity,
        BufferHandle offsets, BufferHandle materials)
    {
        BufferDesc? setDesc = m_device.Describe(m_noFadeSetBuffer);
        if (setDesc == null)
        {
            return ErrorCode.Unknown;
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.BufferEntry(records, 0,
                capacity * (ulong)Unsafe.SizeOf<MeshInstanceData>()),
            BindGroupEntry.BufferEntry(m_noFadeSetBuffer, 0, setDesc.Value.Size),

            // A frame region's bytes, at each draw's own run (the dynamic offset).
            BindGroupEntry.BufferEntry(offsets, 0, m_offsetsRing.RegionBytes),
            MaterialRowsEntry(materials),
        ];

        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = m_instanceLayout,
            Entries = entries,
        };

        return m_device.CreateBindGroup(desc);
    }

    /// Whether every item of a run has its table slot (and the table its bind group).
    private bool RunHasSlots(ReadOnlySpan<DrawItem> items, int first, uint count)
    {
        for (uint k = 0; k < count; k++)
        {
            MeshRenderData md = (MeshRenderData)items[first + (int)k].Data!;
            if (md.InstanceSlot == MeshRenderData.NoInstanceSlot)
            {
                if (!m_noSlotLogged)
                {
                    m_noSlotLogged = true;
                    GlobalLogger.Log(LogLevel.Error,
                        $"Render: a mesh resolved with no instance table slot (no upload this frame); not drawn");
                }

                return false;
            }
        }

        return m_instanceBindGroup.IsValid;
    }
}
