using System;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Materials;

namespace Diligent.Render;

/// One mesh draw: a mesh and a material at a world transform.
///
/// Everything here is BORROWED for the frame; the producer keeps the resources alive.
///
/// The Beef held the four borrowed ARRAYS as raw pointers with a count beside each. Two of them
/// cannot be pointers in C# at all: `Material*` is a pointer to a managed reference, which the
/// language has no way to express. So all four are `ReadOnlyMemory&lt;T&gt;`, which borrows without
/// copying and carries its own length, the way the RHI's descriptors already hold their spans. The
/// separate count fields go with them; an empty memory is the Beef's null pointer.
public class MeshRenderData : RenderData
{
    /// A slot no record holds yet.
    public const uint NoInstanceSlot = 0xFFFFFFFF;

    /// Subclasses inherit the stamp, which is what makes a MultiMeshRenderData answer Mesh too.
    public MeshRenderData() => Kind = RenderDataKind.Mesh;

    public Float4x4 World = Float4x4.Identity();

    /// A per instance tint.
    public Color Color = new Color(1.0f, 1.0f, 1.0f, 1.0f);

    /// Its record's slot in the mesh renderer's instance table, which the renderer sets each frame
    /// before any pass resolves it; NoInstanceSlot until then.
    public uint InstanceSlot = NoInstanceSlot;

    /// The screen door fade, nought (solid) to one (gone). A faded mesh draws in the Masked
    /// category (out of the depth prepass, whose depth would hide what shows through it) with the
    /// DITHER variant, its fade riding the instance's MeshDrawOffsets.Fade or, drawn alone, the
    /// object block. Shadows ignore it.
    public float Fade;

    public StaticMesh? Mesh;
    public Material? Material;

    /// Optional per submesh materials, indexed by each submesh's material index. When they are here
    /// each submesh draws with its own; otherwise the one material covers the mesh.
    public ReadOnlyMemory<Material?> SubmeshMaterials;

    /// A multi material mesh whose slots draw in different categories (a pane's glass blended, its
    /// frame opaque) comes as one item per category: this item draws only the submeshes whose
    /// material is in its Category (RenderCategories.MeshSlotCategory).
    public bool CategorySlots;

    /// Material properties set for this mesh alone, borrowed from its owner for the frame, and
    /// their version, which changes whenever they do. A mesh with any draws alone (it never
    /// batches), with an instance of its own for each slot it overrides; the depth and shadow
    /// passes use the shared material. A name may be an effect group's, `Effect.Property`
    /// (`Wind.Strength`): it changes how an active effect moves the visible mesh, its shadow and
    /// pick following the shared material.
    public ReadOnlyMemory<MaterialPropertyOverride> Overrides;
    public uint OverrideVersion;

    /// GPU skinning: the per bone matrices, borrowed for the frame from an animation player. With
    /// these and a skinned mesh the renderer uploads them and draws the skinned permutation;
    /// without them the mesh draws in its bind pose.
    public ReadOnlyMemory<Float4x4> BoneMatrices;

    /// Last frame's, for motion vectors. Empty reuses the current ones, which is a pose that did
    /// not move.
    public ReadOnlyMemory<Float4x4> PreviousBoneMatrices;

    /// Where the renderer put this item's palette in its bone pool this frame (current, then
    /// previous), written once per frame by the mesh renderer's skinning upload so the passes read
    /// it here, not from a map per instance per pass. `BoneSlotted` is false for an item the pool
    /// could not take (it draws in its bind pose) and for every item before the upload.
    public uint BoneBase;
    public uint PrevBoneBase;
    public bool BoneSlotted;

    /// The level of detail knobs, copied from the component at extraction. The SELECTION is per
    /// view, since extraction is one snapshot shared by every view.
    public float LodBias;

    /// Minus one is automatic.
    public int ForceLod = -1;

    /// True when this is really an instanced SET. The resolve loop sees mesh data and branches on
    /// this rather than asking what type it is.
    public bool MultiMesh;

    /// How many per submesh materials this item carries. A field of its own in the Beef, because a
    /// pointer does not know its length.
    public int SubmeshMaterialCount => SubmeshMaterials.Length;

    /// How many overrides, as above.
    public int OverrideCount => Overrides.Length;

    /// How many bone matrices, as above.
    public int BoneCount => BoneMatrices.Length;

    /// Whether `other` draws with the same per submesh materials (an instanced run draws every
    /// instance with its head's).
    ///
    /// The Beef compared the references with `!==`; ReferenceEquals is the same question.
    public bool SameSubmeshMaterials(MeshRenderData other)
    {
        ArgumentNullException.ThrowIfNull(other);

        ReadOnlySpan<Material?> mine = SubmeshMaterials.Span;
        ReadOnlySpan<Material?> theirs = other.SubmeshMaterials.Span;
        if (mine.Length != theirs.Length)
        {
            return false;
        }

        for (int i = 0; i < mine.Length; i++)
        {
            if (!ReferenceEquals(mine[i], theirs[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// Takes every field of `other`, the render data's own with them: another item of the same mesh
    /// (RenderExtract.SplitMeshByCategory).
    public void CopyFrom(MeshRenderData other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Category = other.Category;
        RendererId = other.RendererId;
        Kind = other.Kind;
        WorldCenter = other.WorldCenter;
        WorldRadius = other.WorldRadius;
        WorldBounds = other.WorldBounds;
        SortBatchKey = other.SortBatchKey;
        CastShadows = other.CastShadows;
        EntityId = other.EntityId;
        World = other.World;
        Color = other.Color;
        InstanceSlot = other.InstanceSlot;
        Fade = other.Fade;
        Mesh = other.Mesh;
        Material = other.Material;
        SubmeshMaterials = other.SubmeshMaterials;
        CategorySlots = other.CategorySlots;
        Overrides = other.Overrides;
        OverrideVersion = other.OverrideVersion;
        BoneMatrices = other.BoneMatrices;
        PreviousBoneMatrices = other.PreviousBoneMatrices;
        BoneBase = other.BoneBase;
        PrevBoneBase = other.PrevBoneBase;
        BoneSlotted = other.BoneSlotted;
        LodBias = other.LodBias;
        ForceLod = other.ForceLod;
        MultiMesh = other.MultiMesh;
    }
}
