using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Resource;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// A prefab as a resource: PrefabFactory loads the record's scene stream into a PrefabResource,
/// and PrefabPayloads opens loaded prefabs for a spawn.
public class PrefabResourceTests
{
    /// Spawns the loaded prefab into a fresh scene and returns its root's rounds, or -1.
    private static int SpawnedRounds(PrefabResource? prefab)
    {
        Assert.NotNull(prefab);

        using Scene scene = new Scene("level");
        AmmoManager ammo = scene.AddSystem<AmmoManager>();
        IStream payload = prefab.OpenPayload();
        try
        {
            EntityHandle root = PrefabSpawn.Spawn(scene, payload, prefab.Id);
            if (!root.IsAssigned)
            {
                return -1;
            }

            Assert.Equal("Turret", scene.GetEntityName(root));
            Assert.Equal(1u, scene.GetChildCount(root));
            ref readonly Ammo rounds = ref ammo.Get(root);
            return Unsafe.IsNullRef(in rounds) ? -2 : rounds.Rounds;
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }
    }

    /// The turret captured in the binary wire, under a prefab record of its own.
    private static Guid StoreBinaryTurret(PrefabDatabaseFixture fixture, string name, int rounds)
    {
        using Scene template = new Scene(name);
        AmmoManager ammo = template.AddSystem<AmmoManager>();
        EntityHandle root = template.CreateEntity("Turret");
        ammo.Add(root).Rounds = rounds;
        EntityHandle barrel = template.CreateEntity("Barrel");
        template.SetParent(barrel, root);
        Core.IO.MemoryStream captured = new Core.IO.MemoryStream();
        Assert.True(PrefabCapture.Capture(template, root, captured, SceneStreamEncoding.Binary)
            .IsOk);

        Instance? instance = fixture.Database.RootGroup.CreateInstance(name,
            PrefabDatabaseFixture.PrefabTypeName);
        Assert.NotNull(instance);
        PrefabDocument document = new PrefabDocument { Name = name };
        Assert.True(instance.WriteObject(document).IsOk);
        Assert.True(instance
            .WriteData(SceneStorage.StreamName, captured.Bytes, StreamEncoding.Binary).IsOk);
        return instance.Id;
    }

    /// A composer that gives a scratch scene the turret's manager, as the application's gives
    /// every manager it has.
    private static SceneComposer TurretComposer() =>
        new SceneComposer(scene => scene.AddSystem<AmmoManager>());

    /// Pumps until the proxy settles, as a frame loop would.
    private static void PumpUntilSettled<T>(ResourceManager manager, Proxy<T> proxy)
        where T : class
    {
        for (int attempt = 0; attempt < 2000; attempt++)
        {
            manager.Pump();
            if (proxy.State != ResourceState.Pending)
            {
                break;
            }

            Thread.Sleep(1);
        }
    }

