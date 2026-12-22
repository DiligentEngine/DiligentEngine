using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;

namespace Diligent.Editor.App;

/// The editor's report of what the project names as behaviour classes that the game's code, as it
/// is loaded, does not declare (or declares of another kind): each in the log, and a notice saying
/// how many. Run when the game's code loads and before an export.
public static class ProjectBehaviorClasses
{
    /// The problems found, after logging them under `area` ("Project", "Export"). None while the
    /// game's code is not loaded: every class would read as missing then.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Editor only: a scene's components are read by reflection.")]
    public static int Report(EditorProject project, EditorContext context, string area)
    {
        if (context.Behaviors.Registry.Count == 0)
        {
            return 0;
        }

        List<BehaviorClassProblem> problems = [];
        BehaviorClassCheck.Run(project, context.Behaviors, problems);
        foreach (BehaviorClassProblem problem in problems)
        {
            GlobalLogger.Log(LogLevel.Warning, $"{area}: {problem}");
        }

        if (problems.Count != 0)
        {
            context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"{area}: {problems.Count} behaviour(s) name a class the game's code does not declare and would not run (see the log)"));
        }

        return problems.Count;
    }
}
