using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Diligent.Core.Logging;

namespace Diligent.Behavior.Pipeline;

/// A whole project's behaviours: find its code, build it, and register its classes.
///
/// WHAT A HOST ACTUALLY WANTS. The pieces beneath this are deliberately separate (a build, a
/// describe that unloads, a load that keeps), and an editor opening a project wants all three in
/// the right order with one answer. Written here rather than in the editor so a headless host can
/// do the same: Tools.Mcp validating behavior_add, and play in editor, need the same classes.
public static class BehaviorProjectHost
{
    /// The game's code under `projectDirectory`: the Engine part of the game's own package, named
    /// by the solution at the project's root (`MyGame.slnx` names
    /// `Code/MyGame/MyGame.Engine/MyGame.Engine.csproj`), which is where a behaviour class with no
    /// project of its own is built. Empty when there is none, or when two solutions leave the
    /// choice open.
    public static string FindProject(string projectDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectDirectory);

        if (!Directory.Exists(projectDirectory))
        {
            return string.Empty;
        }

        string[] solutions = Directory.GetFiles(projectDirectory, "*.slnx",
            SearchOption.TopDirectoryOnly);
        if (solutions.Length != 1)
        {
            return string.Empty;
        }

        string game = Path.GetFileNameWithoutExtension(solutions[0]);
        string project = Path.Combine(projectDirectory, "Code", game, game + ".Engine",
            game + ".Engine.csproj");
        return File.Exists(project) ? project : string.Empty;
    }

    /// Builds the project's code and registers its behaviour classes, answering the host that owns
    /// them or null with a reason. `partProjects` are the projects of the project's own plugin
    /// parts the caller's role loads (ProjectPackages.PartProjects), the game's package among
    /// them: each is built, and all are loaded into one context, where each part registers as an
    /// official plugin's does. A project with no code at all is NOT a fault: most projects have
    /// none, and answering null with an empty fault says exactly that.
    [RequiresUnreferencedCode("Loads a project's own code and registers its behaviours.")]
    public static BehaviorAssemblyHost? Load(IReadOnlyList<string> partProjects,
        BehaviorRegistry registry, out string fault,
        out IReadOnlyList<BehaviorBuildDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(partProjects);
        ArgumentNullException.ThrowIfNull(registry);

        fault = string.Empty;
        diagnostics = [];
        if (partProjects.Count == 0)
        {
            return null;
        }

        // ONE BUILD FOR ALL THE PARTS: they share the engine they reference, and a build each
        // would check all of it again each time.
        BehaviorBuildResult build = BehaviorProjectBuilder.BuildAll(partProjects, "Debug");
        diagnostics = build.Diagnostics;
        return LoadBuilt(partProjects, build, registry, out fault);
    }

    /// Loads what a build of `partProjects` (BehaviorProjectBuilder.BuildAll) produced, as Load
    /// does once it has built: the half a host runs on its own thread when the build ran on
    /// another (the editor's, built off the frame). A build that failed answers null with why,
    /// its diagnostics logged at their source lines.
    [RequiresUnreferencedCode("Loads a project's own code and registers its behaviours.")]
    public static BehaviorAssemblyHost? LoadBuilt(IReadOnlyList<string> partProjects,
        BehaviorBuildResult build, BehaviorRegistry registry, out string fault)
    {
        ArgumentNullException.ThrowIfNull(partProjects);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(registry);

        fault = string.Empty;
        if (!build.Succeeded)
        {
            // EVERY DIAGNOSTIC AT ITS SOURCE LINE: an author whose game does not compile must read
            // why in the editor, not hunt for it.
            foreach (BehaviorBuildDiagnostic diagnostic in build.Diagnostics)
            {
                GlobalLogger.Log(
                    (diagnostic.Severity == BehaviorBuildSeverity.Error)
                        ? LogLevel.Error
                        : LogLevel.Warning,
                    $"Behavior: {diagnostic}");
            }

            fault = $"the project's code did not build ({build.Diagnostics.Count} diagnostic(s))";
            return null;
        }

        List<string> assemblies = [];
        for (int i = 0; i < partProjects.Count; ++i)
        {
            if ((i >= build.AssemblyPaths.Count) || (build.AssemblyPaths[i].Length == 0))
            {
                fault = $"'{Path.GetFileName(partProjects[i])}' built but produced no assembly "
                    + "to load";
                return null;
            }

            assemblies.Add(build.AssemblyPaths[i]);
        }

        BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load(assemblies, registry,
            out string loadFault);
        if (host == null)
        {
            fault = loadFault;
        }

        return host;
    }
}
