
namespace Diligent.Behavior.Pipeline;

/// How much a diagnostic matters. MSBuild says "error" or "warning"; anything else a build prints
/// is not a diagnostic and does not land here.
public enum BehaviorBuildSeverity
{
    Warning,
    Error,
}

/// One line of a build's verdict, at the place that caused it.
///
/// AT ITS SOURCE LINE, which is the half of decision 34 that a user actually sees: a game's build
/// failing with a wall of MSBuild output tells an author nothing, while "Turret.cs(42,9): error
/// CS0103: The name 'spin' does not exist" is the editor's to put beside the code.
///
/// A diagnostic with no file is still a diagnostic: a missing SDK, a bad target framework and a
/// restore failure all arrive that way, and swallowing them would leave a build that failed for
/// no stated reason.
public sealed class BehaviorBuildDiagnostic
{
    public BehaviorBuildSeverity Severity { get; init; }

    /// The file, as the compiler named it: absolute when MSBuild gave an absolute path. Empty for
    /// a diagnostic about the build rather than about code.
    public string File { get; init; } = string.Empty;

    /// One based, as every compiler and editor counts them. Zero when there is no position.
    public int Line { get; init; }

    public int Column { get; init; }

    /// "CS0103", "NETSDK1045", "MSB3644". Empty when the line carried none.
    public string Code { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    /// What a log or a tooltip shows, which is the compiler's own shape so it reads the way every
    /// other tool prints it.
    public override string ToString()
    {
        string where = (File.Length == 0)
            ? string.Empty
            : ((Line > 0) ? $"{File}({Line},{Column}): " : $"{File}: ");
        string severity = (Severity == BehaviorBuildSeverity.Error) ? "error" : "warning";
        string code = (Code.Length == 0) ? string.Empty : $" {Code}";
        return $"{where}{severity}{code}: {Message}";
    }
}
