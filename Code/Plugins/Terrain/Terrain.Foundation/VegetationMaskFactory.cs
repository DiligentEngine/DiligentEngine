using System;
using Diligent.Content;
using Diligent.Resource;

namespace Terrain;

/// Builds a cooked mask, the metadata plus its density sidecar, into a runtime mask.
///
/// PURELY CPU, so the whole build runs on a worker.
public sealed class VegetationMaskFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<VegetationMask>();

    public Type CookedType => typeof(VegetationMaskSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static VegetationMask? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not VegetationMaskSource source)
        {
            return null;
        }

        // A short read leaves the blob EMPTY, which the build then refuses: half a raster
        // grows whatever the truncation happened to leave.
        byte[] densities = SplatWeightsFactory.ReadBlob(instance,
            VegetationMaskSource.DensityStream);
        return source.Build(densities);
    }
}
