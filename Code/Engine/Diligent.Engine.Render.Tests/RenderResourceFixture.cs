using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Geometry;
using Diligent.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Render.Tests;

/// A scratch mount, a content database over it and a resource manager with the mesh factories
/// registered: the whole stack, so a reference is measured against the real resolve rather
/// than a stand in.
internal sealed class RenderResourceFixture : IDisposable
{
    private readonly string m_root;

    public RenderResourceFixture(string root)
    {
        GeometryResources.RegisterAll();

        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset");
        Manager = new ResourceManager(Database);

        Manager.AddFactory(StaticMeshes);
        Manager.AddFactory(SkinnedMeshes);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public StaticMeshFactory StaticMeshes { get; } = new StaticMeshFactory();

    public SkinnedMeshFactory SkinnedMeshes { get; } = new SkinnedMeshFactory();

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

    /// Rewrites an already cooked instance, for the reload path.
    public void Recook(Guid id, StaticMesh mesh)
    {
        StaticMeshSource source = new StaticMeshSource();
        StaticMeshSource.FromMesh(mesh, source);
        _ = Database.GetInstance(id)!.WriteObject(source);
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

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
