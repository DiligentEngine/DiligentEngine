using System.Collections.Generic;
using Diligent.Behavior.Pipeline;
using Diligent.Core.Logging;
using Diligent.Runtime;

namespace Diligent.Editor.Project;

/// Where an export's player comes from when it is published for the export rather than copied:
/// what ExportDriver asks for a platform PlayerProject publishes. The editor, the MCP host and the
/// command-line export pass PublishedPlayer; a test passes one that writes a stand-in.
public interface IPlayerPublisher
{
    /// The player for `preset`, named `playerName` (no extension), into `outDirectory`, which the
    /// export emptied: everything the dist needs beside its content. False with why in `refusal`.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A player's publish describes the game's own assemblies.")]
    bool Publish(EditorProject project, ExportPreset preset, string dataRoot, string playerName,
        string outDirectory, out string refusal);
}

/// The player published for the export: PlayerProject's generated project, the game's behaviour
/// classes described as the cook describes them, published by dotnet for the preset's platform.
/// On the desktop a Debug preset publishes framework-dependent, any other a Release NativeAOT
/// player; the web player is always a Release browser build, and the Android player a Release
/// NativeAOT library, built with the NDK ExportAndroid.FindNdk finds.
public sealed class PublishedPlayer : IPlayerPublisher
{
    /// How long a publish may take: a first NativeAOT publish compiles the whole engine.
    public const int TimeoutSeconds = 1200;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Describes the game's own assemblies to name its behaviour classes.")]
    public bool Publish(EditorProject project, ExportPreset preset, string dataRoot,
        string playerName, string outDirectory, out string refusal)
    {
        System.ArgumentNullException.ThrowIfNull(project);
        System.ArgumentNullException.ThrowIfNull(preset);
        refusal = string.Empty;
        if (!EngineCheckout.Find(dataRoot, out string checkout))
        {
            refusal = "a published player is built from an engine checkout, and this editor is in none";
            return false;
        }

        List<PlayerBehaviorClass> classes = [];
        if (!GameClasses(project, classes, out refusal))
        {
            return false;
        }

        if (PlayerProject.Generate(project.Directory, project.Settings, checkout, preset.Platform,
            playerName, classes, out string projectFile, out string error).IsError)
        {
            refusal = $"the player could not be generated: {error}";
            return false;
        }

        // The web and Android players are compiled ahead of time whatever the preset (neither
        // platform runs a JIT for them), so they publish as Release, the build every run there has
        // been checked with.
        bool android = preset.Platform == PlayerProject.AndroidPlatform;
        string configuration = ((preset.EffectiveConfig == "Debug")
            && (preset.Platform != PlayerProject.WebPlatform) && !android) ? "Debug" : "Release";

        // The Android player's build reads the NDK from ANDROID_NDK_HOME (its build files), which
        // names the one found, the newest under the SDK when the variable named none.
        if (android)
        {
            if (!ExportAndroid.FindNdk(System.Environment.GetEnvironmentVariable("ANDROID_HOME")
                ?? string.Empty, out string ndk))
            {
                refusal = "an Android player is built with the Android NDK, and there is none";
                return false;
            }

            System.Environment.SetEnvironmentVariable(ExportAndroid.NdkVariable, ndk);
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Export: publishing the player ({configuration}, {PlayerProject.RuntimeIdentifier(preset.Platform)})");
        BehaviorBuildResult published = BehaviorProjectBuilder.Publish(projectFile, configuration,
            PlayerProject.RuntimeIdentifier(preset.Platform), outDirectory, TimeoutSeconds);
        if (!published.Succeeded)
        {
            foreach (BehaviorBuildDiagnostic diagnostic in published.Diagnostics)
            {
                GlobalLogger.Log((diagnostic.Severity == BehaviorBuildSeverity.Error)
                    ? LogLevel.Error
                    : LogLevel.Warning, $"Export: {diagnostic}");
            }

            refusal = $"the player did not build ({published.Diagnostics.Count} diagnostic(s), see the log)";
            return false;
        }

        return true;
    }

    /// The behaviour classes of the project's own Engine parts, the game's among them, as the cook
    /// describes them. A part that does not build refuses the export, with its errors logged.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Describes the game's own assemblies to name its behaviour classes.")]
    private static bool GameClasses(EditorProject project, List<PlayerBehaviorClass> outClasses,
        out string refusal)
    {
        refusal = string.Empty;
        List<string> parts = [];
        ProjectCode.PartProjects(project.Directory, project.Settings, HostRole.Player, parts);
        foreach (string part in parts)
        {
            BehaviorAssemblyDescription description = BehaviorProjectCache.Describe(part);
            if (description.Fault.Length != 0)
            {
                refusal = $"'{System.IO.Path.GetFileName(part)}': {description.Fault}";
                return false;
            }

            foreach (BehaviorClassDescription described in description.Classes)
            {
                if (!described.IsFaulted)
                {
                    outClasses.Add(new PlayerBehaviorClass(described.ClassName, described.FullName));
                }
            }
        }

        return true;
    }
}
