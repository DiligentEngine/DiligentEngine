using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Engine.DefaultApp.Integration.Tests;

/// The client side net spawn resolver, against a REAL content database and the resource manager
/// that loads its prefabs.
///
/// This is the body a replicated spawn runs: a prefab guid arrives over the wire, and the resolver
/// has to turn it into a live entity in the scene the endpoint replicates, in the frame the message
/// arrives, so a prefab nothing has loaded yet is loaded then and there. The WIRING (that the
/// factory reaches each endpoint and survives a reconnect) and the handler CONTRACT (with a stand
/// in lambda) are covered elsewhere; this is the body itself, which was once a stub answering no
/// entity, so a replicated spawn was silently inert.
///
/// Every failure path matters as much as the success one, because each answers the same unassigned
/// handle: a spawn that produces nothing is the exact symptom this suite exists to attribute.
[Collection("DefaultAppSpawn")]
public sealed class SpawnResolverTests
{
    [Fact]
    public void AStoredPrefabResolvesIntoALiveEntity()
    {
        using SpawnContentFixture fixture = new SpawnContentFixture("scratch_spawn_resolver");
        Guid prefabId = fixture.StorePrefab("turret", "Turret", "Barrel");

        using Scene level = new Scene("level");
        EntityHandle root = DefaultApplication.ResolveNetworkPrefab(fixture.Resources, level,
            prefabId);

        Assert.True(level.IsValid(root),
            "the resolver produced an entity, alive in the scene it was asked for");

        // The whole subtree, not just the root: a prefab that spawns its root and drops its
        // children would pass a validity check and be wrong on screen.
        Assert.True(level.GetChildCount(root) == 1,
            $"the child came with it, got {level.GetChildCount(root)}");
    }

    [Fact]
    public void ResolvingTwiceProducesTwoIndependentEntities()
    {
        // A replicated spawn arrives once per networked instance, so the second must not alias the
        // first: the ids are freshly assigned per spawn, which is what lets replication address
        // them separately.
        using SpawnContentFixture fixture =
            new SpawnContentFixture("scratch_spawn_resolver_twice");
        Guid prefabId = fixture.StorePrefab("turret", "Turret", "Barrel");

        using Scene level = new Scene("level");
        EntityHandle first = DefaultApplication.ResolveNetworkPrefab(fixture.Resources, level,
            prefabId);
        EntityHandle second = DefaultApplication.ResolveNetworkPrefab(fixture.Resources, level,
            prefabId);

        Assert.True(level.IsValid(first) && level.IsValid(second), "both spawned and are alive");
        Assert.True(first != second, "and they are distinct entities, not one aliased twice");
    }

    [Fact]
    public void AFirstSpawnOfAnUnloadedPrefabArrivesInItsFrame()
    {
        // The replication that follows the spawn message names the entity at once: a resolver that
        // waited on an asynchronous load would leave it naming nothing.
        using SpawnContentFixture fixture =
            new SpawnContentFixture("scratch_spawn_resolver_first");
        Guid prefabId = fixture.StorePrefab("turret", "Turret", "Barrel");
        using Core.TaskPool tasks = new Core.TaskPool(2);
        using ResourceManager resources = new ResourceManager(fixture.Database, tasks);
        resources.AddFactory(fixture.Prefabs);

        // As a scene load leaves it while it binds.
        resources.SetAsyncBinds(true);

        using Scene level = new Scene("level");
        Assert.True(resources.FindHandle(prefabId) == null, "nothing has loaded it");
        EntityHandle root = DefaultApplication.ResolveNetworkPrefab(resources, level, prefabId);
        Assert.True(level.IsValid(root), "the entity exists on return");
        Assert.True(level.GetChildCount(root) == 1);
        Assert.True(resources.FindHandle(prefabId)!.State == ResourceState.Ready,
            "loaded by the spawn, not left pending");
    }

    [Fact]
    public void WithoutAManagerNothingSpawns()
    {
        // The app may never have been handed one. No entity, rather than half of one.
        using Scene level = new Scene("level");
        EntityHandle root = DefaultApplication.ResolveNetworkPrefab(null, level, Guid.Empty);

        Assert.True(!level.IsValid(root), "no manager resolved to nothing");
        Assert.True(level.EntityCount == 0, "and left the scene untouched");
    }

