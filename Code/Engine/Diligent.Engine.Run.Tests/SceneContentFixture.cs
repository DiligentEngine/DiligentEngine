using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Scenes.Resource;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Run.Tests;

/// A scratch directory, a content database over it, and the scene document types registered: what
/// the load orchestration needs on the other side of the content boundary, since loading a scene is
/// exactly a trip across it.
public sealed class SceneContentFixture : IDisposable
{
    public const string SceneTypeName = "Diligent.Scenes.Resource.SceneDocument";

    private readonly string m_root;

    public SceneContentFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so what resolves here is only what this
        // fixture asked for.
        SceneResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
