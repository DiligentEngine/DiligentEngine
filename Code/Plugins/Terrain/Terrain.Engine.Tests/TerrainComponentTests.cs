using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Heightfield;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Terrain.Tests;

/// The terrain component's authored state and the GPU height cache behind it.
public class TerrainComponentTests
{
    private static readonly Guid TerrainId = new Guid(42, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    [Fact]
    public void AComponentSurvivesASceneRoundTrip()
    {
        MemoryStream blob = new MemoryStream();
        Guid id;

        using (Scene authored = new Scene())
        {
            TerrainComponentManager manager = authored.AddSystem<TerrainComponentManager>();
            EntityHandle entity = authored.CreateEntity("terrain");
            ref TerrainComponent component = ref manager.Add(entity);
            component.Terrain.SetId(TerrainId);
            component.CastShadows = false;
            component.Visible = false;
            id = authored.GetEntityId(entity);

            BinarySerializer writer = new BinarySerializer(blob, SerializeMode.Write);
            SceneSerializer.SerializeScene(writer, authored);
            Assert.True(writer.IsOk);
        }

        using Scene loaded = new Scene();
        TerrainComponentManager loadedManager = loaded.AddSystem<TerrainComponentManager>();
        _ = blob.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(blob, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded);
        Assert.True(reader.IsOk);

        EntityHandle found = loaded.FindEntity(id);
        Assert.True(found.IsAssigned);

        Assert.True(loadedManager.Has(found));
        Assert.Equal(TerrainId, loadedManager.Get(found).Terrain.Id);
        Assert.False(loadedManager.Get(found).CastShadows);
        Assert.False(loadedManager.Get(found).Visible);
        Assert.Equal(1u, loadedManager.ComponentCount);
    }

    [Fact]
    public void TheHeightCacheKeysByHeightfieldAndVersion()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();

        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Heightfield other = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);

        TerrainHeightTextureCache cache = new TerrainHeightTextureCache();

        // The first request creates and caches.
        TextureViewHandle first = cache.GetOrCreate(fixture.Device, grid, 1);
        Assert.True(first.IsValid);
        Assert.Equal(1, cache.Size);

        // The same grid at the same version hits, with no second entry.
        Assert.Equal(first, cache.GetOrCreate(fixture.Device, grid, 1));
        Assert.Equal(1, cache.Size);

        // A bumped version, which is what a sculpt produces, rebuilds IN PLACE.
        Assert.True(cache.GetOrCreate(fixture.Device, grid, 2).IsValid);
        Assert.Equal(1, cache.Size);

        // A DIFFERENT grid takes a second texture, so two terrains sharing one grid share one
        // texture and two grids never do.
        Assert.True(cache.GetOrCreate(fixture.Device, other, 1).IsValid);
        Assert.Equal(2, cache.Size);

        // An empty grid yields nothing at all.
        Heightfield empty = new Heightfield();
        Assert.False(cache.GetOrCreate(fixture.Device, empty, 1).IsValid);