    [Fact]
    public void AnUnknownPrefabIdSpawnsNothing()
    {
        // The wire named something this client's content does not carry, which is a version skew
        // between peers rather than a fault here.
        using SpawnContentFixture fixture =
            new SpawnContentFixture("scratch_spawn_resolver_unknown");
        using Scene level = new Scene("level");

        EntityHandle root = DefaultApplication.ResolveNetworkPrefab(fixture.Resources, level,
            Guid.Empty);

        Assert.True(!level.IsValid(root), "an unknown id resolved to nothing");
        Assert.True(level.EntityCount == 0, "and left the scene untouched");
    }

    [Fact]
    public void AnInstanceWithNoSceneStreamSpawnsNothing()
    {
        // The instance EXISTS but carries no "scene" payload, which is what a half written or
        // wrong typed asset looks like. Distinct from the unknown id case: this one gets past the
        // database lookup and fails at the stream.
        using SpawnContentFixture fixture =
            new SpawnContentFixture("scratch_spawn_resolver_nostream");
        Instance instance = fixture.Database.RootGroup.CreateInstance("empty",
            SpawnContentFixture.PrefabTypeName)!;

        using Scene level = new Scene("level");
        EntityHandle root = DefaultApplication.ResolveNetworkPrefab(fixture.Resources, level,
            instance.Id);

        Assert.True(!level.IsValid(root),
            "an instance with no scene stream resolved to nothing");
        Assert.True(level.EntityCount == 0, "and left the scene untouched");
    }
}

/// Where a scene's spawns load their prefabs: the app's resources, whatever databases it holds.
///
/// A game run from its project folder has two: its cooked products and its sources (the scenes and
/// the prefabs, which are never cooked). Spawns once read a database of their own, which in that
/// mode was the cooked one, so a spawn by id found no prefab. Its resources now read the cooked
/// database over the sources, a prefab falling through, and every spawn loads through them.
[Collection("DefaultAppSpawn")]
public sealed class SpawnDatabaseTests
{
    [Fact]
    public void ASceneSpawnsThroughTheAppsResourcesFromTheSourcesBeneathTheCooked()
    {
        using SpawnContentFixture cooked = new SpawnContentFixture("scratch_spawn_db_cooked");
        using SpawnContentFixture sources = new SpawnContentFixture("scratch_spawn_db_sources");
        Guid prefabId = sources.StorePrefab("crate", "Crate", "Lid");

        // The project folder's resources: the cooked database over the sources.
        LayeredContentDatabase view =
            new LayeredContentDatabase(cooked.Database, sources.Database);
        using ResourceManager resources = new ResourceManager(view);
        resources.AddFactory(sources.Prefabs);
        view.SetFallthrough(storedTypeName => resources.ReadsAuthoredRecord(storedTypeName));
        try
        {
            using DefaultApplication app = new DefaultApplication();
            app.SetContentDatabase(cooked.Database);
            app.SetSceneDatabase(sources.Database);
            app.SetResourceManager(resources);

            using Scene level = new Scene("level");
            PrefabSpawnSystem spawner = level.AddSystem<PrefabSpawnSystem>();
            app.OnSystemsReady(level);
            Assert.True(spawner.HasSource);
            EntityHandle root = spawner.Spawn(prefabId, new Float3(1.0f, 2.0f, 3.0f));
            Assert.True(level.IsValid(root), "the prefab spawned through the resources");
            Assert.True(level.GetChildCount(root) == 1, "with its child");
            Assert.True(level.GetLocalTransform(root).Position.Y == 2.0f,
                "where it was asked for");
            Assert.True(resources.FindHandle(prefabId)!.State == ResourceState.Ready,
                "loaded by the manager");
        }
        finally
        {
            view.SetFallthrough(null);
        }
    }

    [Fact]
    public void ADatabaseAloneIsNoSource()
    {
        // The prefabs are there, but nothing loads them: no entity rather than a read from disk.
        using SpawnContentFixture content = new SpawnContentFixture("scratch_spawn_db_one");
        Guid prefabId = content.StorePrefab("crate", "Crate", "Lid");

        using DefaultApplication app = new DefaultApplication();
        app.SetContentDatabase(content.Database);

        using Scene level = new Scene("level");
        PrefabSpawnSystem spawner = level.AddSystem<PrefabSpawnSystem>();
        app.OnSystemsReady(level);
        Assert.False(spawner.HasSource);
        Assert.True(!level.IsValid(spawner.Spawn(prefabId, new Float3(0.0f, 0.0f, 0.0f))),
            "nothing spawned");
        Assert.Equal(0u, level.EntityCount);
    }
}
