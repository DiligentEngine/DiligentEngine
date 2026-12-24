using System.Collections.Generic;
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
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches BehaviorProjectHost.Load, which reflects; see open question 6.")]
    public static BehaviorAssemblyHost? Load(string projectDirectory, ProjectSettings settings,
        HostRole role, out string fault)
    {
        List<string> parts = [];
        PartProjects(projectDirectory, settings, role, parts);
        return BehaviorProjectHost.Load(parts, BehaviorRegistry.Shared, out fault, out _);
    }

    /// The projects of the parts `role` takes, appended to `outParts`: what Load builds, for a
    /// host that builds them itself (the editor, off the frame). A package that does not read is
    /// logged and left out.
    public static void PartProjects(string projectDirectory, ProjectSettings settings,
        HostRole role, List<string> outParts)
    {
        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(projectDirectory, settings, packages, problems);
        foreach (string problem in problems)
        {
            GlobalLogger.Log(LogLevel.Warning, $"Project: {problem}");
        }

        ProjectPackages.PartProjects(packages, role, outParts);
    }
}
