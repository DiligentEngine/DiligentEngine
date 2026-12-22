using System.Runtime.CompilerServices;
using AudioMiniaudio;
using Dialogue;
using Diligent.Audio.Pipeline;
using Diligent.Editor.Audio;
using Diligent.Engine.Audio;

namespace Diligent.Integration.Plugins;

/// The linked plugin parts brought into the registry.
///
/// A BEEF PART REGISTERED ON LINK: its static initializer ran because the executable held the
/// code. A C# part registers from a `[ModuleInitializer]`, which the runtime runs before the
/// first use of anything in that assembly, so an assembly nothing in the suite touches has not
/// registered yet when a case reads `PluginRegistry.Parts`. This asks for each part's module
/// constructor by name, which is idempotent and is the moment a part nothing references would
/// otherwise never have.
internal static class PluginParts
{
    private static bool s_linked;

    private static bool s_samplesLinked;

    /// Every part of the dialogue plugin registered, as an editor links them, and those of audio
    /// and its miniaudio backend, which dialogue depends on. Once a process.
    public static void Link()
    {
        if (s_linked)
        {
            return;
        }

        s_linked = true;
        Run(typeof(DialogueEnginePart));
        Run(typeof(DialoguePipelinePart));
        Run(typeof(DialogueToolingPart));
        Run(typeof(DialogueEditorPart));
        Run(typeof(AudioEnginePart));
        Run(typeof(AudioMiniaudioEnginePart));
        Run(typeof(AudioPipelinePart));
        Run(typeof(AudioEditorPart));
    }

    /// The Engine and Pipeline parts of every plugin the sample games enable, what a headless
    /// tool takes of them, so a scene's components of each are read by their own code. Once a
    /// process.
    public static void LinkSampleParts()
    {
        if (s_samplesLinked)
        {
            return;
        }

        s_samplesLinked = true;
        Run(typeof(AudioEnginePart));
        Run(typeof(AudioPipelinePart));
        Run(typeof(AudioMiniaudioEnginePart));
        Run(typeof(Navigation.NavigationEnginePart));
        Run(typeof(Navigation.NavigationPipelinePart));
        Run(typeof(Particles.ParticlesEnginePart));
        Run(typeof(Particles.ParticlesPipelinePart));
        Run(typeof(Diligent.Engine.Physics.PhysicsEnginePart));
        Run(typeof(Diligent.Physics.Pipeline.PhysicsPipelinePart));
        Run(typeof(PhysicsJolt.PhysicsJoltEnginePart));
        Run(typeof(Terrain.TerrainEnginePart));
        Run(typeof(Terrain.TerrainPipelinePart));
    }

    private static void Run(System.Type inAssembly) =>
        RuntimeHelpers.RunModuleConstructor(inAssembly.Module.ModuleHandle);
}
