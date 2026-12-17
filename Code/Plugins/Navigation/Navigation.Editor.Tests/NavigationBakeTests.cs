using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// The editor navigation bake: a scene with a static ground body and a zone, the in-zone geometry
/// in zone-local space, the Recast bake, the NavigationZoneAsset sidecar. The written blob loads
/// back into a navmesh and paths, proving the author-side chain end to end, headless.
public class NavigationBakeTests
{
    [Fact]
    public void BakeCollectsSceneGeometryAndWritesALoadableZoneAsset()
    {
        string dir = BakeFixtures.ScratchDir("scratch_navbake_db");
        try
        {
            Instance asset = NewZoneAsset(dir);
            {
                // The scene: a static ground slab at the origin, its top at y nought, and a zone
                // entity that covers it.
                using Scene scene = new Scene("bake");
                NavigationScene.AddNavigationSceneManagers(scene);
                _ = scene.AddSystem<RigidBodyComponentManager>();
                _ = BakeFixtures.AddBody(scene, "ground", new Float3(0, -0.5f, 0),
                    new Float3(10, 0.5f, 10), MotionKind.Static);

                EntityHandle zoneEntity = scene.CreateEntity("zone");
                scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity).Extents =
                    new Float3(15, 10, 15);
                scene.UpdateTransforms();

                // The bake collects the slab's triangles (a box: twelve) and writes the navmesh
                // into the sidecar.
                BakeResult result = NavigationBake.BakeNavigationZone(scene, zoneEntity, asset);
                Assert.Equal(12, result.TriangleCount);
                Assert.True(result.Baked);

                // The written asset carries a navmesh that loads and paths.
                List<byte> readBack = ReadBlob(asset);
                Assert.NotEmpty(readBack);
                Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(readBack),
                    new Float3(-8, 0, 0), new Float3(8, 0, 0)));
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// Authoring a zone directly on a ground entity scaled up 20x: the bake frame must be
    /// rigid. A primitive body takes its entity's scale, as physics builds it, and an inverse
    /// carrying the scale would shrink it 20x, which the agent-radius erosion wipes.
    [Fact]
    public void BakeSucceedsWhenTheZoneSharesAScaledEntityWithItsGround()
    {
        string dir = BakeFixtures.ScratchDir("scratch_navbake_scaled_db");
        try
        {
            Instance asset = NewZoneAsset(dir);
            {
                using Scene scene = new Scene("bake_scaled");
                NavigationScene.AddNavigationSceneManagers(scene);
                _ = scene.AddSystem<RigidBodyComponentManager>();

                // One entity carries both the ground slab and the zone, scaled 20x in X and Z: a
                // unit slab drawn and collided at 20 x 20.
                EntityHandle entity = BakeFixtures.AddBody(scene, "ground_zone",
                    new Float3(0, 0, 0), new Float3(0.5f, 0.5f, 0.5f), MotionKind.Static);
                scene.GetSystem<NavMeshZoneComponentManager>()!.Add(entity).Extents =
                    new Float3(15, 10, 15);

                Transform t = scene.GetLocalTransform(entity);
                t.Scale = new Float3(20, 1, 20);
                scene.SetLocalTransform(entity, t);
                scene.UpdateTransforms();

                BakeResult result = NavigationBake.BakeNavigationZone(scene, entity, asset);
                Assert.Equal(12, result.TriangleCount);
                Assert.True(result.Baked,
                    "without the rigid frame the geometry shrinks 20x and erodes away");
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A bake that makes nothing (the floor gone from the zone) leaves the zone its last
    /// navmesh; it wrote an empty one over it.
    [Fact]
    public void ABakeThatMakesNothingLeavesTheZoneItsLastNavmesh()
    {
        string dir = BakeFixtures.ScratchDir("scratch_navbake_keep_db");
        try
        {
            Instance asset = NewZoneAsset(dir);
            {
                using Scene scene = new Scene("bake_keep");
                NavigationScene.AddNavigationSceneManagers(scene);
                _ = scene.AddSystem<RigidBodyComponentManager>();
                EntityHandle ground = BakeFixtures.AddBody(scene, "ground",
                    new Float3(0, -0.5f, 0), new Float3(10, 0.5f, 10), MotionKind.Static);
                EntityHandle zoneEntity = scene.CreateEntity("zone");
                scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity).Extents =
                    new Float3(15, 10, 15);
                scene.UpdateTransforms();
                Assert.True(NavigationBake.BakeNavigationZone(scene, zoneEntity, asset).Baked);
                int firstSize = ReadBlob(asset).Count;
                Assert.True(firstSize > 0);

                // The floor gone: nothing to bake against, and the asset keeps what it had.
                scene.DestroyEntity(ground);
                scene.UpdateTransforms();
                BakeResult empty = NavigationBake.BakeNavigationZone(scene, zoneEntity, asset);
                Assert.False(empty.Baked);
                Assert.Equal(0, empty.TriangleCount);
                Assert.Equal(firstSize, ReadBlob(asset).Count);
                Assert.Contains("keeps its last bake", NavigationBake.DescribeBake(empty),
                    StringComparison.Ordinal);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A level's ground is often far wider than a zone (a static plane 2000 units across). Its
    /// triangles reach past the zone, and the bake sized the navmesh grid from them: a grid of
    /// over a hundred tiles a side, whose navmesh did not load at runtime. The zone's box bounds
    /// the bake.
    [Fact]
    public void AGroundWiderThanTheZoneBakesToTheZonesBox()
    {
        string dir = BakeFixtures.ScratchDir("scratch_navbake_plane_db");
        try
        {
            Instance asset = NewZoneAsset(dir);
            {
                using Scene scene = new Scene("bake_plane");
                NavigationScene.AddNavigationSceneManagers(scene);
                RigidBodyComponentManager bodies = scene.AddSystem<RigidBodyComponentManager>();
                EntityHandle groundEntity = scene.CreateEntity("ground");
                ref RigidBodyComponent plane = ref bodies.Add(groundEntity);
                plane.Motion = MotionKind.Static;
                plane.Shape = ShapeKind.Plane;
                plane.PlaneHalfExtent = 1000.0f;
                EntityHandle zoneEntity = scene.CreateEntity("zone");
                scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity).Extents =
                    new Float3(20, 6, 20);
                scene.UpdateTransforms();

                Assert.True(NavigationBake.BakeNavigationZone(scene, zoneEntity, asset).Baked);
                List<byte> blob = ReadBlob(asset);
                Assert.True(NavigationBlob.ReadGrid(CollectionsMarshal.AsSpan(blob),
                    out NavigationTileGridDesc grid));

                // The zone's 40 units, not the ground's 2000.
                Assert.Equal(3, grid.CountX);
                Assert.Equal(3, grid.CountY);
                Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(blob),
                    new Float3(-15, 0, -15), new Float3(15, 0, 15)));
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// The regression the source rule exists for: the bake read every render mesh, so a car or a
    /// walker standing in a zone baked a hole in the road under itself. Only static, solid
    /// bodies are level geometry: dynamic and kinematic bodies, triggers and a bare render mesh
    /// across the floor leave the path open; a static wall in the same place cuts it.
    [Fact]
    public void OnlyStaticSolidBodiesAreBakedWhatMovesAndBareMeshesAreNot()
    {
        List<byte> open = [];
        int triangles = BakeMovers(false, open);

        // The ground's box, nothing else.
        Assert.Equal(12, triangles);
        Assert.NotEmpty(open);
        Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(open),
            new Float3(-8, 0, 0), new Float3(8, 0, 0)));
        Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(open),
            new Float3(-8, 0, -5), new Float3(8, 0, -5)));

        List<byte> walled = [];
        triangles = BakeMovers(true, walled);

        // The ground and the wall.
        Assert.Equal(24, triangles);
        Assert.NotEmpty(walled);
        Assert.False(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(walled),
            new Float3(-8, 0, 0), new Float3(8, 0, 0)));
    }

