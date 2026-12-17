using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Navigation;

/// The "Bake Navigation" flow: the scene's static geometry touching a zone's box (what its
/// systems answer through AsStaticGeometrySource, never render meshes) is transformed into
/// zone-local space so the baked navmesh rides the zone entity's transform to any placement
/// without a rebake; the Recast bake runs; the result lands in the zone's NavigationZoneAsset
/// sidecar. Editor-only; the player never links this.
public static class NavigationBake
{
    /// Collects the triangles, in the zone entity's local space, for a bake: every scene
    /// system's static geometry touching the zone box (physics: static, non-trigger bodies on
    /// active entities; terrain: its surface, sampled no finer than the cell size, since Recast
    /// re-voxelises to its own cells). What moves (agents, dynamic and kinematic bodies,
    /// characters) and bare render meshes are not level geometry: a car or a walker standing in
    /// the zone would bake a hole under itself. Answers the triangle count.
    public static int CollectNavigationGeometry(Scene scene, EntityHandle zoneEntity,
        Float3 zoneExtents, float cellSize, List<Float3> outVertices, List<uint> outIndices)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outVertices);
        ArgumentNullException.ThrowIfNull(outIndices);

        outVertices.Clear();
        outIndices.Clear();

        // Rigid, no scale: the navmesh is baked in world units, so a zone entity's scale must not
        // warp the geometry Recast sees; a zone sharing a scaled entity with its ground would
        // otherwise un-scale that ground to unit size and erode the navmesh to nothing.
        Float4x4 zoneInv = Inverse(RigidPart(scene.GetWorldMatrix(zoneEntity)));
        AABB zoneBox = AABB.FromCenterExtents(scene.GetWorldPosition(zoneEntity), zoneExtents);

        List<Float3> world = [];
        foreach (SceneSystem system in scene.Systems)
        {
            system.AsStaticGeometrySource?.CollectStaticGeometry(scene, zoneBox, cellSize, world);
        }

        foreach (Float3 point in world)
        {
            outIndices.Add((uint)outVertices.Count);

            // Zone local.
            outVertices.Add(TransformPoint(point, zoneInv));
        }

        return outIndices.Count / 3;
    }

    /// What a bake's result means, for whoever started it (the inspector's notice, the
    /// navigation_bake tool's answer): what was written, or what to change when nothing walkable
    /// came out of it.
    public static string DescribeBake(BakeResult result)
    {
        if (result.UnusableCells)
        {
            return "The zone's Cell Size and Cell Height must be positive numbers, so the zone keeps its last bake.";
        }

        if (result.Baked)
        {
            return "Navigation baked into the zone's asset; the scene is unchanged. Cook to apply.";
        }

        if (result.TriangleCount == 0)
        {
            return "No static geometry inside the zone box, so the zone keeps its last bake. Check the zone's Extents cover your floor, that the floor has a static, non-trigger Rigid Body (or is terrain), and that the zone is placed over it. Render meshes are not read.";
        }

        return $"Collected {result.TriangleCount} triangle(s) but Recast produced no walkable surface, so the zone keeps its last bake. Try a larger Cell Size or a smaller Agent Radius/Height, and check the surface is within Agent Max Slope.";
    }

    /// Bakes the zone owned by the entity and writes the result into the zone's
    /// NavigationZoneAsset instance. The bake params come from the zone component. An empty
    /// collection or a degenerate bake writes nothing: the zone keeps its last navmesh (a zone
    /// moved off its floor, or parameters Recast could not fit, never wipe a good one).
    public static BakeResult BakeNavigationZone(Scene scene, EntityHandle zoneEntity,
        Instance targetAsset, bool parallelBake = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(targetAsset);

        BakeResult result = default;
        NavMeshZoneComponentManager? zones = scene.GetSystem<NavMeshZoneComponentManager>();
        if (zones == null)
        {
            return result;
        }

        ref readonly NavMeshZoneComponent zone = ref zones.Get(zoneEntity);
        if (Unsafe.IsNullRef(in zone))
        {
            return result;
        }

        if (!ParamsFor(in zone, parallelBake).AreUsable)
        {
            result.UnusableCells = true;
            return result;
        }

        List<Float3> verts = [];
        List<uint> indices = [];
        result.TriangleCount = CollectNavigationGeometry(scene, zoneEntity, zone.Extents,
            zone.CellSize, verts, indices);

        NavigationZoneAsset asset = new NavigationZoneAsset();
        if (result.TriangleCount > 0)
        {
            NavigationBakeParams parameters = ParamsFor(in zone, parallelBake);

            // Tiled: small zones come out as one tile, large ones split, and the per-tile
            // primitive can regenerate a single tile later. The stages are captured every editor
            // bake and parked on the scene system for the bake-stages overlay.
            List<byte> blob = [];
            NavigationBakeStages stages = new NavigationBakeStages();
            Result baked = NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
                parameters, blob, stages);
            scene.GetSystem<NavigationSceneSystem>()?.BakeStages.Set(zoneEntity,
                stages.ContourLines.ToArray(), stages.WalkableSamples.ToArray());
            if (baked.IsOk && (blob.Count != 0))
            {
                asset.NavMeshBlob.AddRange(blob);
                result.Baked = true;
            }
        }

        // Only a bake is written: a bake that made nothing leaves the zone its last navmesh.
        if (result.Baked && NavigationZoneStorage.Write(targetAsset, asset).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Editor: navigation bake: writing the zone asset failed");
            result.Baked = false;
        }

        return result;
    }

    /// The partial rebake: only the tiles whose bounds intersect the world region, an edited
    /// region such as a moved obstacle or a terrain sculpt, regenerate and patch into the
    /// zone's existing tiled blob. Everything outside keeps its exact bytes, and a patched blob
    /// equals a full rebake of the same scene byte for byte, the grid anchored by the original
    /// bake. Falls back to a full bake when the asset has no tiled blob yet.
    public static RegionRebakeResult RebakeNavigationZoneRegion(Scene scene,
        EntityHandle zoneEntity, Instance targetAsset, Float3 worldMin, Float3 worldMax,
        bool parallelBake = true)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(targetAsset);

        RegionRebakeResult result = default;
        NavMeshZoneComponentManager? zones = scene.GetSystem<NavMeshZoneComponentManager>();
        if (zones == null)
        {
            return result;
        }

        ref readonly NavMeshZoneComponent zone = ref zones.Get(zoneEntity);
        if (Unsafe.IsNullRef(in zone))
        {
            return result;
        }

        if (!ParamsFor(in zone, parallelBake).AreUsable)
        {
            // Nothing rebaked; a full bake says why.
            return result;
        }

        // The existing blob's grid anchors the patch; no tiled blob means the full-bake fallback,
        // also the migration path for single-tile assets.
        NavigationZoneAsset asset = new NavigationZoneAsset();
        NavigationTileGridDesc grid = default;
        bool loaded = NavigationZoneStorage.EnsureNavMeshLoaded(targetAsset, asset).IsOk
            && (asset.NavMeshBlob.Count != 0);
        bool haveTiled = loaded
            && NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(asset.NavMeshBlob), out grid);
        if (!haveTiled)
        {
            BakeResult full = BakeNavigationZone(scene, zoneEntity, targetAsset, parallelBake);
            result.Rebaked = full.Baked;
            result.FullBake = true;
            return result;
        }

        List<Float3> verts = [];
        List<uint> indices = [];
        if (CollectNavigationGeometry(scene, zoneEntity, zone.Extents, zone.CellSize, verts,
            indices) == 0)
        {
            // Nothing to bake against: the asset stays.
            return result;
        }

        NavigationBakeParams parameters = ParamsFor(in zone, parallelBake);

        // The edited region in zone-local space, the grid's frame, padded by the bake's border
        // apron so tiles whose border overlapped the edit also refresh.
        Float4x4 zoneInv = Inverse(RigidPart(scene.GetWorldMatrix(zoneEntity)));
        AABB region = AABB.Empty();
        for (int i = 0; i < 8; ++i)
        {
            Float3 corner = new Float3(
                ((i & 1) != 0) ? worldMax.X : worldMin.X,
                ((i & 2) != 0) ? worldMax.Y : worldMin.Y,
                ((i & 4) != 0) ? worldMax.Z : worldMin.Z);
            region.Expand(TransformPoint(corner, zoneInv));
        }

        float apron = (MathF.Ceiling(parameters.AgentRadius / parameters.CellSize) + 3.0f)
            * parameters.CellSize;

        int tx0 = System.Math.Clamp(
            (int)MathF.Floor((region.Min.X - apron - grid.Origin.X) / grid.TileWorldSize),
            0, grid.CountX - 1);
        int tx1 = System.Math.Clamp(
            (int)MathF.Floor((region.Max.X + apron - grid.Origin.X) / grid.TileWorldSize),
            0, grid.CountX - 1);
        int ty0 = System.Math.Clamp(
            (int)MathF.Floor((region.Min.Z - apron - grid.Origin.Z) / grid.TileWorldSize),
            0, grid.CountY - 1);
        int ty1 = System.Math.Clamp(
            (int)MathF.Floor((region.Max.Z + apron - grid.Origin.Z) / grid.TileWorldSize),
            0, grid.CountY - 1);

        List<byte> blob = [];
        blob.AddRange(asset.NavMeshBlob);
        Float3[] vertexArray = verts.ToArray();
        uint[] indexArray = indices.ToArray();
        for (int ty = ty0; ty <= ty1; ++ty)
        {
            for (int tx = tx0; tx <= tx1; ++tx)
            {
                List<byte> tileData = [];
                Result tile = NavigationMeshBuilder.BuildTileInGrid(vertexArray, indexArray,
                    parameters, grid, tx, ty, tileData);
                if (tile.TryGetError(out ErrorCode error) && (error != ErrorCode.NotFound))
                {
                    // A hard bake failure leaves the asset untouched.
                    return result;
                }

                // NotFound means the tile is now empty: the patch removes its record.
                if (!NavigationBlob.Patch(blob, tx, ty, CollectionsMarshal.AsSpan(tileData)))
                {
                    return result;
                }

                ++result.TilesRebuilt;
            }
        }

        asset.NavMeshBlob.Clear();
        asset.NavMeshBlob.AddRange(blob);
        if (NavigationZoneStorage.Write(targetAsset, asset).IsError)
        {
            return result;
        }

        result.Rebaked = true;
        return result;
    }

    private static NavigationBakeParams ParamsFor(in NavMeshZoneComponent zone,
        bool parallelBake)
    {
        NavigationBakeParams parameters = new NavigationBakeParams
        {
            CellSize = zone.CellSize,
            CellHeight = zone.CellHeight,
            AgentRadius = zone.AgentRadius,
            AgentHeight = zone.AgentHeight,
            AgentMaxClimb = zone.AgentMaxClimb,
            AgentMaxSlopeDegrees = zone.AgentMaxSlopeDegrees,

            // The domain-contributed editor setting.
            ParallelBake = parallelBake,

            // The bake covers the zone's box (zone local, where the geometry is), so a ground as
            // wide as the level does not widen the grid past the zone.
            Bounds = new AABB(Float3.Zero - zone.Extents, zone.Extents),
        };
        return parameters;
    }
}
