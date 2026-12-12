using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;

namespace Diligent.Editor.Project;

/// One content pak of a dist: the desktop's single pak, a web build's BC and ASTC siblings, or an
/// Android build's ASTC pak, each packed from its own cooked database.
public sealed class ContentVariant
{
    /// "" for the single desktop pak, else "bc", "astc" or "android".
    public string Key { get; set; } = string.Empty;

    /// "Content.pak" / "Content-bc.pak" / "Content-astc.pak".
    public string PakName { get; set; } = string.Empty;

    /// The absolute cooked database directory to pack from.
    public string CookedDir { get; set; } = string.Empty;

    /// The cook target its products are cooked for ("web-bc", "android"); empty: the host's.
    public string TargetId { get; set; } = string.Empty;
}

/// A cheap per instance cook state for the Assets panel, no recipe recompute; exact dirtiness is
/// the driver's business at cook time.
public enum CookBadge : byte
{
    /// The instance's type has no registered builder: a scene, raw data.
    NoBuilder,

    /// A record and a product exist; a stale recipe still shows Cooked until the next cook.
    Cooked,

    /// No record or no product yet: never cooked, or swept.
    Missing,

    /// The last cook of this asset failed; the console has the log.
    Failed,

    /// The last cook passed it over, through no fault of its own: its plugin is not loaded (the
    /// console says which).
    Skipped,
}

/// The UI's snapshot of the running job; Active false when idle. Main thread only.
public sealed class JobProgress
{
    public bool Active { get; set; }

    public string Title { get; set; } = string.Empty;

    public float Fraction { get; set; }

    public string Step { get; set; } = string.Empty;

    public int StepIndex { get; set; }

    public int StepCount { get; set; }
}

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

/// What a scene or prefab references directly.
public sealed class SceneReferences
{
    /// The component resource Ref ids: mesh, material, texture, ... instances.
    public List<Guid> Resources { get; } = [];

    /// The prefab instance ids nested in it.
    public List<Guid> Prefabs { get; } = [];
}

/// Fills a scene's or prefab's direct references. Registered by whoever links the scene machinery
/// the editor core does not: the scene editor plugin, or the tool's own scan.
public delegate void SceneReferenceScanner(Instance instance, ContentDatabase database,
    SceneReferences outReferences);

/// A step's name and the fraction of the whole export done.
public delegate void ExportProgress(string step, float fraction);

/// Where CreateTemplate writes the bundle.
public enum TemplateOutput
{
    /// Into <c>&lt;destRoot&gt;/&lt;id&gt;</c> under the templates root, usable immediately.
    Install,

    /// Directly into <c>&lt;destRoot&gt;</c>: a self contained bundle to zip and distribute.
    ExportFolder,
}

/// The registration of every serializable type in the headless project half (the recent projects
/// section, the export presets, roots and templates), generated from the declarations. Hosts
/// without an editor call it themselves; the editor reaches it through EditorSerializables.
[SerializableRegistry]
public static partial class EditorProjectSerializables
{
}

/// One known project. Path is the project DIRECTORY as the user opened it, the identity key,
/// compared verbatim; the name and engine version are the last seen manifest snapshot. When it was
/// last opened and its pin came later, so an older store reads them as their defaults.
[Serialized(1)]
public sealed partial class RecentProjectEntry
{
    public string Path = string.Empty;

    public string Name = string.Empty;

    public string EngineVersion = string.Empty;

    /// Unix seconds; 0 for an entry from before the editor kept it.
    [Appended]
    public long LastOpened;

    /// Pinned: listed before the rest, whatever the order.
    [Appended]
    public bool Favourite;
}