    [Fact]
    public void TerrainContributesWalkableSurfaceToTheBake()
    {
        List<byte> blob = [];
        BakeFixtures.BakeTerrainZone(
            BakeFixtures.MakeTerrain(0.0f, 10.0f, 32.0f, (gx, gz) => 2.0f),
            new Float3(14, 8, 14), out int triangles, blob);
        Assert.True(triangles > 0);
        Assert.NotEmpty(blob);
        Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(blob),
            new Float3(-10, 2, 0), new Float3(10, 2, 0)));
    }

    [Fact]
    public void AnAgentPathsAcrossSlopedTerrain()
    {
        // A gentle ramp: ~4 units of rise over the 32-unit footprint, ~7 degrees.
        List<byte> blob = [];
        BakeFixtures.BakeTerrainZone(
            BakeFixtures.MakeTerrain(0.0f, 10.0f, 32.0f, (gx, gz) => gx * (4.0f / 64.0f)),
            new Float3(14, 8, 14), out _, blob);
        Assert.NotEmpty(blob);
        Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(blob),
            new Float3(-10, 1, 0), new Float3(10, 3, 0)));
    }

    [Fact]
    public void ATooSteepTerrainWallSplitsTheNavmesh()
    {
        // A cliff across the middle: ~24 units of rise over one cell, far past the walkable
        // slope filter, so the two plateaus must not connect.
        List<byte> blob = [];
        BakeFixtures.BakeTerrainZone(
            BakeFixtures.MakeTerrain(0.0f, 30.0f, 32.0f, (gx, gz) => (gx < 32) ? 1.0f : 25.0f),
            new Float3(14, 28, 14), out _, blob);
        Assert.NotEmpty(blob);
        Assert.False(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(blob),
            new Float3(-10, 1, 0), new Float3(10, 25, 0)));

        // Each plateau itself remains walkable.
        Assert.True(BakeFixtures.PathAcross(CollectionsMarshal.AsSpan(blob),
            new Float3(-10, 1, 0), new Float3(-3, 1, 6)));
    }

    /// A bake writes the zone's asset itself and leaves the scene clean: what it says asks for a
    /// cook, not a save the page has nothing for.
    [Fact]
    public void ABakesMessageAsksForACookNotASave()
    {
        BakeResult result = new BakeResult
        {
            Baked = true,
            TriangleCount = 12,
        };
        string text = NavigationBake.DescribeBake(result);
        Assert.Contains("Cook", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Save", text, StringComparison.Ordinal);
    }

    /// Nothing checked a zone's cell size, and the tile grid divides by it.
    [Fact]
    public void AZoneWhoseCellSizeIsZeroIsNotBakedAndTheBakeSaysWhy()
    {
        string dir = BakeFixtures.ScratchDir("scratch_navbake_zero_db");
        try
        {
            Instance asset = NewZoneAsset(dir);
            {
                using Scene scene = new Scene("bake_zero");
                NavigationScene.AddNavigationSceneManagers(scene);
                _ = scene.AddSystem<RigidBodyComponentManager>();
                _ = BakeFixtures.AddBody(scene, "ground", new Float3(0, -0.5f, 0),
                    new Float3(10, 0.5f, 10), MotionKind.Static);
                EntityHandle zoneEntity = scene.CreateEntity("zone");
                ref NavMeshZoneComponent zone =
                    ref scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity);
                zone.Extents = new Float3(15, 10, 15);
                zone.CellSize = 0.0f;
                scene.UpdateTransforms();

                BakeResult result = NavigationBake.BakeNavigationZone(scene, zoneEntity, asset);
                Assert.False(result.Baked);
                Assert.True(result.UnusableCells);
                Assert.Contains("Cell Size", NavigationBake.DescribeBake(result),
                    StringComparison.Ordinal);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A scratch database over `dir` with one zone asset instance in it. The database is not
    /// disposable in the port, so the instance alone comes back.
    private static Instance NewZoneAsset(string dir)
    {
        NavigationResources.RegisterAll();
        NavigationPipeline.RegisterAll();

        NativeFileSystem mount = new NativeFileSystem(dir);
        SerializerFactory serializers = (stream, mode) =>
            new BinarySerializerContext(stream, mode);
        ContentDatabase database = new ContentDatabase(mount, serializers, "rasset");
        Instance? instance =
            database.RootGroup.CreateInstance("zone", BakeFixtures.ZoneAssetType);
        Assert.NotNull(instance);
        return instance!;
    }

    /// The navmesh sidecar an asset instance holds, read as the runtime would.
    private static List<byte> ReadBlob(Instance instance)
    {
        NavigationZoneAsset asset = Assert.IsType<NavigationZoneAsset>(instance.ReadObject());
        Assert.True(NavigationZoneStorage.EnsureNavMeshLoaded(instance, asset).IsOk);
        return asset.NavMeshBlob;
    }

    /// Collects the zone's static geometry and bakes it with the zone's parameters; empty when
    /// there was nothing to bake or no walkable surface.
    private static int BakeCollected(Scene scene, EntityHandle zoneEntity, List<byte> outBlob)
    {
        ref readonly NavMeshZoneComponent zone =
            ref scene.GetSystem<NavMeshZoneComponentManager>()!.Get(zoneEntity);
        List<Float3> verts = [];
        List<uint> indices = [];
        int triangles = NavigationBake.CollectNavigationGeometry(scene, zoneEntity, zone.Extents,
            zone.CellSize, verts, indices);
        outBlob.Clear();
        if (triangles == 0)
        {
            return 0;
        }

        _ = NavigationMeshBuilder.BuildTiled(verts.ToArray(), indices.ToArray(),
            BakeFixtures.ParamsOf(in zone), outBlob);
        return triangles;
    }

    /// The movers scene: a ground, a car, a lift, a trigger porch and a wall that is only a
    /// mesh, with a static wall as well when `staticWall`. Answers the triangles collected.
    private static int BakeMovers(bool staticWall, List<byte> blob)
    {
        using Scene scene = new Scene("bake_movers");
        NavigationScene.AddNavigationSceneManagers(scene);
        _ = scene.AddSystem<RigidBodyComponentManager>();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>();
        _ = BakeFixtures.AddBody(scene, "ground", new Float3(0, -0.5f, 0),
            new Float3(10, 0.5f, 10), MotionKind.Static);

        // Across the middle, at x nought: a car, a lift, a trigger, and a wall that is only a
        // mesh.
        _ = BakeFixtures.AddBody(scene, "car", new Float3(0, 1, -5), new Float3(1, 1, 2),
            MotionKind.Dynamic);
        _ = BakeFixtures.AddBody(scene, "lift", new Float3(0, 1, 0), new Float3(1, 1, 2),
            MotionKind.Kinematic);
        _ = BakeFixtures.AddBody(scene, "porch", new Float3(0, 1, 5), new Float3(1, 1, 2),
            MotionKind.Static, true);
        meshes.Add(scene.CreateEntity("mesh wall")).Mesh.SetDirect(BakeFixtures.WallMesh());
        if (staticWall)
        {
            _ = BakeFixtures.AddBody(scene, "wall", new Float3(0, 1.5f, 0),
                new Float3(0.5f, 1.5f, 15), MotionKind.Static);
        }

        EntityHandle zoneEntity = scene.CreateEntity("zone");
        scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity).Extents =
            new Float3(15, 10, 15);
        scene.UpdateTransforms();
        return BakeCollected(scene, zoneEntity, blob);
    }
}
