using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.VFS;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Heightfield.Resource.Tests;

/// A scratch mount, a content database over it, and the heightfield factory: the real cook
/// and bind path rather than a stand in for it.
public sealed class HeightfieldFixture : IDisposable
{
    /// The type name an instance stores. Spelled out, because that string IS the format: a
    /// reader resolves the primary by hashing it.
    public const string TypeName = "Diligent.Heightfield.Resource.HeightfieldSource";

    private readonly string m_root;

    public HeightfieldFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so a test states exactly which types
        // it expects to resolve.
        HeightfieldResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
    }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public ContentDatabase Database { get; }

    public HeightfieldFactory Heightfields { get; } = new HeightfieldFactory();

    /// A 65 grid over a 64 by 64 world with a Y range of zero to ten, ramping along +X.
    public static Heightfield MakeRampX()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                field.SetSample(x, z, (ushort)((x / 64.0f * 65535.0f) + 0.5f));
            }
        }

        return field;
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);

    /// Cooks a grid: the metadata as the primary, the samples as the sidecar stream.
    public Guid Author(string name, Heightfield field)
    {
        HeightfieldSource source = new HeightfieldSource();
        HeightfieldSource.FromHeightfield(field, source);

        Instance? instance = Database.RootGroup.CreateInstance(name, TypeName);
        Xunit.Assert.NotNull(instance);
        _ = instance.WriteObject(source);
        _ = instance.WriteData(HeightfieldSource.HeightStream,
            HeightfieldSource.HeightBlob(field));

        // Both streams, always: the loader refuses a grid whose plane does not match.
        _ = instance.WriteData(HeightfieldSource.HoleStream,
            HeightfieldSource.HoleBlob(field));
        return instance.Id;
    }
}
