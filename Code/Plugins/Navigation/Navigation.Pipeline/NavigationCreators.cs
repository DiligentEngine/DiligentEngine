using System;
using Diligent.Content;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Navigation;

/// The navigation domain's New Asset creator: an empty zone, which Bake fills with its navmesh
/// sidecar later.
public static class NavigationCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(MakeZone());
    }

    /// File > New's navigation zone, added through the plugin's pipeline services: recorded
    /// against the plugin, and taken out again as it unloads.
    public static void AddCreators(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(MakeZone());
    }

    /// WRITTEN THROUGH THE STORAGE rather than with the creator's own helper: a zone's envelope
    /// and its (empty) navmesh sidecar are written together, so a zone created and then cooked
    /// before it is ever baked has the stream the builder's scan names.
    private static AssetCreator MakeZone() =>
        new AssetCreator("Navigation Zone", "", typeof(NavigationZoneAsset), context =>
        {
            Group? target = context.Target;
            if (target == null)
            {
                return null;
            }

            Instance? instance = target.CreateInstance(
                target.UniqueInstanceName(context.NameOr("NavZone")),
                typeof(NavigationZoneAsset).FullName ?? string.Empty);
            if (instance == null)
            {
                return null;
            }

            return NavigationZoneStorage.Write(instance, new NavigationZoneAsset()).IsError
                ? null
                : instance;
        });
}
