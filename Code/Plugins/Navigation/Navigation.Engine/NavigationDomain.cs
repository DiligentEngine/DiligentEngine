using Diligent.Engine.Domain;
using Diligent.Resource;

namespace Navigation;

/// The navigation domain the plugin adds to the engine composition: the resource library it
/// brings (the zone's factory) and the catalog describing its authored types. Its scene managers
/// come through the plugin's scene contributions. Built on first use, so no static initialisation
/// order matters.
///
/// THE CATALOG RIDES ON THE DOMAIN so that a plugin's types are described in whatever host
/// loaded it: a host cannot name a plugin's catalog, having been built before the plugin.
public static class NavigationDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule("navigation", null,
        [NavigationResources.Module], NavigationReflection.RegisterAll);
}
