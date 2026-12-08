using System;
using Diligent.Geometry;
using Diligent.Materials;

namespace Diligent.Render;

/// A MeshScene batch, as a frame reads it: what it draws with, and the slots its members hold,
/// at `FirstSlot` and on (`MemberCount` of them, inside `Capacity`).
public struct MeshBatchView
{
    public StaticMesh? Mesh = null;

    /// The batch's own array: good until the batch changes.
    public ReadOnlyMemory<Material?> Materials = default;

    public ushort Category = RenderCategories.Opaque;
    public bool Skinned = false;

    /// Its members fade (the dithered forward), each by its own amount.
    public bool Faded = false;

    /// An object with overrides, drawn alone.
    public bool Alone = false;

    public uint FirstSlot = 0;
    public uint MemberCount = 0;
    public uint Capacity = 0;

    public MeshBatchView()
    {
    }

    public MeshBatchView(StaticMesh? mesh, ReadOnlyMemory<Material?> materials, ushort category,
        bool skinned, bool faded, bool alone, uint firstSlot, uint memberCount, uint capacity)
    {
        Mesh = mesh;
        Materials = materials;
        Category = category;
        Skinned = skinned;
        Faded = faded;
        Alone = alone;
        FirstSlot = firstSlot;
        MemberCount = memberCount;
        Capacity = capacity;
    }
}
