using System;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Terrain;

/// Registration for the vegetation resource types.
///
/// Without it an instance writes its references fine and reads them back as null, which looks
/// like a missing asset rather than a missing call.
public static class VegetationResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions
    /// the engine composition creates from, built on first use so no static
    /// initialisation order matters. The factories belong here, with the resources they
    /// produce, not with an engine subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("vegetation",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<VegetationMask, VegetationMaskSource,
                VegetationMaskFactory>(),
        ]);

    /// Registers the vegetation mask's cooked record into the global registry unless another
    /// is given, which is how a caller runs two tables with different registrations in one
    /// process. Named here, not generated: the plugin's parts share one namespace, so a
    /// namespace-wide registry would reach the other parts' types.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(VegetationMaskSource.StableTypeId,
            () => new VegetationMaskSource());
    }

    /// The manager does not take ownership, so the caller keeps the factory alive for as long
    /// as it keeps the manager.
    public static void AddFactories(ResourceManager manager, VegetationMaskFactory masks)
    {
        ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(masks);
    }
}
