using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.DefaultApp.Tests;

/// A database with nothing in it, and a resource manager over it.
///
/// The Beef's cases built their manager as `scope ResourceManager(null)`: what they measure is the
/// set of FACTORIES on it, so a database was beside the point. The C# manager refuses a null
/// database, since every other path through it reads one, so the cases that want nothing of the
/// database still bring the smallest honest one: a directory with nothing in it.
public sealed class EmptyProject : IDisposable
{
    private readonly string m_root;

    public EmptyProject(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);
        NativeFileSystem mount = new NativeFileSystem(m_root);
        SerializerFactory serializers =
            (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(mount, serializers, "asset");
        Resources = new ResourceManager(Database);
    }

    public ContentDatabase Database { get; }

    public ResourceManager Resources { get; }

    public void Dispose()
    {
        Resources.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
