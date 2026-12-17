using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using Diligent.Materials;
using Diligent.Profiling;
using Diligent.RHI;
using Diligent.Shaders;

using ShaderStage = Diligent.Shaders.ShaderStage;

namespace Diligent.Render;

/// MeshRenderer: the drawn materials' constants in the material table, for the shaders that read
/// them there (ShaderFlags.MaterialTable).
public sealed partial class MeshRenderer
{
    /// Every drawn material's constants, as the shaders read them (for tests and measures).
    public MaterialTable Materials => m_materialTable;

    /// Puts the constants of every material this frame's instanced sets, and its opaque and masked
    /// meshes, draw with into
    /// the material table, and their textures in shared groups, where their shader reads them there.
    private void PrepareMaterials(ReadOnlySpan<ExtractedScene> scenes)
    {
        using ProfileScopeToken scope = GlobalProfiler.ProfileScope("mesh.materials");

        // A submesh's draw has instance records of its own (each with its material's row), where a
        // run's submeshes shared one set: room for them past what PrepareFrame counted.
        ulong more = 0;
        ulong moreDepth = 0;
        foreach (ExtractedScene scene in scenes)
        {
            if (scene == null)
            {
                continue;
            }

            // A set has a block for each of its materials, so its draws take no more room.
            foreach (uint index in scene.MultiMeshItems)
            {
                if (SetOf(scene, index) is MultiMeshRenderData set)
                {
                    _ = PrepareMeshMaterials(set);
                }
            }

            MeshRenderData? last = null;
            foreach (RenderData? data in scene.Items)
            {
                if ((data == null) || (data.RendererId != RendererId)
                    || (data.Category == RenderCategories.Transparent))
                {
                    continue;
                }

                MeshRenderData md = (MeshRenderData)data;
                if (md.MultiMesh)
                {
                    continue;
                }

                // Neighbours mostly draw with the same material, prepared already.
                if ((last == null) || (md.OverrideCount > 0) || (md.SubmeshMaterialCount > 0)
                    || (last.OverrideCount > 0) || (last.SubmeshMaterialCount > 0)
                    || !ReferenceEquals(md.Material, last.Material))
                {
                    ExtraRecords extra = PrepareMeshMaterials(md);
                    more += extra.Forward;
                    moreDepth += extra.Depth;
                }

                last = md;
            }
        }

        BeginBatchKinds();
        foreach (MeshScene scene in m_frameMeshScenes)
        {
            MeshSceneBatches batches = BatchesFor(scene);
            for (int r = 0; r < batches.Runs.Count; r++)
            {
                uint b = batches.Runs[r].Batch;
                ReadOnlySpan<uint> members = scene.BatchMembers(b);
                if (members.IsEmpty)
                {
                    continue;
                }

                MeshBatchView batch = scene.Batch(b);
                ExtraRecords extra = PrepareMeshMaterials(BatchHead(scene, batch, members));
                more += (ulong)extra.Forward * (ulong)members.Length;
                moreDepth += (ulong)extra.Depth * (ulong)members.Length;
                FindRunKinds(batches, r, batch);
            }
        }

        // Borrowed: an instance evicted later is not kept alive here.
        m_slotInstances.Clear();

        if (more > 0)
        {
            ulong cameras = (ulong)m_viewCount * (1 + m_captureFacePasses);
            ulong slots = m_drawSlots + (more * cameras)
                + (moreDepth * (cameras + ShadowCascades.Count + m_localShadowPassCount));
            _ = m_offsetsRing.MakeRoom((uint)slots * OffsetsAlignSlots);
        }
    }

    /// The same for what one mesh draws with; answers its submesh draws past the first, each with
    /// instance records of its own. The instances it draws its slots with are in m_slotInstances.
    private ExtraRecords PrepareMeshMaterials(MeshRenderData md)
    {
        MaterialInstance own = InstanceFor(md, 0, md.Material ?? m_defaultMaterial!);
        PrepareTableMaterial(own);
        bool depth = DepthReadsTable(own);
        ReadOnlySpan<Material?> slots = md.SubmeshMaterials.Span;
        m_slotInstances.Clear();
        CollectionsMarshal.SetCount(m_slotInstances, int.Max(slots.Length, 1));
        m_slotInstances[0] = own;
        for (int slot = 0; slot < slots.Length; slot++)
        {
            if (slots[slot] is Material material)
            {
                MaterialInstance instance = InstanceFor(md, (uint)slot, material);
                PrepareTableMaterial(instance);
                depth = depth || DepthReadsTable(instance);
                m_slotInstances[slot] = instance;
            }
        }

        // A level of a detail chain draws its submeshes one by one too.
        int submeshes = ((md.Mesh != null) && (!slots.IsEmpty || (md.Mesh.LodCount > 1)))
            ? md.Mesh.SubMeshes.Count
            : 1;
        uint extra = (uint)int.Max(submeshes, 1) - 1;
        return new ExtraRecords { Forward = extra, Depth = depth ? extra : 0 };
    }

