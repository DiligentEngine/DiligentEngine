using Diligent.Core.Reflection;

namespace Particles;

/// The generated catalog of this plugin's reflected types: the effect, its systems, the emitter
/// and its shape, the curves and ranges an inspector edits, and the modes a row offers by name.
///
/// NEW, no Beef counterpart, where the [Reflect] attributes on those types are the Beef's own.
/// One [ReflectCatalog] class per project is the whole mechanism here, and it is what puts a
/// plugin's types on the surface the agent tools read and keeps them through the player's
/// trimmer; every engine module carries one.
[ReflectCatalog]
public static partial class ParticlesReflection
{
}
