using Diligent.Core.Reflection;

namespace Diligent.Scenes.Resource;

/// The generated catalog of this module's reflected types.
///
/// SceneRef is the one so far: an inspector renders a scene picker for a field of that type and a
/// pruned export follows it, and under NativeAOT neither can read the type from the runtime. One
/// catalog class per project is the whole mechanism; a host registers this alongside every other
/// module's.
[ReflectCatalog]
public static partial class SceneResourceReflection
{
}
