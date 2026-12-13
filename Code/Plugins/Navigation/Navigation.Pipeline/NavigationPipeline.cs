using Diligent.Core.Serialization;

namespace Navigation;

/// Registration for the navigation authoring types. Listed rather than generated: the plugin's
/// parts share one namespace, and a generated registry would reach the other parts' types.
public static class NavigationPipeline
{
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(NavigationZoneAsset.StableTypeId, () => new NavigationZoneAsset());
    }
}
