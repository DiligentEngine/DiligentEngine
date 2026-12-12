using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Core.Tests;

/// A loaded prefab follows its record: a change the context is told of reloads it, and a deletion
/// evicts it, so a spawn never comes from what is no longer on disk.
public sealed class AuthoredResourceNotifyTests
{
    private const string PrefabType = "Diligent.Scenes.Resource.PrefabDocument";

    [Fact]
    public void AChangeTheContextIsToldOfReloadsTheLoadedPrefab()
    {
        using Bed bed = new Bed("scratch_notify_prefab_reload");
        Guid crate = bed.Store("crate", "Crate");
        Proxy<PrefabResource> proxy = bed.Resources.Bind<PrefabResource>(crate);
        Assert.Equal("Crate", RootName(proxy.Get));

        // The same record rewritten.
        Assert.Equal(crate, bed.Store("crate", "Barrel"));

        // Loaded: the file is not read again.
        Assert.Equal("Crate", RootName(proxy.Get));

        // No page edits it.
        Assert.Equal(0, bed.Context.NotifyAssetExternallyModified(crate));
        Assert.Equal(ResourceState.Ready, proxy.State);

        // The held handle reads the record again.
        Assert.Equal("Barrel", RootName(proxy.Get));

        // A record nothing has loaded: no handle is made for it.
        Guid lamp = bed.Store("lamp", "Lamp");
        _ = bed.Context.NotifyAssetExternallyModified(lamp);
        Assert.Null(bed.Resources.FindHandle(lamp));
    }

    [Fact]
    public void ADeletionTheContextIsToldOfEvictsTheLoadedPrefab()
    {
        using Bed bed = new Bed("scratch_notify_prefab_evict");
        Guid crate = bed.Store("crate", "Crate");
        Proxy<PrefabResource> proxy = bed.Resources.Bind<PrefabResource>(crate);
        Assert.NotNull(proxy.Get);

        // A deleted record of a type no factory here reads as authored is left to its cook.
        _ = bed.Context.NotifyAssetDeleted(crate, "crate",
            "Diligent.Scenes.Resource.SceneDocument");

        // Not a prefab's deletion: kept.
        Assert.Equal(ResourceState.Ready, proxy.State);

        Assert.True(bed.Database.DeleteInstance(crate).IsOk);
        _ = bed.Context.NotifyAssetDeleted(crate, "crate", PrefabType);

        // Evicted.
        Assert.Equal(ResourceState.Failed, proxy.State);

        // A held reference reads unbound.
        Assert.Null(proxy.Get);

        // Its handle kept for the record's return.
        Assert.NotNull(bed.Resources.FindHandle(crate));

        // Nothing on disk to bind it from.
        Assert.Null(bed.Resources.Bind<PrefabResource>(crate).Get);

        // The record comes back under its identity: told, the same handle revives.
        {
            using Scene template = new Scene("crate");
            _ = template.CreateEntity("Returned");
            Instance? instance =
                bed.Database.RootGroup.CreateInstanceWithId(crate, "crate", PrefabType);
            Assert.NotNull(instance);
            Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);
        }

        _ = bed.Context.NotifyAssetExternallyModified(crate);
        Assert.Equal(ResourceState.Ready, proxy.State);
        Assert.Equal("Returned", RootName(proxy.Get));
    }

    /// The name of the root the loaded prefab spawns, read from its payload alone.
    private static string RootName(PrefabResource? prefab)
    {
        Assert.NotNull(prefab);
        using Scene scene = new Scene("level");
        IStream payload = prefab.OpenPayload();
        EntityHandle root = PrefabSpawn.Spawn(scene, payload, prefab.Id);
        (payload as IDisposable)?.Dispose();
        Assert.True(root.IsAssigned);
        return scene.GetEntityName(root);
    }

    /// A source database in a scratch directory, a manager over it with the prefab factory, and a
    /// context whose resources it is.
    private sealed class Bed : IDisposable
    {
        public Bed(string name)
        {
            SceneResources.RegisterAll();
            Dir = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            _ = FileSystem.CreateDirectory(Dir);
            Mount = new NativeFileSystem(Dir);
            Factory = XmlSerializerFactory();
            Database = new ContentDatabase(Mount, Factory, "xasset");
            Resources = new ResourceManager(Database);
            Resources.AddFactory(new PrefabFactory());
            Context.Resources = Resources;
        }

        public string Dir { get; }

        public NativeFileSystem Mount { get; }

        public SerializerFactory Factory { get; }

        public ContentDatabase Database { get; }

        public ResourceManager Resources { get; }

        public EditorContext Context { get; } = new EditorContext();

        /// Stores (or rewrites) the prefab `name`: one entity named `root`.
        public Guid Store(string name, string root)
        {
            using Scene template = new Scene(name);
            _ = template.CreateEntity(root);
            Instance? instance = Database.RootGroup.CreateInstance(name, PrefabType);
            Assert.NotNull(instance);
            Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);
            return instance.Id;
        }

        public void Dispose()
        {
            Context.Resources = null;

            // The manager first: its products before the database they were read from.
            Resources.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }
}
