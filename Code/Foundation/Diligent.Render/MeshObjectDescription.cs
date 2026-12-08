using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;

namespace Diligent.Render;

/// What a MeshScene object draws, apart from where: what its batch is chosen by, and what each
/// instance carries.
///
/// The mesh and the materials are BORROWED: the scene's batch keeps its own list of the
/// materials, so the array need only last the call, but the mesh and every material must outlive
/// the objects that draw with them. The overrides need only last the call too: the scene keeps a
/// copy of its own.
///
/// The Beef held the materials and the overrides as spans. A C# struct field cannot hold a
/// `Span&lt;T&gt;`, so both are `ReadOnlyMemory&lt;T&gt;`, as every other borrowed array in this
/// port is.
public struct MeshObjectDescription
{
    public StaticMesh? Mesh = null;

    /// Its material per slot (SubMesh.MaterialIndex), at least one.
    public ReadOnlyMemory<Material?> Materials = default;

    public ushort Category = RenderCategories.Opaque;
    public bool Skinned = false;
    public bool CastShadows = true;

    /// Material properties of its own (borrowed for the call: the scene keeps a copy), and their
    /// version: it draws alone, a batch of one, with material instances of its own, kept by
    /// `Scene` (the scene's serial) and `EntityId`.
    public ReadOnlyMemory<MaterialPropertyOverride> Overrides = default;

    public uint OverrideVersion = 0;
    public ulong Scene = 0;

    /// Linear.
    public Color Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    public float Fade = 0.0f;
    public float LodBias = 0.0f;

    /// Minus one is automatic.
    public int ForceLod = -1;

    public ulong EntityId = 0;

    public MeshObjectDescription()
    {
    }
}