        cache.Clear(fixture.Device);
        Assert.Equal(0, cache.Size);
    }

    [Fact]
    public void TheCacheKeysByUidRatherThanAddress()
    {
        // The failure an address keyed cache cannot survive: grid A dies, a FRESH grid B lands
        // on the same address at an equal version, and the cache serves A's dead texture for
        // B. Keying on the UID always passes; keying on the address passes only by luck.
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainHeightTextureCache cache = new TerrainHeightTextureCache();

        ulong uidA;
        {
            Heightfield a = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
            uidA = a.Uid;
            Assert.True(cache.GetOrCreate(fixture.Device, a, a.Version).IsValid);
            Assert.Equal(1, cache.Size);
        }

        Heightfield b = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Assert.NotEqual(uidA, b.Uid);

        Assert.True(cache.GetOrCreate(fixture.Device, b, b.Version).IsValid);
        Assert.Equal(2, cache.Size);

        cache.Clear(fixture.Device);
    }

    /// A version bump rebuilds in place: the old view sits in a submitted frame's descriptor
    /// set, so it is destroyed through the device, which keeps it until that frame has run.
    [Fact]
    public void AVersionBumpRebuildDestroysTheOldTextureThroughTheDevice()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        TerrainHeightTextureCache cache = new TerrainHeightTextureCache();

        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        TextureViewHandle first = cache.GetOrCreate(fixture.Device, grid, grid.Version);
        Assert.True(first.IsValid);

        grid.BumpVersion();
        TextureViewHandle second = cache.GetOrCreate(fixture.Device, grid, grid.Version);
        Assert.True(second.IsValid);
        Assert.False(fixture.Device.IsLive(first), "the old view went, not leaked");
        Assert.Equal(1, cache.Size);

        cache.Clear(fixture.Device);
        Assert.False(fixture.Device.IsLive(second));
    }

    /// Stopping play in the editor destroys the run's scenes from a toolbar click, mid frame
    /// loop: the terrain's height texture is still bound by a submitted frame's descriptor set.
    /// Clear destroys it through the device, which keeps it until that frame has run.
    [Fact]
    public void ClearDestroysLiveEntriesThroughTheDevice()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();
        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        TerrainHeightTextureCache cache = new TerrainHeightTextureCache();
        TextureViewHandle view = cache.GetOrCreate(fixture.Device, grid, grid.Version);
        Assert.True(view.IsValid);
        cache.Clear(fixture.Device);
        Assert.Equal(0, cache.Size);
        Assert.False(fixture.Device.IsLive(view));
    }

    /// A cut grid extracts its holed chunks' own buffers and the mask beside them, and the
    /// teardown drops both.
    [Fact]
    public void ACutHeightfieldExtractsItsHoledChunksAndItsMask()
    {
        using NullDeviceFixture fixture = new NullDeviceFixture();

        using Scene scene = new Scene();
        TerrainScene.AddTerrainSceneManagers(scene);

        TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
        Assert.NotNull(manager);
        manager.SetRenderContext(fixture.Device, 7);

        // Two chunks a side, so one cut sample lands in exactly one of the four.
        Heightfield grid = new Heightfield(129, new Float2(128.0f, 128.0f), 0.0f, 10.0f);
        TerrainResource resource = new TerrainResource();
        resource.Heightfield.SetDirect(grid);

        EntityHandle entity = scene.CreateEntity("terrain");
        manager.Add(entity).Terrain.SetDirect(resource);
        scene.Start();

        ExtractedScene solid = new ExtractedScene();
        manager.ExtractRenderData(solid);
        Assert.Equal(0, manager.HoledMeshCount(grid.Uid));
        Assert.Equal(0, manager.HoleTextureCount);
        TerrainRenderData data = (TerrainRenderData)solid.Items[0]!;
        Assert.Equal(0u, data.HoledMeshCount);
        Assert.False(data.HoleView.IsValid);

        // Inside the last chunk alone.
        grid.SetHole(100, 100, true);
        grid.BumpVersion();

        ExtractedScene cut = new ExtractedScene();
        manager.ExtractRenderData(cut);
        Assert.Equal(1, manager.HoledMeshCount(grid.Uid));
        Assert.Equal(1, manager.HoleTextureCount);
        data = (TerrainRenderData)cut.Items[0]!;
        Assert.True(data.HoleView.IsValid);
        Assert.Equal(1u, data.HoledMeshCount);
        Assert.Equal(3u, data.HoledMeshes.Span[0].ChunkIndex);
        Assert.True(data.HoledMeshes.Span[0].IndexBuffers[0].IsValid);

        // The DRAW rule: one cut sample drops no quad, the mask cutting the rim instead.
        Assert.Equal(64u * 64u * 6u, data.HoledMeshes.Span[0].SurfaceIndexCounts[0]);

        // The LAST chunk, which is also the one a size measured arena copy truncates.
        Assert.True(data.Chunks.Span[3].HasHoles);
        Assert.False(data.Chunks.Span[0].HasHoles);

        // Filled back in, and the record goes with it.
        grid.SetHole(100, 100, false);
        grid.BumpVersion();
        ExtractedScene filled = new ExtractedScene();
        manager.ExtractRenderData(filled);
        Assert.Equal(0, manager.HoledMeshCount(grid.Uid));

        grid.SetHole(5, 5, true);
        grid.BumpVersion();
        ExtractedScene again = new ExtractedScene();
        manager.ExtractRenderData(again);
        Assert.Equal(1, manager.HoledMeshCount(grid.Uid));

        manager.ClearGpu();
        Assert.Equal(0, manager.HoledMeshCount(grid.Uid));
        Assert.Equal(0, manager.HoleTextureCount);
    }

    [Fact]
    public void ClearGpuFreesWhileTheDeviceIsStillAlive()
    {
        // The manager's cache would otherwise hold a live texture across the device's own
        // destruction. The subsystem calls this on scene destroy and at shutdown; this pins
        // the manager side of that contract headless.
        using NullDeviceFixture fixture = new NullDeviceFixture();

        using Scene scene = new Scene();
        TerrainScene.AddTerrainSceneManagers(scene);

        TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
        Assert.NotNull(manager);
        manager.SetRenderContext(fixture.Device, 7);

        Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        TerrainResource resource = new TerrainResource();
        resource.Heightfield.SetDirect(grid);

        EntityHandle entity = scene.CreateEntity("terrain");
        manager.Add(entity).Terrain.SetDirect(resource);
        scene.Start();

        ExtractedScene snapshot = new ExtractedScene();
        manager.ExtractRenderData(snapshot);

        // The extract built and cached the texture.
        Assert.Equal(1, manager.HeightTextureCount);

        manager.ClearGpu();
        Assert.Equal(0, manager.HeightTextureCount);

        // Idempotent, and a later extract finds no device and does nothing.
        manager.ClearGpu();
        manager.ExtractRenderData(snapshot);
        Assert.Equal(0, manager.HeightTextureCount);
    }

    [Fact]
    public void TheSnapshotOutlivesTheSceneItCameFrom()
    {
        // The snapshot has to be SELF CONTAINED: readable at record time even once the scene,
        // its manager and every cache the extract read from are gone. A borrowed quadtree
        // pointer is a use after free the moment a mid frame mutation rebuilds the cache.
        ExtractedScene snapshot = new ExtractedScene();
        {
            using NullDeviceFixture fixture = new NullDeviceFixture();

            using Scene scene = new Scene();
            TerrainScene.AddTerrainSceneManagers(scene);

            TerrainComponentManager? manager = scene.GetSystem<TerrainComponentManager>();
            Assert.NotNull(manager);
            manager.SetRenderContext(fixture.Device, 7);

            Heightfield grid = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
            TerrainResource resource = new TerrainResource();
            resource.Heightfield.SetDirect(grid);

            EntityHandle entity = scene.CreateEntity("terrain");
            manager.Add(entity).Terrain.SetDirect(resource);
            scene.Start();

            manager.ExtractRenderData(snapshot);
            manager.ClearGpu();
        }

        Assert.Equal(1, snapshot.Size);

        TerrainRenderData data = (TerrainRenderData)snapshot.Items[0]!;
        Assert.False(data.Chunks.IsEmpty);
        Assert.False(data.Nodes.IsEmpty);
        Assert.True(data.NodeCount > 0);

        // The cull and the level selection run straight off the snapshot, with no living
        // producer anywhere: the whole grid is visible from above.
        Float4x4 view = Float4x4.LookAtRH(new Float3(32.0f, 100.0f, 32.0f),
            new Float3(32.0f, 0.0f, 32.1f), new Float3(0.0f, 0.0f, 1.0f));
        Float4x4 projection = Float4x4.PerspectiveFovRH(1.2f, 1.0f, 0.1f, 1000.0f);
        BoundingFrustum frustum = new BoundingFrustum(data.ChunkToWorld * (view * projection));

        List<ChunkDraw> draws = [];
        TerrainChunks.ExtractVisibleChunkDraws(data.Nodes.Span[..(int)data.NodeCount],
            data.Chunks.Span[..(int)data.ChunkCount], data.ChunkToWorld, view, projection,
            frustum, data.Thresholds[..(int)data.ThresholdCount], 0.0f, draws);
        Assert.NotEmpty(draws);
    }

    /// Navigation bakes from the scene's static geometry sources; a terrain's is its surface:
    /// faces up, sampled no finer than the detail asked for, holes left open, nothing when the
    /// entity is inactive or the box misses it.
    [Fact]
    public void TheSurfaceIsStaticGeometryHolesOpenFacesUp()
    {
        using Scene scene = new Scene("terrain_geometry");
        TerrainComponentManager manager = scene.AddSystem<TerrainComponentManager>();
        Heightfield field = new Heightfield(17, new Float2(16.0f, 16.0f), 0.0f, 10.0f);
        TerrainResource terrain = new TerrainResource();
        terrain.Heightfield.SetDirect(field);
        EntityHandle entity = scene.CreateEntity("terrain");
        manager.Add(entity).Terrain.SetDirect(terrain);
        scene.UpdateTransforms();

        IStaticGeometrySource? source = manager.AsStaticGeometrySource;
        Assert.NotNull(source);
        AABB all = new AABB(new Float3(-20, -20, -20), new Float3(20, 20, 20));
        List<Float3> triangles = [];

        // Finer than the unit samples.
        source.CollectStaticGeometry(scene, all, 0.3f, triangles);
        Assert.Equal(16 * 16 * 2 * 3, triangles.Count);
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Float3 a = triangles[i + 1] - triangles[i];
            Float3 b = triangles[i + 2] - triangles[i];

            // The y of the cross: up.
            Assert.True(((a.Z * b.X) - (a.X * b.Z)) > 0.0f);
        }

        // Coarser: every two samples.
        triangles.Clear();
        source.CollectStaticGeometry(scene, all, 2.0f, triangles);
        Assert.Equal(8 * 8 * 2 * 3, triangles.Count);

        field.SetHole(8, 8, true);
        triangles.Clear();
        source.CollectStaticGeometry(scene, all, 0.3f, triangles);
        Assert.True(triangles.Count < (16 * 16 * 2 * 3));
        Assert.True(triangles.Count >= (((16 * 16) - 4) * 2 * 3),
            "only the blocks round the hole");

        triangles.Clear();
        source.CollectStaticGeometry(scene,
            new AABB(new Float3(30, -5, 30), new Float3(40, 5, 40)), 0.3f, triangles);
        Assert.Empty(triangles);
        scene.SetActive(entity, false);
        source.CollectStaticGeometry(scene, all, 0.3f, triangles);
        Assert.Empty(triangles);
    }
}
