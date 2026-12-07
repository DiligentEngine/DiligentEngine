using System;
using Diligent.Content;
using Diligent.Resource;

namespace Diligent.Physics.Resource;

/// Builds a cooked surface into what a rigid body binds. Three numbers, so purely CPU.
public sealed class PhysicalMaterialFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PhysicalMaterial>();

    public Type CookedType => typeof(PhysicalMaterialSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFrom(instance);

    public object? DecodeStage(Instance instance) => BuildFrom(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// The Beef deleted the record it read, on both paths; here it is the collector's, so a
    /// mismatched type is simply not ours and answers null.
    private static PhysicalMaterial? BuildFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (instance.ReadObject() is not PhysicalMaterialSource source)
        {
            return null;
        }

        return new PhysicalMaterial
        {
            Friction = source.Friction,
            Restitution = source.Restitution,
            Density = source.Density,
        };
    }
}
