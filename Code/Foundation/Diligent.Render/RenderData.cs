using Diligent.Core;

namespace Diligent.Render;

/// One unit of renderable work.
///
/// Render data is EXTRACTED AND PUSHED to the renderer, which never reaches back into a scene: the
/// dependency runs one way, and that is what keeps the renderer scene agnostic.
///
/// Valid for exactly one frame, and carrying NO VIEW DEPENDENT state: the sort key depends on the
/// camera and so lives on a per view draw item, worked out while that view culls and sorts against
/// the shared snapshot.
///
/// The Beef allocated these FROM THE SNAPSHOT'S FRAME ARENA (`new:arena T()`). C# cannot allocate a
/// class instance anywhere but the managed heap, so ExtractedScene.Add makes an ordinary object and
/// the snapshot's list is what keeps it alive for the frame; the arena keeps its job for the struct
/// arrays a producer copies in. The reason the Beef gave for the arena holds either way: nothing
/// here is freed individually.
///
/// Dispatch is by category rather than by virtual call: the registered renderer knows the concrete
/// type and casts, so there is no call through a table per draw.
public class RenderData
{
    public ushort Category = RenderCategories.Opaque;

    /// WHICH RENDERER draws this, which is the per item DISPATCH key: several renderers can share a
    /// category, sprites and transparent meshes both being blended, and still be routed correctly.
    /// The default is the first registered one, the mesh renderer in the standard subsystem, so
    /// mesh data needs no change. That is a dispatch default and NOT a type: a frame registering
    /// another renderer first routes id nought there. Another producer stamps its own renderer's
    /// id. Never infer the concrete type from it; read Kind.
    public ushort RendererId;

    /// What this data IS, stamped by the subtype's constructor. See RenderDataKind.
    public RenderDataKind Kind = RenderDataKind.Generic;

    /// The world space point the depth sort is measured to, read GENERICALLY by the draw list
    /// builder rather than by casting to a concrete type.
    public Float3 WorldCenter = new Float3(0, 0, 0);

    /// The bounding radius about that point, which is what the view frustum culls against.
    public float WorldRadius;

    /// The world space box, where the producer knows one tighter than the sphere: a mesh's bounds
    /// through its transform, a vegetation chunk's or a terrain's. Empty: the sphere stands for it.
    /// Where shadows can land is built from these (a flat ground's sphere would reach far below
    /// it).
    public AABB WorldBounds = AABB.Empty();

    /// Folds a mesh and material identity into the sort, so same state draws stay contiguous.
    /// Opaque work only: blended work zeroes it, since depth has to dominate there.
    public uint SortBatchKey;

    /// Whether this item is a shadow caster, for the sun cascades and the local light tiles. A
    /// producer drawing dense fillers, vegetation, opts out; everything else casts.
    public bool CastShadows = true;

    /// The producer's entity tag, in EntityTag's layout: what the GPU pick pass writes and its
    /// readback decodes. Nought is untagged. Every producer whose draws should be pickable stamps
    /// it: meshes, instanced sets, terrain.
    public ulong EntityId;

    /// The producer's scene (Scene.Serial), nought when it has none. Scenes drawn in one frame (two
    /// editor pages, a page and its play) reuse entity handles, so what a renderer keeps per entity
    /// across frames (motion history, override instances) is kept per scene too.
    public ulong Scene;
}
