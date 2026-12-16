using System;
using Diligent.Content;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Engine.Run.Tests;

/// The scene load orchestration the run owns: the synchronous path, the streaming one, and the
/// ticket registry that sits over it.
///
/// The app still owns POLICY, which is what to load and what to do to a scene once it is live; what
/// is tested here is the bookkeeping both an editor and a player would otherwise hand roll
/// identically.
public sealed class SceneLoadTests
{
    public const string PrefabTypeName = "Diligent.Scenes.Resource.PrefabDocument";

    [Fact]
    public void ALoadPlacesItsPrefabsFromThePrefabTheResourcesLoaded()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_prefabs");
        Instance level = AuthorPlacements(fixture, out Guid prefabId);

        using ResourceManager resources = new ResourceManager(fixture.Database);
        resources.AddFactory(new PrefabFactory());
        using ApplicationRun instance = new ApplicationRun();

        // Never bound before: the load binds it for its three placements.
        Scene? first = instance.LoadScene(level, resources);
        Assert.NotNull(first);
        Assert.True(first.EntityCount == 6, "three crates, each with its lid");
        Assert.True(resources.FindHandle(prefabId)!.State == ResourceState.Ready,
            "loaded by the manager");

        // Changed on disk, not reloaded: both loads place the prefab the game has.
        FlattenPrefab(fixture, prefabId);
        Scene? second = instance.LoadScene(level, resources);
        Assert.True(second!.EntityCount == 6, "the loaded crate, not the file");
        SceneLoadHandle handle = instance.LoadSceneAsync(level, resources);
        Assert.False(handle.Failed);
        Assert.True(handle.Scene!.EntityCount == 6, "the streaming load places it too");

