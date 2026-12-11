using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Physics.Pipeline;

/// Which mesh to cook a collision shape from, and how.
///
/// Sourced by identity rather than by path, so the file name a plain asset carries goes unused.
[Category("Physics")]
[DisplayName("Collision Shape")]
[Serialized]
public sealed partial class CollisionShapeAsset : Asset
{
    /// The mesh asset this is cooked from, static or skinned: its slot takes what a mesh cooks to.
    [DisplayName("Source Mesh")]
    [References(typeof(Geometry.StaticMeshSource))]
    public Guid SourceMesh = Guid.Empty;

    [DisplayName("Cook Mode")]
    public CollisionCookKind Cook = CollisionCookKind.ConvexHull;

    /// How much slack the convex simplification is allowed.
    [Range(0.0f, 0.1f, 0.0001f)]
    [VisibleWhen("Cook=0")]
    [DisplayName("Hull Tolerance")]
    public float HullTolerance = 1.0e-3f;
}
