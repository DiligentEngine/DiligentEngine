using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Engine.Physics;
using Diligent.Geometry;
using Diligent.Heightfield;
using Diligent.Physics;
using Diligent.Scenes;
using Terrain;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Navigation.Tests;

/// The static bodies, in-memory terrains and bake helpers the cases share.
public static class BakeFixtures
{
    public const string ZoneAssetType = "Navigation.NavigationZoneAsset";

    /// A wall-like render mesh across a zone (x nought, z from -15 to 15, three high), both
    /// faces: it blocks nothing, since render meshes are not level geometry.
    public static StaticMesh WallMesh()
    {
        StaticMesh mesh = new StaticMesh();
        foreach (Float3 p in (Float3[])[new Float3(0, 0, -15), new Float3(0, 3, -15),
            new Float3(0, 3, 15), new Float3(0, 0, 15)])
        {
            StaticMeshVertex v = new StaticMeshVertex
            {
                Position = p,
                Normal = new Float3(1, 0, 0),
            };
            mesh.Vertices.Add(v);
        }

        uint[] tris = [0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2];

        // The index buffer is SIZED and then written, as the engine's own meshes are.
        mesh.Indices.Resize((uint)tris.Length);
        for (uint i = 0; i < tris.Length; ++i)
        {
            mesh.Indices.Set(i, tris[i]);
        }
        mesh.CalculateBounds();
        return mesh;
    }

    /// A box rigid body: what the bake reads when it is static and solid.
    public static EntityHandle AddBody(Scene scene, string name, Float3 position, Float3 half,
        MotionKind motion, bool trigger = false)
    {
        ArgumentNullException.ThrowIfNull(scene);

        EntityHandle entity = scene.CreateEntity(name);
        scene.SetLocalPosition(entity, position);
        ref RigidBodyComponent body = ref scene.GetSystem<RigidBodyComponentManager>()!.Add(entity);
        body.Motion = motion;
        body.HalfExtents = half;
        body.IsTrigger = trigger;
        return entity;
    }

    /// An in-memory terrain over a 65x65 heightfield, the smallest legal grid: heights come
    /// from the delegate in world Y, quantised onto [minY, maxY].
    public static TerrainResource MakeTerrain(float minY, float maxY, float worldSide,
        Func<int, int, float> heightAt)
    {
        ArgumentNullException.ThrowIfNull(heightAt);

        const int Side = 65;
        Heightfield field = new Heightfield(Side, new Float2(worldSide, worldSide), minY, maxY);
        for (int gz = 0; gz < Side; ++gz)
        {
            for (int gx = 0; gx < Side; ++gx)
            {
                field.SetSample(gx, gz, field.WorldYToSample(heightAt(gx, gz)));
            }
        }

        TerrainResource terrain = new TerrainResource();
        terrain.Heightfield.SetDirect(field);
        return terrain;
    }

    /// A scene, a zone and one terrain entity; answers the baked navmesh blob, empty on failure.
    public static void BakeTerrainZone(TerrainResource terrain, Float3 zoneExtents,
        out int outTriangles, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        using Scene scene = new Scene("bake_terrain");
        NavigationScene.AddNavigationSceneManagers(scene);
        TerrainComponentManager terrains = scene.AddSystem<TerrainComponentManager>();

        EntityHandle terrainEntity = scene.CreateEntity("terrain");
        terrains.Add(terrainEntity).Terrain.SetDirect(terrain);

        EntityHandle zoneEntity = scene.CreateEntity("zone");
        ref NavMeshZoneComponent z =
            ref scene.GetSystem<NavMeshZoneComponentManager>()!.Add(zoneEntity);
        z.Extents = zoneExtents;
        scene.UpdateTransforms();

        List<Float3> verts = [];
        List<uint> indices = [];
        outTriangles = NavigationBake.CollectNavigationGeometry(scene, zoneEntity, z.Extents,
            z.CellSize, verts, indices);
        if (outTriangles > 0)
        {
            NavigationBakeParams parameters = ParamsOf(ref z);
            _ = NavigationMeshBuilder.Build(verts.ToArray(), indices.ToArray(), parameters,
                outBlob);
        }
    }

    /// The bake parameters a zone component carries, as NavigationBake's own are.
    public static NavigationBakeParams ParamsOf(ref NavMeshZoneComponent zone) =>
        new NavigationBakeParams
        {
            CellSize = zone.CellSize,
            CellHeight = zone.CellHeight,
            AgentRadius = zone.AgentRadius,
            AgentHeight = zone.AgentHeight,
            AgentMaxClimb = zone.AgentMaxClimb,
            AgentMaxSlopeDegrees = zone.AgentMaxSlopeDegrees,
        };

    public static bool PathAcross(ReadOnlySpan<byte> blob, Float3 from, Float3 to)
    {
        using NavigationMesh mesh = new NavigationMesh();
        if (mesh.Load(blob).IsError || !mesh.IsValid)
        {
            return false;
        }

        using NavigationMeshQuery query = new NavigationMeshQuery(mesh);
        NavigationPath path = new NavigationPath();
        return query.FindPath(from, to, path).IsOk && path.Complete;
    }

    /// A scratch directory under the working directory, emptied.
    public static string ScratchDir(string name)
    {
        string dir = System.IO.Path.Join(CurrentDirectory, name);
        _ = RemoveDirectoryRecursive(dir);
        Assert.True(CreateDirectory(dir));
        return dir;
    }
}
