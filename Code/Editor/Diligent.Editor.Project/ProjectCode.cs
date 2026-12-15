using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Behavior;
using Diligent.Behavior.Pipeline;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Runtime;

namespace Diligent.Editor.Project;

/// A project's own code, as a host of one role loads it: the parts of the project's own plugin
/// packages (the game's among them) that the role takes, built and loaded into one collectible
/// context, each part registering as it loads and the behaviour classes registered with the shared
/// registry. The editor and the headless tools (the cook, the exporter, the MCP host) load it the
/// same way, before they enable the project's plugins, so the plugin host finds the project's own
/// parts beside the ones the host links.
public static class ProjectCode
{
    /// Loads the code `role` takes, answering its host, or null: with an empty `fault` when the
    /// project has no code of its own (the ordinary case), with why when it does not build or load.
    /// The caller keeps the host while the code is in use and unloads it after the plugins go.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor and tools only: a project's code is loaded at run time by design, "
            + "and this assembly is never linked into a trimmed or NativeAOT player.")]
    public static BehaviorAssemblyHost? Load(string projectDirectory, ProjectSettings settings,
        HostRole role, out string fault)
    {
        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(projectDirectory, settings, packages, problems);
        foreach (string problem in problems)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Project: {problem}");
        }

        List<string> parts = [];
        ProjectPackages.PartProjects(packages, role, parts);
        return BehaviorProjectHost.Load(parts, BehaviorRegistry.Shared, out fault, out _);
    }
}
