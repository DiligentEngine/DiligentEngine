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
    /// The game project under `projectDirectory`. A project laid out as a solution names its game
    /// after the solution: `MyGame.slnx` at the root, the game at `Code/MyGame/MyGame.csproj`
    /// beside its player and its own plugin parts. A project without a solution keeps its code in
    /// the single .csproj directly under Code. Empty when there is none, or when the choice is not
    /// this function's to make (two solutions, or several projects directly under Code).
    public static string FindProject(string projectDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectDirectory);

        string code = Path.Combine(projectDirectory, "Code");
        if (!Directory.Exists(code))
        {
            return string.Empty;
        }

        string[] solutions = Directory.GetFiles(projectDirectory, "*.slnx", SearchOption.TopDirectoryOnly);
        if (solutions.Length > 0)
        {
            if (solutions.Length != 1)
            {
                return string.Empty;
            }

            string game = Path.GetFileNameWithoutExtension(solutions[0]);
            string project = Path.Combine(code, game, game + ".csproj");
            return File.Exists(project) ? project : string.Empty;
        }

        string[] projects = Directory.GetFiles(code, "*.csproj", SearchOption.TopDirectoryOnly);
        return (projects.Length == 1) ? projects[0] : string.Empty;
    }

    /// Builds the project's code and registers its behaviour classes, answering the host that owns
    /// them or null with a reason. A project with no code at all is NOT a fault: most projects have
    /// none, and answering null with an empty fault says exactly that.
    [RequiresUnreferencedCode("Loads a game's own assembly and registers its behaviours.")]
    public static BehaviorAssemblyHost? Load(string projectDirectory, BehaviorRegistry registry,
        out string fault, out IReadOnlyList<BehaviorBuildDiagnostic> diagnostics)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectDirectory);
        ArgumentNullException.ThrowIfNull(registry);

        fault = string.Empty;
        diagnostics = [];

        string project = FindProject(projectDirectory);
        if (project.Length == 0)
        {
            return null;
        }

        // The cook's own output directory, so opening a project and cooking it do not build the
        // same code into two places.
        string output = Path.Combine(Path.GetDirectoryName(project) ?? ".", "obj", "cook");
        BehaviorBuildResult build = BehaviorProjectBuilder.Build(project, "Debug", output);
        diagnostics = build.Diagnostics;

        if (!build.Succeeded)
        {
            // EVERY DIAGNOSTIC AT ITS SOURCE LINE, which is what decision 34 asked for: an author
            // whose game does not compile must read why in the editor, not hunt for it.
            foreach (BehaviorBuildDiagnostic diagnostic in build.Diagnostics)
            {
                GlobalLogger.Log(
                    (diagnostic.Severity == BehaviorBuildSeverity.Error)
                        ? LogLevel.Error
                        : LogLevel.Warning,
                    $"Behavior: {diagnostic}");
            }

            fault = $"'{Path.GetFileName(project)}' did not build "
                + $"({build.Diagnostics.Count} diagnostic(s))";
            return null;
        }

        if (build.AssemblyPath.Length == 0)
        {
            fault = $"'{Path.GetFileName(project)}' built but produced no assembly to load";
            return null;
        }

        BehaviorAssemblyHost? host = BehaviorAssemblyHost.Load(build.AssemblyPath, registry,
            out string loadFault);
        if (host == null)
        {
            fault = loadFault;
        }

        return host;
    }
}
