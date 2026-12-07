using Diligent.Core.Reflection;

namespace Diligent.Scenes;

/// The generated catalog of this module's reflected types.
///
/// EntityRef is the one so far: an inspector renders an entity picker for a field of that type and
/// prefab instancing finds the fields to remap by it, and under NativeAOT neither can read the type
/// from the runtime. One catalog class per project is the whole mechanism; a host registers this
/// alongside every other module's.
[ReflectCatalog]
public static partial class SceneReflection
{
}
