using Diligent.Core.Serialization;
using Diligent.Engine.Project;

namespace Diligent.Editor.Project;

/// What Open must do for a directory, decided from the manifest probe and the version relation.
public enum ProjectOpenGate
{
    /// No readable manifest: refused; create is the explicit path.
    NotAProject,

    /// The same engine version: no ceremony.
    OpenDirectly,

    /// Older or unstamped: offer a backup then the upgrade, re-stamped on open.
    PromptOlderBackup,

    /// Saved by a NEWER engine: warn hard before opening.
    PromptNewerEngine,
}

/// The manager controller's answer for a directory: the gate, the probed manifest, valid unless
/// NotAProject, and the prompt copy for the two prompt gates.
public sealed class ProjectOpenDecision
{
    public ProjectOpenGate Gate { get; set; } = ProjectOpenGate.NotAProject;

    public ProjectSettings Probed { get; } = new ProjectSettings();

    public string PromptTitle { get; set; } = string.Empty;

    public string PromptBody { get; set; } = string.Empty;
}

/// How a project's stamped engine version relates to THIS engine. Drives the manager's open time
/// prompt: Same and Unstamped open silently, ProjectOlder offers a backup then the upgrade,
/// ProjectNewer warns hard, this editor maybe not reading newer data.
public enum EngineVersionRelation
{
    Same,

    ProjectOlder,

    ProjectNewer,

    /// An empty or unparseable stamp.
    Unstamped,
}

/// How New Project's check line reads: green, amber (it goes ahead), or red (Create waits).
public enum NewProjectCheckLevel
{
    Ok,

    Warning,

    Error,
}

/// What New Project's folder is for: a new project made there, or a sample downloaded into it.
public enum NewProjectAction
{
    Create,

    Download,
}

/// New Project's check, kept current as the fields change: where the project goes, and what to say
/// about it (ProjectManagerController.CheckNewProject).
public sealed class NewProjectCheck
{
    public NewProjectCheckLevel Level = NewProjectCheckLevel.Error;

    public string Message = string.Empty;

    /// The project's folder; empty when there is none yet.
    public string Target = string.Empty;

    /// The project's name, its spaces at either end trimmed.
    public string Name = string.Empty;
}

/// A script language New Project offers: its plugin id and the name its manifest gives it.
///
/// THE LIST IS ALWAYS EMPTY in this engine, and the type stays because New Project's surface asks
/// the question. The no-scripting decision leaves no language plugin to find.
public sealed class ScriptLanguageChoice
{
    public string Id = string.Empty;

    public string Name = string.Empty;
}

/// The registration of the project manager's serializable types (the recent list's section and its
/// entries), generated from the declarations. The editor reaches it through EditorSerializables; a
/// host without the editor calls it itself.
[SerializableRegistry]
public static partial class EditorProjectsSerializables
{
    /// The generated registration, and the rename: the export preferences moved from
    /// Editor.Core, so a store saved before the move still reads them.
    public static void Register(SerializableRegistry? registry = null)
    {
        RegisterAll(registry);
        SerializableRenames.Register("Diligent.Editor.Core.EditorExportSettings",
            "Diligent.Editor.Project.EditorExportSettings");
    }
}
