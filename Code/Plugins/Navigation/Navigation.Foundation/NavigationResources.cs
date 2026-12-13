using System;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Navigation;

/// Registration for the navigation resource types.
///
/// WHEN the serializable table is populated, and which factories a host wants, stay the
/// application's business, as everywhere else. Without the registration an instance writes
/// its primary fine and reads it back as null, which looks like a missing asset rather
/// than a missing call. Listed rather than generated: the plugin's parts share one namespace,
/// and a generated registry would reach the other parts' types.
public static class NavigationResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions
    /// the engine composition creates from, built on first use so no static
    /// initialisation order matters. The factories belong here, with the resources they
    /// produce, not with an engine subsystem and not with an executable.
    public static ResourceModule Module => s_module ??= new ResourceModule("navigation",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<NavigationZoneResource, NavigationZoneSource,
                NavigationZoneFactory>(),
        ]);

    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(NavigationZoneSource.StableTypeId, () => new NavigationZoneSource());
    }

    /// The manager does not take ownership, so the caller keeps the factory alive for as long
    /// as it keeps the manager.
    public static void AddFactories(ResourceManager manager, NavigationZoneFactory zones)
    {
        ArgumentNullException.ThrowIfNull(manager);

        manager.AddFactory(zones);
    }
}
