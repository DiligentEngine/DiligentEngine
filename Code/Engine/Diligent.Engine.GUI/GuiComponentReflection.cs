using Diligent.Core.Reflection;

namespace Diligent.Engine.GUI;

/// The generated catalog of this module's reflected types: the three components that put a GUI
/// in a scene, a canvas, a world panel and a billboard, which an agent writing a scene asks the
/// shape of and an inspector lays out.
///
/// ADDED WITH THE COMPOSITION, and the gap it closes is why the generator now reports a
/// reflected type with no catalog: these three carried [Reflect] into a project that declared no
/// catalog, so the attribute did nothing and nothing described them. One catalog class per
/// project is the whole mechanism; the engine composition registers this with every other
/// module's.
[ReflectCatalog]
public static partial class GuiComponentReflection
{
}
