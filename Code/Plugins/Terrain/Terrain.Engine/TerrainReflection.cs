using Diligent.Core.Reflection;

namespace Terrain;

/// The generated catalog of this part's reflected types: the vegetation layers, which the
/// Beef marked [Reflect(.All)] for its inspector to walk.
///
/// NEW, no Beef counterpart: one [ReflectCatalog] class per project is the whole mechanism
/// here, and it is what lets a plugin contribute its types to the surface the agent tools read
/// and keeps them through the player's trimmer. Every engine module carries one.
[ReflectCatalog]
public static partial class TerrainReflection
{
}
