using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Resource;

namespace Terrain;

/// Builds cooked splat weights, the metadata plus its two rasters, into a runtime raster.
///
/// PURELY CPU, so the whole build runs on a worker.
public sealed class SplatWeightsFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SplatWeights>();

    public Type CookedType => typeof(SplatWeightsSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// A short read leaves the blob EMPTY, which the build then refuses: half a raster paints
    /// the terrain with whatever the truncation happened to leave.
    internal static byte[] ReadBlob(Instance instance, string stream)
    {
        IStream? handle = instance.ReadData(stream);
        if (handle == null)
        {
            return [];
        }

        try
        {
            long size = handle.Size();
            if (size <= 0)
            {
                return [];
            }

            byte[] blob = new byte[size];
            return (handle.Read(blob) == (int)size) ? blob : [];
        }
        finally
        {
            (handle as IDisposable)?.Dispose();
        }
    }

    private static SplatWeights? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a splat raster, rather than one
        // that failed to read: the cast is the whole check, as the heightfield's factory has
        // it.
        if (instance.ReadObject() is not SplatWeightsSource source)
        {
            return null;
        }

        byte[] weights = ReadBlob(instance, SplatWeightsSource.WeightStream);
        byte[] indices = ReadBlob(instance, SplatWeightsSource.IndexStream);
        return source.Build(indices, weights);
    }
}