    [Fact]
    public void ATextPrefabAndABinaryOneBind()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_bind");
        Guid text = fixture.StoreTurret("turret", 30);
        Guid binary = StoreBinaryTurret(fixture, "packed", 12);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());

        Proxy<PrefabResource> fromText = manager.Bind<PrefabResource>(text);
        Assert.Equal(ResourceState.Ready, fromText.State);
        Assert.NotNull(fromText.Get);
        Assert.Equal(text, fromText.Get.Id);
        Assert.Equal("turret", fromText.Get.Name);
        Assert.Equal(SceneStreamEncoding.Text, fromText.Get.Encoding);
        Assert.True(fromText.Get.PayloadSize > 0);
        Assert.Equal(30, SpawnedRounds(fromText.Get));

        Proxy<PrefabResource> fromBinary = manager.Bind<PrefabResource>(binary);
        Assert.Equal(ResourceState.Ready, fromBinary.State);
        Assert.NotNull(fromBinary.Get);
        Assert.Equal(SceneStreamEncoding.Binary, fromBinary.Get.Encoding);
        Assert.Equal(12, SpawnedRounds(fromBinary.Get));

        // One handle per prefab: binding again shares the product.
        Assert.Same(fromText.Get, manager.Bind<PrefabResource>(text).Get);
    }

    [Fact]
    public void AReferenceToAPrefabReachesReady()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_ref");
        Guid turret = fixture.StoreTurret("turret", 7);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());

        Ref<PrefabResource> reference = new Ref<PrefabResource>(turret);
        Assert.Equal(ResourceState.Unloaded, reference.State);
        reference.Bind(manager);
        Assert.Equal(ResourceState.Ready, reference.State);
        Assert.NotNull(reference.Get);
        Assert.Equal(turret, reference.Get.Id);
        Assert.Equal(7, SpawnedRounds(reference.Get));
    }

    [Fact]
    public void AnUnknownIdOrARecordThatIsNoPrefabFails()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_fail");
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());

        Proxy<PrefabResource> unknown = manager.Bind<PrefabResource>(Guid.NewGuid());
        Assert.Equal(ResourceState.Failed, unknown.State);
        Assert.Null(unknown.Get);

        // A prefab record with no scene stream.
        Instance? empty = fixture.Database.RootGroup.CreateInstance("empty",
            PrefabDatabaseFixture.PrefabTypeName);
        Assert.NotNull(empty);
        Assert.Equal(ResourceState.Failed, manager.Bind<PrefabResource>(empty.Id).State);

        // A scene, stream and all: never loaded through a prefab reference.
        using Scene level = new Scene("level");
        _ = level.CreateEntity("Ground");
        Instance? sceneRecord = fixture.Database.RootGroup.CreateInstance("level",
            "Diligent.Scenes.Resource.SceneDocument");
        Assert.NotNull(sceneRecord);
        Assert.True(SceneStorage.SaveScene(level, sceneRecord).IsOk);
        Assert.Equal(ResourceState.Failed, manager.Bind<PrefabResource>(sceneRecord.Id).State);
    }

    [Fact]
    public void AnAsyncBindCompletesOnPump()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_async");
        Guid turret = fixture.StoreTurret("turret", 9);
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(new PrefabFactory());

        Proxy<PrefabResource> proxy = manager.BindAsync<PrefabResource>(turret);
        Assert.Equal(ResourceState.Pending, proxy.State);
        Assert.Null(proxy.Get);

        PumpUntilSettled(manager, proxy);
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(9, SpawnedRounds(proxy.Get));
        Assert.Equal(0, manager.PendingCount);
    }

    [Fact]
    public void ATextPrefabLoadsInTheBinaryFormatGivenAComposer()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_transcode");
        Guid turret = fixture.StoreTurret("turret", 30);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory(TurretComposer()));

        Proxy<PrefabResource> loaded = manager.Bind<PrefabResource>(turret);
        Assert.Equal(ResourceState.Ready, loaded.State);
        Assert.NotNull(loaded.Get);
        Assert.Equal(SceneStreamEncoding.Binary, loaded.Get.Encoding);
        Assert.Equal("turret", loaded.Get.Name);
        Assert.Equal(30, SpawnedRounds(loaded.Get));

        // The stored record is untouched: the source stays text.
        Instance? record = fixture.Database.GetInstance(turret);
        Assert.NotNull(record);
        IStream? stored = record.ReadData(SceneStorage.StreamName);
        Assert.NotNull(stored);
        try
        {
            Assert.Equal(SceneStreamEncoding.Text, SceneStreamFormat.DetectEncoding(stored));
        }
        finally
        {
            (stored as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public void AnAsyncLoadTranscodesOnPump()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_transcode_async");
        Guid turret = fixture.StoreTurret("turret", 7);
        using TaskPool tasks = new TaskPool(2);
        using ResourceManager manager = new ResourceManager(fixture.Database, tasks);
        manager.AddFactory(new PrefabFactory(TurretComposer()));

        Proxy<PrefabResource> proxy = manager.BindAsync<PrefabResource>(turret);
        PumpUntilSettled(manager, proxy);

        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.NotNull(proxy.Get);
        Assert.Equal(SceneStreamEncoding.Binary, proxy.Get.Encoding);
        Assert.Equal(7, SpawnedRounds(proxy.Get));
    }

    [Fact]
    public void APrefabWithAComponentNoManagerReadsStaysText()
    {
        // The composer knows no ammo: the binary would be written without it, so the text is
        // kept, and a scene that has the manager spawns the prefab whole.
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_transcode_absent");
        Guid turret = fixture.StoreTurret("turret", 30);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory(new SceneComposer(scene => { })));

        Proxy<PrefabResource> loaded = manager.Bind<PrefabResource>(turret);
        Assert.Equal(ResourceState.Ready, loaded.State);
        Assert.NotNull(loaded.Get);
        Assert.Equal(SceneStreamEncoding.Text, loaded.Get.Encoding);
        Assert.Equal(30, SpawnedRounds(loaded.Get));
    }

    [Fact]
    public void TheSceneModulesFactoryTakesTheHostsComposer()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_transcode_module");
        Guid turret = fixture.StoreTurret("turret", 4);
        ResourceServiceTable services = new ResourceServiceTable();
        services.Add(typeof(SceneComposer), TurretComposer());

        ResourceModule[] modules = [SceneResources.Module];
        using ResourceFactorySet factories = new ResourceFactorySet();
        factories.Create(modules, services);
        Assert.Equal(1, factories.Count);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        factories.Register(manager);
        Assert.Equal(SceneStreamEncoding.Binary,
            manager.Bind<PrefabResource>(turret).Get!.Encoding);

        // A host offering none still loads prefabs, as stored.
        using ResourceFactorySet headless = new ResourceFactorySet();
        headless.Create(modules, new NoResourceServices());
        Assert.Equal(1, headless.Count);
        using ResourceManager plain = new ResourceManager(fixture.Database);
        headless.Register(plain);
        Assert.Equal(SceneStreamEncoding.Text, plain.Bind<PrefabResource>(turret).Get!.Encoding);
    }

    [Fact]
    public void AReloadReadsTheRewrittenStream()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_reload");
        Guid turret = fixture.StoreTurret("turret", 30);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());

        Proxy<PrefabResource> proxy = manager.Bind<PrefabResource>(turret);
        Assert.Equal(30, SpawnedRounds(proxy.Get));

        // Rewritten on disk: the loaded prefab is what it was until a reload.
        Assert.Equal(turret, fixture.StoreTurret("turret", 45));
        Assert.Equal(30, SpawnedRounds(proxy.Get));

        manager.Reload(turret);
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal(45, SpawnedRounds(proxy.Get));
        Assert.Equal(1, manager.GraveyardCount);
    }

    /// A prefab whose payload nests an instance of itself: its nested instance is refused, not
    /// spawned again.
    [Fact]
    public void APrefabNestingItselfIsRefused()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_self");
        Guid loop = fixture.StoreTurret("loop", 3);
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());

        // Its template: a shell holding an instance of the prefab itself, written past the
        // save's own refusal, as a bad edit outside the editor would.
        {
            using Scene template = new Scene("loop");
            _ = template.AddSystem<AmmoManager>();
            EntityHandle shell = template.CreateEntity("Shell");
            PrefabResource? plain = manager.Bind<PrefabResource>(loop).Get;
            Assert.NotNull(plain);
            IStream payload = plain.OpenPayload();
            try
            {
                Assert.True(PrefabSpawn.Spawn(template, payload, loop, shell).IsAssigned);
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }

            Core.IO.MemoryStream captured = new Core.IO.MemoryStream();
            Assert.True(PrefabCapture.Capture(template, shell, captured,
                SceneStreamEncoding.Text).IsOk);
            Instance? record = fixture.Database.GetInstance(loop);
            Assert.NotNull(record);
            Assert.True(record
                .WriteData(SceneStorage.StreamName, captured.Bytes, StreamEncoding.Text).IsOk);
        }

        manager.Reload(loop);

        PrefabPayloads payloads = new PrefabPayloads(manager);
        using Scene scene = new Scene("level");
        _ = scene.AddSystem<AmmoManager>();
        IStream? payload2 = payloads.Open(loop);
        Assert.NotNull(payload2);
        try
        {
            Assert.Equal(1, payloads.Depth);
            Assert.Null(payloads.Open(loop));

            EntityHandle root = PrefabSpawn.Spawn(scene, payload2, loop, EntityHandle.Invalid,
                null, payloads.Resolver);
            Assert.True(root.IsAssigned);
            Assert.Equal("Shell", scene.GetEntityName(root));
            Assert.Equal(1, scene.PrefabInstanceCount);
            Assert.Equal(0u, scene.GetChildCount(root));
        }
        finally
        {
            (payload2 as IDisposable)?.Dispose();
        }

        Assert.Equal(0, payloads.Depth);
        IStream? again = payloads.Open(loop);
        Assert.NotNull(again);
        (again as IDisposable)?.Dispose();
    }

    /// Distinct prefabs open together past the depth limit: the one beyond it is refused.
    [Fact]
    public void AChainDeeperThanTheLimitIsRefused()
    {
        using PrefabDatabaseFixture fixture =
            new PrefabDatabaseFixture("scratch_prefab_resource_depth");
        using ResourceManager manager = new ResourceManager(fixture.Database);
        manager.AddFactory(new PrefabFactory());
        PrefabPayloads payloads = new PrefabPayloads(manager);

        List<IStream> open = [];
        try
        {
            for (int i = 0; i < PrefabPayloads.MaxDepth; i++)
            {
                IStream? stream = payloads.Open(fixture.StoreTurret($"link{i}", i));
                Assert.NotNull(stream);
                open.Add(stream);
            }

            Guid beyond = fixture.StoreTurret("beyond", 1);
            Assert.Null(payloads.Open(beyond));
            Assert.Null(payloads.Open(Guid.NewGuid()));

            IStream last = open[^1];
            open.RemoveAt(open.Count - 1);
            (last as IDisposable)?.Dispose();

            IStream? inside = payloads.Open(beyond);
            Assert.NotNull(inside);
            open.Add(inside);
        }
        finally
        {
            foreach (IStream stream in open)
            {
                (stream as IDisposable)?.Dispose();
            }
        }
    }
}
