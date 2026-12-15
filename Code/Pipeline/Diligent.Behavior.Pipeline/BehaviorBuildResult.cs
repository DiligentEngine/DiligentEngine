using System.Collections.Generic;

namespace Diligent.Behavior.Pipeline;

/// What a build of a game's behaviour project answers.
///
/// SUCCEEDED IS THE PROCESS'S VERDICT, not a count of errors: a build can fail with no diagnostic
/// this parser recognised (a crashed toolchain, a missing dotnet), and reporting that as success
/// because nothing matched would be the worst kind of wrong. The raw output is kept for exactly
/// that case, so a failure nobody parsed is still a failure somebody can read.
public sealed class BehaviorBuildResult
{
    public bool Succeeded { get; init; }

    /// The assembly the build produced, when it produced one and the caller asked for a known
    /// output path. Empty otherwise.
    public string AssemblyPath { get; init; } = string.Empty;

    /// The assemblies a build of several projects produced, in the order the projects were
    /// given; the one of a single project's build otherwise.
    public IReadOnlyList<string> AssemblyPaths { get; init; } = [];

    public IReadOnlyList<BehaviorBuildDiagnostic> Diagnostics { get; init; } = [];

    /// Everything the build printed, as it printed it.
    public string Output { get; init; } = string.Empty;

    public int ExitCode { get; init; }

    public bool HasErrors
    {
        get
        {
            foreach (BehaviorBuildDiagnostic diagnostic in Diagnostics)
            {
                if (diagnostic.Severity == BehaviorBuildSeverity.Error)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
