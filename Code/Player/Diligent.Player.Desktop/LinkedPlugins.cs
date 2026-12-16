using System.Runtime.CompilerServices;

namespace Diligent.Player.Desktop;

/// The plugins this host links, named so their assemblies actually load.
///
/// WHY NAMING THEM IS THE WHOLE POINT. A plugin part registers itself with PluginRegistry from a
/// module initializer, which runs when its assembly loads, and .NET loads an assembly only when
/// something USES a type in it. A project reference alone leaves every part unregistered, and a
/// project enabling the plugin is told it "is not in this build": measured exactly that way, with
/// the references in place. The Beef linked its parts into the binary, so its lists live in each
/// host's BeefProj.toml and nothing else was needed; here the list has to be code.
///
/// The stock player links the Engine parts and Imgui's. An exported game's player links only those
/// its project enables, named by the Program its export generates (PlayerProject.ProgramText).
internal static class LinkedPlugins
{
    /// Runs every linked part's module initializer. Idempotent: a loaded assembly stays loaded,
    /// and PluginRegistry refuses a part it already holds.
    internal static void Link()
    {
        RuntimeHelpers.RunClassConstructor(typeof(Imgui.ImguiEnginePart).TypeHandle);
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
