using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Scenes.Resource.Integration.Tests;

/// A scratch directory, a content database over it, and the scene document types
/// registered. The real stack: SceneStorage is measured against a database that writes
/// files, because the two entry points exist to cross that boundary.
public sealed class SceneContentFixture : IDisposable
{
    /// The type names an instance stores. Spelled out, because that string is the format:
    /// a reader resolves the primary by hashing it.
    public const string SceneTypeName = "Diligent.Scenes.Resource.SceneDocument";
    public const string PrefabTypeName = "Diligent.Scenes.Resource.PrefabDocument";

    private readonly string m_root;

    public SceneContentFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so a test states exactly the types
        // it expects to resolve and nothing another test registered leaks in.
        SceneResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; private set; }

    public void Dispose() => RemoveDirectoryRecursive(m_root);

    /// Reopens the database over the same files, which is what a later session does. A
    /// round trip that never reopens proves only that the in memory object survived.
    public ContentDatabase Reopen()
    {
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
        return Database;
    }
}
