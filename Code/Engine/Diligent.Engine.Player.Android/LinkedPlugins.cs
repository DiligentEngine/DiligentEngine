using System.Runtime.CompilerServices;

namespace Diligent.Engine.Player.Android;

/// The plugins this host links, named so their assemblies actually load.
///
/// A plugin part registers itself with PluginRegistry from a module initializer, which runs when
/// its assembly loads, and .NET loads an assembly only when something USES a type in it, so a
/// project reference alone registers nothing. The Beef linked its parts into the binary through
/// the host's BeefProj.toml; here the list has to be code. A player links the Engine parts.
internal static class LinkedPlugins
{
    /// Runs every linked part's module initializer. Idempotent: a loaded assembly stays loaded,
    /// and PluginRegistry refuses a part it already holds.
    internal static void Link()
    {
        RuntimeHelpers.RunClassConstructor(typeof(Dialogue.DialogueEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(Particles.ParticlesEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(Terrain.TerrainEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(Navigation.NavigationEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(Diligent.Engine.Physics.PhysicsEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(PhysicsJolt.PhysicsJoltEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(Diligent.Engine.Audio.AudioEnginePart).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(AudioMiniaudio.AudioMiniaudioEnginePart).TypeHandle);
    }
}
