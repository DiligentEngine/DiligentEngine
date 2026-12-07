using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Scenes.Resource.Tests;

/// A scratch content database holding prefabs, and a resource manager over it that loads
/// them, for spawning by id.
public sealed class PrefabDatabaseFixture : IDisposable
{
    public const string PrefabTypeName = "Diligent.Scenes.Resource.PrefabDocument";

    private readonly string m_root;

    public PrefabDatabaseFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        SceneResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
        Resources = new ResourceManager(Database);
        Resources.AddFactory(Prefabs);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public PrefabFactory Prefabs { get; } = new PrefabFactory();

    /// Over Database, with Prefabs: what a spawn loads its prefabs through.
    public ResourceManager Resources { get; }

    public void Dispose()
    {
        // The manager first: its products before the database they were read from.
        Resources.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }

    /// Stores a prefab: a root named Turret with an Ammo component and one child.
    public Guid StoreTurret(string name, int rounds)
    {
        using Scene template = new Scene(name);
        AmmoManager ammo = template.AddSystem<AmmoManager>();
        EntityHandle root = template.CreateEntity("Turret");
        ammo.Add(root).Rounds = rounds;
        EntityHandle barrel = template.CreateEntity("Barrel");
        template.SetParent(barrel, root);

        Instance? instance = Database.RootGroup.CreateInstance(name, PrefabTypeName);
        Xunit.Assert.NotNull(instance);
        Xunit.Assert.True(SceneStorage.SavePrefab(template, instance).IsOk, "the prefab stored");
        return instance.Id;
    }
}