    /// Whether a depth or shadow pass reads the material from the table: one it draws with no
    /// material at all has nothing to read.
    private static bool DepthReadsTable(MaterialInstance instance)
    {
        Material material = instance.Material;
        return instance.Table.Ready && instance.Table.Depth
            && ((material.Pipeline.BlendMode == BlendMode.Masked)
                || !string.IsNullOrEmpty(material.DepthShaderName)
                || (MaterialEffectFlags(material) != ShaderFlags.None));
    }

    private void PrepareTableMaterial(MaterialInstance instance)
    {
        ref MaterialTableSlot slot = ref instance.Table;
        if ((slot.Revision == instance.Revision) && (slot.ShaderChanges == m_shaders.Changes))
        {
            return;
        }

        slot.Revision = instance.Revision;
        slot.ShaderChanges = m_shaders.Changes;
        slot.Ready = false;
        uint constants = MaterialSystem.EncodeConstants(instance, m_constants);
        uint rows = MaterialTable.RowsFor(m_constants.Count);
        string shader = instance.Material.Pipeline.ShaderName;
        if ((rows == 0)
            || !DeclaresTable(shader))
        {
            ReleaseTableRows(instance);
            return;
        }

        if (slot.RowCount != rows)
        {
            ReleaseTableRows(instance);
            slot.Row = m_materialTable.Allocate(rows);
            slot.RowCount = rows;
        }

        slot.ConstantsRow = slot.Row + constants;
        m_materialTable.Write(slot.Row, CollectionsMarshal.AsSpan(m_constants));
        slot.Textures = m_materials.PrepareTextureGroup(instance);
        slot.Ready = slot.Textures.IsValid && (slot.Row + rows < MeshTableDrawOffsets.MaxRows);
        string depth = instance.Material.DepthShaderName;
        slot.Depth = DeclaresTable(string.IsNullOrEmpty(depth) ? "shadow_depth" : depth);
        slot.Cutoff = CutoutThreshold(instance);
    }

    /// Whether both stages of a shader read the material table.
    private bool DeclaresTable(string shader) =>
        m_shaders.DeclaredVariants(shader, ShaderStage.Vertex).HasFlag(ShaderFlags.MaterialTable)
        && m_shaders.DeclaredVariants(shader, ShaderStage.Fragment)
            .HasFlag(ShaderFlags.MaterialTable);

    /// Whether the instance's draws read its values from the table; else they bind its own
    /// buffers.
    private bool InTable(MaterialInstance instance)
    {
        ref MaterialTableSlot slot = ref instance.Table;
        return slot.Ready && (slot.Revision == instance.Revision)
            && (slot.ShaderChanges == m_shaders.Changes);
    }

    /// Whether every submesh `md` draws reads its material from the table.
    private bool DrawsFromTable(MeshRenderData md)
    {
        if (!InTable(InstanceFor(md, 0, md.Material ?? m_defaultMaterial!)))
        {
            return false;
        }

        ReadOnlySpan<Material?> slots = md.SubmeshMaterials.Span;
        for (int slot = 0; slot < slots.Length; slot++)
        {
            if ((slots[slot] is Material material)
                && !InTable(InstanceFor(md, (uint)slot, material)))
            {
                return false;
            }
        }

        return true;
    }

    /// Gives back the instance's rows.
    private void ReleaseTableRows(MaterialInstance instance)
    {
        ref MaterialTableSlot slot = ref instance.Table;
        if (slot.RowCount > 0)
        {
            m_materialTable.Free(slot.Row, slot.RowCount);
        }

        slot.Row = MaterialTable.NoRow;
        slot.RowCount = 0;
        slot.Ready = false;
    }

    /// A mesh's submesh draws past the first: in the forward, and in a depth or shadow pass (none
    /// unless one of its materials is read from the table there).
    private struct ExtraRecords
    {
        public uint Forward;
        public uint Depth;
    }

    /// What set one binds as the material table: a row nothing reads until there is one.
    private BufferHandle MaterialRows() =>
        m_materialTable.Buffer.IsValid ? m_materialTable.Buffer : m_noMaterialsBuffer;

    /// The table's entry in set one, over the whole of `rows` (MaterialRows).
    private BindGroupEntry MaterialRowsEntry(BufferHandle rows) =>
        BindGroupEntry.BufferEntry(rows, 0, m_device.Describe(rows)?.Size ?? 0);

    private bool CreateNoMaterialsBuffer()
    {
        BufferDesc desc = new BufferDesc
        {
            Size = MaterialTable.RowBytes,
            Usage = BufferUsage.StorageRead | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
            Label = "mesh.materials.none",
        };

        return m_device.CreateBuffer(desc).TryGetValue(out m_noMaterialsBuffer);
    }
}
