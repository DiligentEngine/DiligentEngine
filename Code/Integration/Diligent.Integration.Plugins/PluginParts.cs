using System.Runtime.CompilerServices;
using Dialogue;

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

    /// Every part of the dialogue plugin registered, as an editor links them. Once a process.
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
    }

    private static void Run(System.Type inAssembly) =>
        RuntimeHelpers.RunModuleConstructor(inAssembly.Module.ModuleHandle);
}
