using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Resource;

namespace Diligent.Heightfield.Resource;

/// Builds a cooked heightfield, its metadata plus its sample stream, into a runtime grid.
///
/// PURELY CPU: the terrain renderer owns the height texture and caches it per resource, so
/// nothing here touches a device and the whole build runs on a worker.
public sealed class HeightfieldFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Heightfield>();

    public Type CookedType => typeof(HeightfieldSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    /// Nothing is left to do on the main thread, since the decode already produced the
    /// finished grid.
    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static Heightfield? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a heightfield, rather than a
        // heightfield that failed to read. The Beef deleted what it had read on both paths;
        // here the cast is the whole check.
        if (instance.ReadObject() is not HeightfieldSource source)
        {
            return null;
        }

        byte[] heights = ReadStream(instance, HeightfieldSource.HeightStream);
        byte[] holes = ReadStream(instance, HeightfieldSource.HoleStream);
        return source.Build(heights, holes);
    }

    /// One sidecar stream. An absent or short stream leaves the blob EMPTY, which the
    /// source's build then refuses: a partial grid is worse than no grid, because it looks
    /// like terrain.
    private static byte[] ReadStream(Instance instance, string name)
    {
        IStream? stream = instance.ReadData(name);
        if (stream == null)
        {
            return [];
        }

        try
        {
            long size = stream.Size();
            if (size <= 0)
            {
                return [];
            }

            byte[] blob = new byte[size];
            return (stream.Read(blob) == (int)size) ? blob : [];
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
