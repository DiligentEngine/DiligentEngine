using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Heightfield.Resource;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Terrain.Tests;

/// A scratch database for the terrain cook, with the shared grid it references.
///
/// DISPOSABLE where the Beef had a destructor, and each case takes its own folder, since xunit
/// runs classes in parallel.
public sealed class TerrainFixture : IDisposable
{
    private readonly string m_root;
    private readonly string m_sourceRoot;

    public TerrainFixture(string name)
    {
        m_root = name;
        m_sourceRoot = name + "_src";
        foreach (string root in new[] { m_root, m_sourceRoot })
        {
            _ = RemoveDirectoryRecursive(root);
            _ = CreateDirectory(root);
        }

        TerrainPipeline.RegisterAll();
        TerrainResources.RegisterAll();
        HeightfieldResources.RegisterAll();

        Mount = new NativeFileSystem(m_root);
        SourceMount = new NativeFileSystem(m_sourceRoot);
        Serializers = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Serializers, "rasset");
    }

    public NativeFileSystem Mount { get; }

    public NativeFileSystem SourceMount { get; }

    public SerializerFactory Serializers { get; }

    public ContentDatabase Database { get; }

    /// Whether a palette sidecar stream is present on the instance.
    public static bool HasStream(Instance instance, string name)
    {
        ArgumentNullException.ThrowIfNull(instance);

        IStream? stream = instance.ReadData(name);
        if (stream == null)
        {
            return false;
        }

        (stream as IDisposable)?.Dispose();
        return true;
    }

    /// Reads a palette sidecar's header and texels.
    public static void ReadPalette(Instance instance, string name, List<byte> outTexels,
        out uint outSliceSize, out uint outMipCount, out uint outSliceCount)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outTexels);

        outSliceSize = 0;
        outMipCount = 0;
        outSliceCount = 0;

        IStream? stream = instance.ReadData(name);
        Assert.NotNull(stream);

        try
        {
            uint[] header = new uint[3];
            const int HeaderBytes = sizeof(uint) * 3;
            Assert.Equal(HeaderBytes, stream.Read(MemoryMarshal.AsBytes<uint>(header)));
            outSliceSize = header[0];
            outMipCount = header[1];
            outSliceCount = header[2];

            int bytes = TerrainPaletteData.SliceBytes(header[0], header[1]) * (int)header[2];
            byte[] texels = new byte[bytes];
            Assert.Equal(bytes, stream.Read(texels));
            outTexels.Clear();
            outTexels.AddRange(texels);
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// A cooked heightfield for the terrain to reference.
    public Guid AddHeightfield(string name = "hf")
    {
        Instance? instance = Database.RootGroup.CreateInstance(name,
            "Diligent.Heightfield.Resource.HeightfieldSource");
        Assert.NotNull(instance);

        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(65,
            new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        HeightfieldSource record = new HeightfieldSource();
        HeightfieldSource.FromHeightfield(grid, record);
        Assert.True(instance.WriteObject(record).IsOk);
        Assert.True(instance.WriteData(HeightfieldSource.HeightStream,
            HeightfieldSource.HeightBlob(grid)).IsOk);

        // Both streams, always: the loader refuses a grid whose plane does not match.
        Assert.True(instance.WriteData(HeightfieldSource.HoleStream,
            HeightfieldSource.HoleBlob(grid)).IsOk);
        return instance.Id;
    }

    public Instance AddTerrainProduct(string name = "terrain")
    {
        Instance? instance = Database.RootGroup.CreateInstance(name, "Terrain.TerrainSource");
        Assert.NotNull(instance);
        return instance;
    }

    /// Cooks the asset into the instance.
    public void Cook(TerrainAsset asset, Instance output)
    {
        AssetBuildContext context = new AssetBuildContext
        {
            Sources = SourceMount,
            Output = output,
            Database = Database,
            SourceDatabase = Database,
        };

        Assert.True(new TerrainAssetBuilder().Build(asset, context).IsOk);
    }

    public void Dispose()
    {
        RemoveDirectoryRecursive(m_root);
        RemoveDirectoryRecursive(m_sourceRoot);
    }
}