        // Reloaded, the next load places it as it now is.
        resources.Reload(prefabId);
        Scene? third = instance.LoadScene(level, resources);
        Assert.True(third!.EntityCount == 3, "three flat crates");
    }

    [Fact]
    public void ALoadWithoutThePrefabPlacesNothingOfIt()
    {
        // No factory makes a prefab: its placements are skipped, the rest of the level loads.
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_no_prefabs");
        Instance level = AuthorPlacements(fixture, out Guid prefabId);
        Assert.NotEqual(Guid.Empty, prefabId);

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();
        Scene? scene = instance.LoadScene(level, resources);
        Assert.NotNull(scene);
        Assert.Equal(0u, scene.EntityCount);
    }

    [Fact]
    public void ALevelLoadsByTheSceneAFieldNames()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_scene_ref");
        Instance level = AuthorLevel(fixture, "level");
        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();
        instance.SetSceneLoader(sceneId => Load(fixture, resources, instance, sceneId));

        Assert.True(!instance.LoadScene(new SceneRef()), "a field naming none loads nothing");
        Assert.Equal(0, instance.LoadSceneAsync(new SceneRef()));
        Assert.True(instance.LoadScene(new SceneRef(level.Id)));
        Assert.True(instance.GetScene() == null, "loaded, the level from the next pump");
        instance.PumpLoads();
        Assert.NotNull(instance.GetScene());
        Assert.Equal(2u, instance.GetScene()!.EntityCount);
    }

    /// A level loaded from the current level's own fixed step is loaded when the call returns, but
    /// the current level stays whole, the level and the only one ticking, until the next frame's
    /// pump adopts the new one and destroys it.
    [Fact]
    public void ALoadFromALevelsFixedStepIsAdoptedAtThePump()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_fixed_step");
        Instance level = AuthorLevel(fixture, "level");
        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();
        instance.SetSceneLoader(sceneId => Load(fixture, resources, instance, sceneId));
        Assert.True(instance.LoadScene(new SceneRef(level.Id)));
        instance.PumpLoads();
        Scene? current = instance.GetScene();
        Assert.NotNull(current);
        LevelExit exit = current.AddSystem<LevelExit>();
        exit.Instance = instance;
        exit.Next = new SceneRef(level.Id);

        // Two fixed steps of a quarter second each.
        instance.Scenes.BeginFrame(new FrameTime(0.5f, 1.0f, 1.0f, 1.0f, 0.25f));
        Assert.True(exit.Loaded, "loaded from the fixed step");
        Assert.True(exit.Steps == 2, "the level kept stepping");
        Assert.True(ReferenceEquals(instance.GetScene(), current),
            "still the level until the pump");
        Assert.True(instance.Scenes.ActiveScenes.Length == 1,
            "the new scene waits inactive");
        Assert.Equal(2, instance.Scenes.SceneCount);

        instance.PumpLoads();
        Assert.False(ReferenceEquals(instance.GetScene(), current));
        Assert.True(instance.Scenes.IsActive(instance.GetScene()!));
        Assert.True(instance.Scenes.SceneCount == 1, "the old level destroyed");
    }

    [Fact]
    public void TheSyncPathReturnsAnActiveResolvedScene()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_sync");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        Scene? scene = instance.LoadScene(level, resources);
        Assert.NotNull(scene);
        Assert.Equal(2u, scene.EntityCount);

        // The synchronous path activates at once.
        Assert.True(instance.Scenes.IsActive(scene));
    }

    [Fact]
    public void TheAsyncPathStaysInactiveUntilActivated()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_async");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        SceneLoadHandle handle = instance.LoadSceneAsync(level, resources);
        Assert.NotNull(handle.Scene);
        Assert.False(handle.Failed);

        // Inactive while it loads: it must not tick or draw half built.
        Assert.False(instance.Scenes.IsActive(handle.Scene));

        // Nothing here binds anything asynchronously, so it is already whole.
        Assert.True(handle.IsComplete);
        Assert.Equal(1.0f, handle.Progress);

        Scene? activated = instance.ActivateLoadedScene(ref handle);
        Assert.NotNull(activated);
        Assert.Same(handle.Scene, activated);
        Assert.True(instance.Scenes.IsActive(activated));
        Assert.Equal(2u, activated.EntityCount);
    }

    [Fact]
    public void ALoadWithNoSceneStreamFailsCleanly()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_empty");
        Instance empty = fixture.Database.RootGroup.CreateInstance("empty",
            SceneContentFixture.SceneTypeName)!;

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        SceneLoadHandle handle = instance.LoadSceneAsync(empty, resources);
        Assert.True(handle.Failed);
        Assert.True(handle.IsComplete);
        Assert.Null(handle.Scene);

        Assert.Null(instance.LoadScene(empty, resources));
    }

    [Fact]
    public void ATicketPollsToCompletionAndRunsTheAppsPolicy()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_ticket");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        // No current scene at launch, which is what a first boot looks like.
        Assert.False(instance.SceneReady);

        Scene? policyRanOn = null;
        instance.SetSceneActivationPolicy(scene => policyRanOn = scene);

        SceneLoadHandle handle = instance.LoadSceneAsync(level, resources);
        Assert.NotNull(handle.Scene);
        Scene pending = handle.Scene;

        int ticket = instance.TrackLoad(handle);

        // One based, nought being reserved for "did not start".
        Assert.Equal(1, ticket);

        // Registered but not pumped: not complete, still inactive, policy not run.
        Assert.False(instance.LoadComplete(ticket));
        Assert.False(instance.LoadFailed(ticket));
        Assert.Equal(1.0f, instance.LoadProgress(ticket));
        Assert.False(instance.Scenes.IsActive(pending));
        Assert.Null(policyRanOn);

        instance.PumpLoads();
        Assert.True(instance.LoadComplete(ticket));
        Assert.False(instance.LoadFailed(ticket));
        Assert.Equal(1.0f, instance.LoadProgress(ticket));
        Assert.True(instance.Scenes.IsActive(pending));
        Assert.Same(pending, policyRanOn);
        Assert.Same(pending, instance.GetScene());
        Assert.True(instance.SceneReady);

        // Idempotent: an already activated load is skipped.
        instance.PumpLoads();
        Assert.Same(pending, policyRanOn);

        // And an unknown ticket never hangs a caller polling it in a loop.
        Assert.True(instance.LoadComplete(999));
        Assert.False(instance.LoadFailed(999));
        Assert.Equal(1.0f, instance.LoadProgress(999));
    }

    [Fact]
    public void ALevelLoadReplacesTheSceneItLandsOver()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_replace");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();
        instance.SetSceneActivationPolicy(scene =>
        {
            scene.Start();
            scene.SetSimulationEnabled(true);
        });

        _ = instance.TrackLoad(instance.LoadSceneAsync(level, resources));
        instance.PumpLoads();
        Scene? first = instance.GetScene();
        Assert.NotNull(first);
        Assert.Equal(1, instance.Scenes.SceneCount);

        // The same level again, as a restart loads it: the new copy is the run's scene and the
        // scene manager's current, and the old one is gone rather than ticking unseen.
        SceneLoadHandle handle = instance.LoadSceneAsync(level, resources);
        Scene? second = handle.Scene;
        _ = instance.TrackLoad(handle);
        Assert.True(instance.Scenes.SceneCount == 2,
            "both exist while the new one loads");
        instance.PumpLoads();
        Assert.Same(second, instance.GetScene());
        Assert.Same(second, instance.Scenes.CurrentScene);
        Assert.True(instance.Scenes.IsActive(second!));
        Assert.True(instance.Scenes.SceneCount == 1,
            $"{instance.Scenes.SceneCount} scenes after the load");
    }

    [Fact]
    public void AFailedLoadReadsTerminalByTicket()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_failed");
        Instance empty = fixture.Database.RootGroup.CreateInstance("empty",
            SceneContentFixture.SceneTypeName)!;

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        int ticket = instance.TrackLoad(instance.LoadSceneAsync(empty, resources));
        Assert.Equal(1, ticket);

        // A failed handle is skipped rather than activated, and stays terminal.
        instance.PumpLoads();
        Assert.True(instance.LoadComplete(ticket));
        Assert.True(instance.LoadFailed(ticket));
        Assert.False(instance.SceneReady);
    }

    [Fact]
    public void DestroyingAPendingSceneSweepsItsTrackedLoad()
    {
        // The tracked handle BORROWS its scene. Destroying a pending one before it activates has to
        // drop the tracked load, or the next pump would activate a scene that had gone.
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_sweep");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        SceneLoadHandle handle = instance.LoadSceneAsync(level, resources);
        Assert.NotNull(handle.Scene);
        Scene pending = handle.Scene;

        int ticket = instance.TrackLoad(handle);
        Assert.False(instance.LoadComplete(ticket));

        instance.DestroyScene(pending);

        // Nothing left to activate.
        instance.PumpLoads();
        Assert.True(instance.LoadComplete(ticket));
        Assert.False(instance.LoadFailed(ticket));
        Assert.False(instance.SceneReady);
    }

    [Fact]
    public void ClearScenesDropsLoadsStillInFlight()
    {
        // A stop that keeps the instance tears the scenes down while a load may still be in flight,
        // and that load borrows a scene from the group. Dropping the tracked entries FIRST is what
        // stops the next pump, which still runs every frame, from activating and starting a scene
        // that had just gone.
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_clear");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        Scene? live = instance.LoadScene(level, resources);
        Assert.NotNull(live);
        instance.SetScene(live);
        Assert.True(instance.SceneReady);

        int ticket = instance.TrackLoad(instance.LoadSceneAsync(level, resources));
        Assert.False(instance.LoadComplete(ticket));

        // The live scene, and the pending inactive one.
        Assert.Equal(2, instance.Scenes.SceneCount);

        bool policyRan = false;
        instance.SetSceneActivationPolicy(scene => policyRan = true);

        instance.ClearScenes();
        Assert.Equal(0, instance.Scenes.SceneCount);
        Assert.Null(instance.GetScene());
        Assert.False(instance.SceneReady);

        instance.PumpLoads();
        Assert.False(policyRan);
        Assert.True(instance.LoadComplete(ticket));
        Assert.Null(instance.GetScene());
    }

    [Fact]
    public void ASuccessfulLoadIsRetiredOnActivation()
    {
        // The registry must not grow without bound. After activation the entry is dropped, so
        // re-destroying the now live scene is a safe no op and the ticket still reads terminal
        // safe: what a caller can observe is unchanged.
        using SceneContentFixture fixture = new SceneContentFixture("scratch_gi_load_retire");
        Instance level = AuthorLevel(fixture, "level");

        using ResourceManager resources = new ResourceManager(fixture.Database);
        using ApplicationRun instance = new ApplicationRun();

        int ticket = instance.TrackLoad(instance.LoadSceneAsync(level, resources));
        instance.PumpLoads();
        Assert.True(instance.SceneReady);

        Scene? live = instance.GetScene();
        Assert.NotNull(live);
        Assert.True(instance.LoadComplete(ticket));

        instance.DestroyScene(live);
        instance.PumpLoads();
        Assert.True(instance.LoadComplete(ticket));
    }

    /// A tiny entities only scene, saved through the database, and the instance it lives in.
    private static Instance AuthorLevel(SceneContentFixture fixture, string name)
    {
        Instance instance = fixture.Database.RootGroup.CreateInstance(name,
            SceneContentFixture.SceneTypeName)!;

        using Scene authored = new Scene("level");
        _ = authored.CreateEntity("a");
        _ = authored.CreateEntity("b");
        Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);

        return instance;
    }

    /// A crate prefab (the crate and its lid) and a level placing it three times, as stored.
    private static Instance AuthorPlacements(SceneContentFixture fixture, out Guid prefabId)
    {
        using Scene template = new Scene("crate");
        EntityHandle crate = template.CreateEntity("Crate");
        template.SetParent(template.CreateEntity("Lid"), crate);
        Instance prefab = fixture.Database.RootGroup.CreateInstance("crate", PrefabTypeName)!;
        Assert.True(SceneStorage.SavePrefab(template, prefab).IsOk);
        prefabId = prefab.Id;

        using Scene authored = new Scene("level");
        for (int i = 0; i < 3; i++)
        {
            Core.IO.IStream? payload = prefab.ReadData("scene");
            Assert.NotNull(payload);
            Assert.True(authored.IsValid(PrefabSpawn.Spawn(authored, payload, prefabId)));
            (payload as IDisposable)?.Dispose();
        }

        Instance level = fixture.Database.RootGroup.CreateInstance("level",
            SceneContentFixture.SceneTypeName)!;
        Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
        return level;
    }

    /// The crate made a single entity on disk, as an edit the game has not reloaded.
    private static void FlattenPrefab(SceneContentFixture fixture, Guid prefabId)
    {
        using Scene template = new Scene("crate");
        _ = template.CreateEntity("Flat");
        Assert.True(
            SceneStorage.SavePrefab(template, fixture.Database.GetInstance(prefabId)!).IsOk);
    }

    /// What the app does to turn a scene id into a load, as a host's loader does.
    private static SceneLoadHandle Load(SceneContentFixture fixture, ResourceManager resources,
        ApplicationRun instance, Guid sceneId)
    {
        Instance? sceneInstance = fixture.Database.GetInstance(sceneId);
        if (sceneInstance == null)
        {
            return new SceneLoadHandle { Failed = true };
        }

        return instance.LoadSceneAsync(sceneInstance, resources);
    }

    /// Loads `Next` on its first fixed step, as a behaviour's level exit does.
    internal sealed class LevelExit : SceneSystem
    {
        public ApplicationRun? Instance;

        public SceneRef Next;

        public int Steps;

        public bool Loaded;

        public override void OnFixedUpdate(float fixedDeltaTime)
        {
            if (Steps++ == 0)
            {
                Loaded = Instance!.LoadScene(Next);
            }
        }
    }
}
