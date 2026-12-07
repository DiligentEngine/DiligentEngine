using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Geometry.Resource.Tests;

/// A scratch mount, a content database over it, and a resource manager with the mesh factories
/// registered. The whole stack, so nothing here is measured against a stand-in.
///
/// DISPOSABLE where the Beef had a destructor removing its scratch directory: file work does not
/// belong in a finalizer.
public sealed class MeshFixture : IDisposable
{
    private readonly string m_root;

    public MeshFixture(string root, TaskPool? tasks = null)
    {
        GeometryResources.RegisterAll();

        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset");
        Manager = new ResourceManager(Database, tasks);

        Manager.AddFactory(StaticMeshes);
        Manager.AddFactory(SkinnedMeshes);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public StaticMeshFactory StaticMeshes { get; } = new StaticMeshFactory();

    public SkinnedMeshFactory SkinnedMeshes { get; } = new SkinnedMeshFactory();

    public void Dispose() => RemoveDirectoryRecursive(m_root);

    /// Cooks a mesh into the database and returns its identity.
    public Guid CookStatic(string name, StaticMesh mesh)
    {
        Instance instance = Database.RootGroup.CreateInstance(name,
            "Diligent.Geometry.StaticMeshSource")!;
        StaticMeshSource source = new StaticMeshSource();
        StaticMeshSource.FromMesh(mesh, source);
        _ = instance.WriteObject(source);
        return instance.Id;
    }

    public Guid CookSkinned(string name, SkinnedMesh mesh)
    {
        Instance instance = Database.RootGroup.CreateInstance(name,
            "Diligent.Geometry.SkinnedMeshSource")!;
        SkinnedMeshSource source = new SkinnedMeshSource();
        SkinnedMeshSource.FromMesh(mesh, source);
        _ = instance.WriteObject(source);
        return instance.Id;
    }

    /// Writes a source object directly, for the cases that need a payload a cook would never
    /// produce.
    public Guid Store(string name, string typeName, ISerializable source)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, typeName)!;
        _ = instance.WriteObject(source);
        return instance.Id;
    }
}
