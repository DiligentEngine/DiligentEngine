using Diligent.Core.Reflection;

namespace Navigation;

/// The generated catalog of this module's reflected types: the scene's navigation settings, and
/// the states an agent reports.
///
/// One [ReflectCatalog] class per project is the whole mechanism, and the domain above hands this
/// to whatever host loaded the plugin (decision 37).
[ReflectCatalog]
public static partial class NavigationReflection
{
}
