using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Geometry;
using Diligent.Lod;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// Choosing a mesh's level of detail for a view.
///
/// Pure maths over the SHARED coverage metric, which the terrain uses too: one formula for
/// everything, so a mesh and a terrain chunk at the same apparent size drop detail together rather
/// than at two different distances.
public static class MeshLod
{
    /// A mesh's thresholds, clamped to the levels it actually has: a chain whose coverage list is
    /// longer than its level count would select a level that is not there.
    ///
    /// The Beef built a Span over List.Ptr. CollectionsMarshal.AsSpan is that same view over the
    /// list's own storage, sliced rather than copied.
    public static ReadOnlySpan<float> MeshThresholds(StaticMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        int count = Min((int)mesh.LodCount, mesh.LodCoverage.Count);
        return CollectionsMarshal.AsSpan(mesh.LodCoverage)[..count];
    }

    /// The fraction of the viewport's half height this item's bounding sphere spans.
    ///
    /// Each unit of bias halves the effective coverage, which is how an item is pushed to drop
    /// detail sooner or held at a finer level than its size alone would give.
    public static float LodCoverageFor(ViewCamera camera, Float3 worldCenter, float worldRadius,
        float lodBias) =>
        LodMath.ProjectedSphereCoverage(camera.View, camera.Projection, worldCenter, worldRadius,
            lodBias);

    /// The level for a coverage. A mesh with no chain is always its only level.
    public static uint PickLodLevel(StaticMesh mesh, float coverage)
    {
        ArgumentNullException.ThrowIfNull(mesh);

        if (mesh.LodCount <= 1)
        {
            return 0;
        }

        return LodMath.SelectLevelByCoverage(MeshThresholds(mesh), coverage);
    }

    /// Keeps the LAST level while it is still defensible within a band around the raw pick, so an
    /// item hovering on a threshold does not flicker between two levels every frame.
    public static uint ApplyLodHysteresis(StaticMesh mesh, float coverage, uint rawSelection,
        uint last) =>
        LodMath.ApplyCoverageHysteresis(MeshThresholds(mesh), coverage, rawSelection, last);
}
