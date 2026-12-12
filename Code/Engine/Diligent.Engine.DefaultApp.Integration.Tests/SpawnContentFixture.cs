using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.DefaultApp.Integration.Tests;

/// A scratch directory, a content database that writes into it, the scene document types
/// registered, and a resource manager over the database that loads its prefabs.
///
/// The REAL stack on purpose. The resolver's whole job is to cross from a content database to a
/// live entity, so a fake database would test the half that was never in doubt.
public sealed class SpawnContentFixture : IDisposable
{
    /// The type name an instance stores. Spelled out, because that string IS the format: a reader
    /// resolves the primary by hashing it.
    public const string PrefabTypeName = "Diligent.Scenes.Resource.PrefabDocument";

    private readonly string m_root;

    public SpawnContentFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so this states exactly the types it expects
        // to resolve and nothing another suite registered leaks in.
        SerializableRegistry serializables = new SerializableRegistry();
        SceneResources.RegisterAll(serializables);

        NativeFileSystem mount = new NativeFileSystem(m_root);
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(mount, factory, "asset", serializables);
        Resources = new ResourceManager(Database);
        Resources.AddFactory(Prefabs);
    }

    public ContentDatabase Database { get; }

    public PrefabFactory Prefabs { get; } = new PrefabFactory();

    /// Over Database, with Prefabs: what a spawn loads its prefabs through.
    public ResourceManager Resources { get; }

    /// Builds a two entity prefab in this fixture's database and answers its guid.
    public Guid StorePrefab(string name, string rootName, string childName)
    {
        using Scene template = new Scene(name);
        EntityHandle root = template.CreateEntity(rootName);
        EntityHandle child = template.CreateEntity(childName);
        template.SetParent(child, root);

        Instance instance = Database.RootGroup.CreateInstance(name, PrefabTypeName)!;
        Assert.True(SceneStorage.SavePrefab(template, instance).IsOk, "the prefab stored");
        return instance.Id;
    }

    /// The manager first: its products before the database they were read from.
    public void Dispose()
    {
        Resources.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}

/// The spawn cases in one collection: each writes a scratch directory of its own, and they stand up
/// a DefaultApplication, whose startup touches process wide state.
[CollectionDefinition("DefaultAppSpawn", DisableParallelization = true)]
public sealed class DefaultAppSpawnCollection;
