using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Resource;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Spawning through the scene's system, by id and by reference: placement, the subtree bind,
/// the record, every way it answers nothing, and the prefab it spawns from being the loaded one
/// (an overwrite on disk reaches it only through a reload, an eviction refuses it, a first
/// spawn loads it at once, and what it nests loads through the manager too).
public class PrefabSpawnSystemTests
{
    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-4f;

    /// A spawn system in a scene with the Ammo components, its source the fixture's manager.
    private static PrefabSpawnSystem Spawner(Scene scene, PrefabDatabaseFixture fixture)
    {
        _ = scene.AddSystem<AmmoManager>();
        PrefabSpawnSystem spawner = scene.AddSystem<PrefabSpawnSystem>();
        spawner.SetSource(fixture.Resources);
        return spawner;
    }

    /// The rounds of the Ammo on <paramref name="entity"/>.
    private static int Rounds(Scene scene, EntityHandle entity) =>
        scene.GetSystem<AmmoManager>()!.Get(entity).Rounds;

    [Fact]
    public void ASpawnLandsWhereItWasAskedWithItsChildren()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_system");
        Guid turret = fixture.StoreTurret("turret", 30);

        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);
        Assert.True(spawner.HasSource);

        EntityHandle anchor = scene.CreateEntity("anchor");
        scene.SetLocalPosition(anchor, new Float3(10, 0, 0));

        Quaternion rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 1.0f);
        EntityHandle root = spawner.Spawn(turret, new Float3(1, 2, 3), rotation, anchor);
        Assert.True(root.IsAssigned);
        Assert.Equal("Turret", scene.GetEntityName(root));
        Assert.Equal(anchor, scene.GetParent(root));
        Assert.Equal(1u, scene.GetChildCount(root));

        Transform local = scene.GetLocalTransform(root);
        Assert.True(Near(local.Position.X, 1) && Near(local.Position.Z, 3),
            "position is local to the parent");
        Assert.True(Near(local.Rotation.Y, rotation.Y));
        scene.UpdateTransforms();
        Assert.True(Near(scene.GetWorldPosition(root).X, 11));

        // Twice is two instances, each recorded on the scene.
        EntityHandle second = spawner.Spawn(turret, Float3.Zero);
        Assert.True(second.IsAssigned);
        Assert.NotEqual(root, second);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(second));
        Assert.NotNull(scene.FindPrefabInstanceByRoot(scene.GetEntityId(root)));
        Assert.NotNull(scene.FindPrefabInstanceByRoot(scene.GetEntityId(second)));
    }

    /// Only the spawned subtree is bound: what was already in the scene is not re-walked.
    [Fact]
    public void ASpawnBindsItsOwnSubtreeAndNothingElse()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_bind");
        Guid turret = fixture.StoreTurret("turret", 30);

        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);
        AmmoManager? ammo = scene.GetSystem<AmmoManager>();
        Assert.NotNull(ammo);

        EntityHandle older = scene.CreateEntity("older");
        ammo.Add(older).Rounds = 5;

        EntityHandle root = spawner.Spawn(turret, Float3.Zero);
        Assert.Equal(30, ammo.Get(root).Rounds);
        Assert.Equal(1, ammo.Get(root).Binds);
        Assert.Equal(0, ammo.Get(older).Binds);
        Assert.Same(fixture.Resources, ammo.Resources);
    }

    [Fact]
    public void EveryFailureIsAnUnassignedHandle()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_fail");
        Guid turret = fixture.StoreTurret("turret", 1);

        using Scene scene = new Scene("level");
        _ = scene.AddSystem<AmmoManager>();
        PrefabSpawnSystem spawner = scene.AddSystem<PrefabSpawnSystem>();

        // No source yet.
        Assert.False(spawner.HasSource);
        Assert.False(spawner.Spawn(turret, Float3.Zero).IsAssigned);
        Assert.False(spawner.Spawn(new Ref<PrefabResource>(turret), Float3.Zero).IsAssigned);

        spawner.SetSource(fixture.Resources);
        Assert.False(spawner.Spawn(Guid.Empty, Float3.Zero).IsAssigned, "the nil id");
        Assert.False(spawner.Spawn(Guid.NewGuid(), Float3.Zero).IsAssigned, "an unknown id");
        Assert.False(spawner.Spawn(new Ref<PrefabResource>(Guid.NewGuid()), Float3.Zero)
            .IsAssigned, "an unknown reference");

        // An instance that is not a prefab: no scene stream to spawn.
        Instance? other = fixture.Database.RootGroup.CreateInstance("notes",
            PrefabDatabaseFixture.PrefabTypeName);
        Assert.NotNull(other);
        Assert.False(spawner.Spawn(other.Id, Float3.Zero).IsAssigned);

        Assert.Equal(0u, scene.EntityCount);
    }

    /// The prefab is read once, when it loads: a rewrite of its file after the first spawn spawns
    /// nothing new until the prefab reloads, and then every spawn after does.
    [Fact]
    public void AnOverwriteOnDiskChangesNothingUntilAReload()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_overwrite");
        Guid turret = fixture.StoreTurret("turret", 30);
        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);

        Assert.Equal(30, Rounds(scene, spawner.Spawn(turret, Float3.Zero)));
        Assert.Equal(turret, fixture.StoreTurret("turret", 45));
        Assert.Equal(30, Rounds(scene, spawner.Spawn(turret, Float3.Zero)));

        fixture.Resources.Reload(turret);
        Assert.Equal(45, Rounds(scene, spawner.Spawn(turret, Float3.Zero)));
        Assert.Equal(45,
            Rounds(scene, spawner.Spawn(new Ref<PrefabResource>(turret), Float3.Zero)));
    }

    /// A prefab deleted is still loaded until it is evicted (the editor evicts it when told of
    /// the deletion); evicted, the next spawn is refused, as an unknown prefab's is.
    [Fact]
    public void AnEvictedPrefabRefusesTheNextSpawn()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_evict");
        Guid turret = fixture.StoreTurret("turret", 30);
        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);

        Assert.True(spawner.Spawn(turret, Float3.Zero).IsAssigned);
        Assert.True(fixture.Database.DeleteInstance(turret).IsOk);
        Assert.True(spawner.Spawn(turret, Float3.Zero).IsAssigned,
            "loaded still: nothing evicted it yet");
        uint before = scene.EntityCount;

        fixture.Resources.Evict(turret);
        Assert.False(spawner.Spawn(turret, Float3.Zero).IsAssigned, "evicted: refused");
        Assert.False(spawner.Spawn(new Ref<PrefabResource>(turret), Float3.Zero).IsAssigned,
            "by reference too");
        Assert.Equal(before, scene.EntityCount);
    }

    /// A prefab nothing has loaded spawns at once, loaded synchronously, even when an
    /// asynchronous load of it is in flight: a spawn never waits a frame.
    [Fact]
    public void AFirstSpawnOfAnUnloadedPrefabArrivesAtOnce()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_first");
        Guid turret = fixture.StoreTurret("turret", 30);
        Guid crate = fixture.StoreTurret("crate", 12);
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager resources = new ResourceManager(fixture.Database, tasks);
        resources.AddFactory(fixture.Prefabs);

        using Scene scene = new Scene("level");
        _ = scene.AddSystem<AmmoManager>();
        PrefabSpawnSystem spawner = scene.AddSystem<PrefabSpawnSystem>();
        spawner.SetSource(resources);

        Assert.Null(resources.FindHandle(turret));
        EntityHandle root = spawner.Spawn(turret, Float3.Zero);
        Assert.True(root.IsAssigned);
        Assert.Equal(30, Rounds(scene, root));
        Assert.Equal(ResourceState.Ready, resources.FindHandle(turret)!.State);

        Proxy<PrefabResource> pending = resources.BindAsync<PrefabResource>(crate);
        Assert.Equal(ResourceState.Pending, pending.State);
        EntityHandle crateRoot = spawner.Spawn(crate, Float3.Zero);
        Assert.True(crateRoot.IsAssigned);
        Assert.Equal(12, Rounds(scene, crateRoot));
        Assert.Equal(ResourceState.Ready, pending.State);
    }

    /// A reference spawns the prefab it is bound to, or binds it then and there.
    [Fact]
    public void AReferenceSpawnsItsBoundPrefabOrBindsItAtOnce()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_ref");
        Guid turret = fixture.StoreTurret("turret", 30);
        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);

        Ref<PrefabResource> reference = new Ref<PrefabResource>(turret);
        Assert.False(reference.IsBound);
        EntityHandle first = spawner.Spawn(reference, new Float3(1, 0, 0));
        Assert.True(first.IsAssigned);
        Assert.Equal(30, Rounds(scene, first));
        Assert.True(Near(scene.GetLocalTransform(first).Position.X, 1));
        Assert.NotNull(fixture.Resources.FindHandle(turret));

        reference.Bind(fixture.Resources);
        Assert.Equal(ResourceState.Ready, reference.State);
        EntityHandle second = spawner.Spawn(reference, Float3.Zero);
        Assert.True(second.IsAssigned);
        Assert.NotEqual(first, second);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(second));
        Assert.NotNull(state);
        Assert.Equal(turret, state.PrefabId);
    }

    /// A prefab nesting another: the inner one loads through the manager as its own prefab, so a
    /// reload of it alone reaches the outer one's next spawn.
    [Fact]
    public void ANestedPrefabSpawnsThroughTheManager()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_spawn_nested");
        Guid inner = fixture.StoreTurret("turret", 30);

        // The outer prefab: a shell holding an instance of the inner one.
        Guid outer;
        {
            using Scene template = new Scene("shell");
            _ = template.AddSystem<AmmoManager>();
            EntityHandle shell = template.CreateEntity("Shell");
            PrefabResource? loaded = fixture.Resources.Bind<PrefabResource>(inner).Get;
            Assert.NotNull(loaded);
            IStream payload = loaded.OpenPayload();
            try
            {
                Assert.True(PrefabSpawn.Spawn(template, payload, inner, shell).IsAssigned);
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }

            Core.IO.MemoryStream captured = new Core.IO.MemoryStream();
            Assert.True(PrefabCapture.Capture(template, shell, captured,
                SceneStreamEncoding.Text).IsOk);
            Instance? record = fixture.Database.RootGroup.CreateInstance("shell",
                PrefabDatabaseFixture.PrefabTypeName);
            Assert.NotNull(record);
            PrefabDocument document = new PrefabDocument { Name = "shell" };
            Assert.True(record.WriteObject(document).IsOk);
            Assert.True(record
                .WriteData(SceneStorage.StreamName, captured.Bytes, StreamEncoding.Text).IsOk);
            outer = record.Id;
        }

        using Scene scene = new Scene("level");
        PrefabSpawnSystem spawner = Spawner(scene, fixture);
        EntityHandle root = spawner.Spawn(outer, Float3.Zero);
        Assert.True(root.IsAssigned);
        Assert.Equal("Shell", scene.GetEntityName(root));
        Assert.Equal(2, scene.PrefabInstanceCount);
        EntityHandle nested = scene.GetFirstChild(root);
        Assert.True(nested.IsAssigned);
        Assert.Equal("Turret", scene.GetEntityName(nested));
        Assert.Equal(30, Rounds(scene, nested));
        Assert.Equal(ResourceState.Ready, fixture.Resources.FindHandle(outer)!.State);

        // The inner prefab rewritten: what it nests is the loaded inner prefab, not its file.
        Assert.Equal(inner, fixture.StoreTurret("turret", 45));
        Assert.Equal(30,
            Rounds(scene, scene.GetFirstChild(spawner.Spawn(outer, Float3.Zero))));

        // Reloaded alone, the outer untouched: the outer's next spawn has it.
        fixture.Resources.Reload(inner);
        EntityHandle again = spawner.Spawn(outer, Float3.Zero);
        Assert.Equal(45, Rounds(scene, scene.GetFirstChild(again)));
    }
}
