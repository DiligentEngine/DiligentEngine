using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Heightfield.Resource;
using Diligent.Resource;
using Diligent.VFS;
using static Diligent.Core.IO.FileSystem;

namespace Terrain.Tests;

/// A scratch mount, a content database over it, and the terrain, splat and heightfield
/// factories: the real cook and bind path, since the point of the terrain factory is the
/// resolution of its sub resources through the same manager.
///
/// DISPOSABLE where the Beef had a destructor, and each case takes its own folder, since xunit
/// runs classes in parallel.
public sealed class TerrainFixture : IDisposable
{
    /// The type names an instance stores. Spelled out, because those strings ARE the format.
    public const string TerrainTypeName = "Terrain.TerrainSource";
    public const string SplatTypeName = "Terrain.SplatWeightsSource";
    public const string HeightfieldTypeName = "Diligent.Heightfield.Resource.HeightfieldSource";

    private readonly string m_root;

    public TerrainFixture(string root)
    {
        m_root = root;
        _ = RemoveDirectoryRecursive(m_root);
        _ = CreateDirectory(m_root);

        // Its own registry rather than the global one, so a test states exactly which types
        // it expects to resolve.
        TerrainResources.RegisterAll(Serializables);
        HeightfieldResources.RegisterAll(Serializables);

        Mount = new NativeFileSystem(m_root);
        Factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        Database = new ContentDatabase(Mount, Factory, "asset", Serializables);
    }

    public NativeFileSystem Mount { get; }

    public SerializerFactory Factory { get; }

    public SerializableRegistry Serializables { get; } = new SerializableRegistry();

    public ContentDatabase Database { get; }

    public TerrainFactory Terrains { get; } = new TerrainFactory();

    public SplatWeightsFactory Splats { get; } = new SplatWeightsFactory();

    public HeightfieldFactory Heightfields { get; } = new HeightfieldFactory();

    /// A manager with all three factories registered. This fixture must outlive it.
    public ResourceManager CreateManager()
    {
        ResourceManager manager = new ResourceManager(Database);
        TerrainResources.AddFactories(manager, Terrains, Splats);
        HeightfieldResources.AddFactories(manager, Heightfields);
        return manager;
    }

    public Guid AuthorHeightfield(string name, Diligent.Heightfield.Heightfield field)
    {
        HeightfieldSource source = new HeightfieldSource();
        HeightfieldSource.FromHeightfield(field, source);

        Instance instance = Database.RootGroup.CreateInstance(name, HeightfieldTypeName)!;
        _ = instance.WriteObject(source);
        _ = instance.WriteData(HeightfieldSource.HeightStream,
            HeightfieldSource.HeightBlob(field));

        // Both streams, always: the loader refuses a grid whose plane does not match.
        _ = instance.WriteData(HeightfieldSource.HoleStream, HeightfieldSource.HoleBlob(field));
        return instance.Id;
    }

    public Guid AuthorSplatWeights(string name, SplatWeights weights)
    {
        SplatWeightsSource source = new SplatWeightsSource();
        SplatWeightsSource.FromWeights(weights, source);

        Instance instance = Database.RootGroup.CreateInstance(name, SplatTypeName)!;
        _ = instance.WriteObject(source);
        _ = instance.WriteData(SplatWeightsSource.WeightStream,
            SplatWeightsSource.WeightBlob(weights));
        _ = instance.WriteData(SplatWeightsSource.IndexStream,
            SplatWeightsSource.IndexBlob(weights));
        return instance.Id;
    }

    public Guid AuthorTerrain(string name, TerrainSource source)
    {
        Instance instance = Database.RootGroup.CreateInstance(name, TerrainTypeName)!;
        _ = instance.WriteObject(source);
        return instance.Id;
    }

    /// Writes a palette sidecar: the geometry header, then the texels.
    public void WritePalette(Guid terrainId, string stream, uint sliceSize, uint mipCount,
        uint sliceCount, ReadOnlySpan<byte> texels)
    {
        Instance instance = Database.GetInstance(terrainId)!;
        uint[] header = [sliceSize, mipCount, sliceCount];
        List<byte> payload = new List<byte>(sizeof(uint) * 3 + texels.Length);
        payload.AddRange(MemoryMarshal.AsBytes<uint>(header));
        payload.AddRange(texels);

        _ = instance.WriteData(stream, CollectionsMarshal.AsSpan(payload));
    }

    public void Dispose() => RemoveDirectoryRecursive(m_root);
}
