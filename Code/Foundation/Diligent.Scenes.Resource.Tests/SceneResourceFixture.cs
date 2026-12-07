using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Scenes.Resource.Tests;

/// A scratch mount, a database and a resource manager over it.
///
/// The Beef's resolve tests built their manager as `scope ResourceManager(null)`, saying that the
/// pass only hands the manager through so a database is not needed to see it arrive. The C#
/// manager REFUSES a null database, since every other path through it reads one and a null there
/// would be a fault discovered later rather than at construction. So the tests that want nothing
/// of the database still have to bring one, and this is the smallest honest one: a directory with
/// nothing in it.
public sealed class SceneResourceFixture : System.IDisposable
{
    private readonly string m_root;

    public SceneResourceFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        Mount = new NativeFileSystem(m_root);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "asset");
        Manager = new ResourceManager(Database);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    public ResourceManager Manager { get; }

    public void Dispose()
    {
        Manager.Dispose();
        _ = RemoveDirectoryRecursive(m_root);
    }
}
