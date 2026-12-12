using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Editor.Project;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Runtime;

namespace Diligent.Editor.Mcp;

/// A step of an operation: finished with its outcome filled, not finished yet, or failed or refused
/// with the text the agent reads.
public enum OperationStep
{
    Finished,
    NotYet,
    Failed,
}

/// What asset_cook reports: the plan's split and the build's counts.
public struct CookOutcome
{
    public int Planned;

    public int Cooked;

    public int Failed;

    /// Not built, no fault of their own: their plugin is not loaded.
    public int Skipped;

    public int OrphansSwept;

    public int UpToDate;

    public int Unbuildable;

    public int Unreadable;
}

/// asset_import's resolved request: the importer is routed by the tool (by extension and hint), the
/// group path is the agent's (slash joined; empty is the root). Valid for the call.
public struct ImportRequest
{
    public ImportRequest()
    {
    }

    public string Source = string.Empty;

    public string GroupPath = string.Empty;

    public IFileImporter? Importer;

    /// The importer's options, its defaults with the call's toggles applied; null when the importer
    /// has none. BORROWED.
    public ImportOptions? Options;

    /// What the import does when another file's asset of its type holds the name
    /// (ImportConflictChoice): refused unless the call says.
    public ImportConflictChoice OnConflict = ImportConflictChoice.Refuse;
}

/// What asset_import reports: the created asset's identity and where the time went (the main thread
/// share is the number that must stay small in the editor).
public sealed class ImportOutcome
{
    public Guid Id;

    public string Name = string.Empty;

    /// The content type's full name, and the namespace part of it.
    public string Type = string.Empty;

    public string TypeNamespace = string.Empty;

    public int DeferredWrites;

    public long PrepareMs;

    public long MainMs;

    public long FlushMs;

    /// The identity from the instance an import placed.
    public void SetIdentity(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        Id = instance.Id;
        Name = instance.Name;
        Type = instance.TypeName;
        int dot = instance.TypeName.LastIndexOf('.');
        TypeNamespace = (dot > 0) ? instance.TypeName[..dot] : string.Empty;
    }

    public void CopyTo(ImportOutcome other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Id = Id;
        other.Name = Name;
        other.Type = Type;
        other.TypeNamespace = TypeNamespace;
        other.DeferredWrites = DeferredWrites;
        other.PrepareMs = PrepareMs;
        other.MainMs = MainMs;
        other.FlushMs = FlushMs;
    }
}

/// asset_create's resolved request: the creator the tool found, the group path (created when
/// missing; empty is the creator's own folder) and the exact name (empty is the creator's own, made
/// unique). Valid for the call.
public struct CreateRequest
{
    public CreateRequest()
    {
    }

    public AssetCreator? Creator;

    public string GroupPath = string.Empty;

    public string Name = string.Empty;
}

/// What asset_create reports: the new asset's identity and where it landed.
public sealed class CreateOutcome
{
    public Guid Id;

    public string Name = string.Empty;

    public string Type = string.Empty;

    public string Path = string.Empty;

    public void SetFrom(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        Id = instance.Id;
        Name = instance.Name;
        Type = instance.TypeName;
        Path = instance.GetPath();
    }
}

/// project_export's resolved request: the preset the tool resolved by name, the output root, and
/// whether to re-cook everything first. Valid for the call.
public struct ExportRequest
{
    public ExportRequest()
    {
    }

    public ExportPreset? Preset;

    public string OutRoot = string.Empty;

    public bool Rebuild;
}

/// How a HOST runs the work behind asset_cook, asset_import and project_export.
///
/// The tools themselves are shared: their arguments, refusals and result shapes are the same on
/// every host. WHERE the work runs is the host's: the stdio host runs it inline on the calling
/// thread (every step answers at once), the editor on its own background services (the cook
/// service, the task pool) with the tool re-entered each pump until they finish, so the editor never
/// blocks on an agent's call.
///
/// Every operation is IDEMPOTENT ACROSS RE-ENTRIES: a tool that is not finished is called again with
/// the same arguments on the host's next pump, so the first entry of a call starts the work and later
/// entries poll it. An implementation keeps that progress in the call's State (it is the operation's,
/// not the tool's), so two calls in flight at once, identical or not, are two operations; a state
/// that holds something to release implements IDisposable and the server disposes it after a call
/// whose caller left.
/// THE CALL PARAMETER IS `toolCall`, not the Beef's `call`: CA1716 refuses a virtual or interface
/// member's parameter named for another language's reserved word, VB's Call here, and the rule is a
/// build error in this solution.
public interface IProjectOperations
{
    /// The incremental cook over the open project (force rebuilds all).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "A cook reads and writes assets through the serializable registry; see open question 6.")]
    OperationStep Cook(ToolCall toolCall, bool force, ref CookOutcome outOutcome, StringBuilder outError);

    /// One OS file into the open project's source database (does not cook).
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An import records its options by reflection; see open question 6.")]
    OperationStep Import(ToolCall toolCall, ImportRequest request, ImportOutcome outOutcome,
        StringBuilder outError);

    /// One source asset removed (asset_delete): its envelope and data files, never the original file
    /// an import copied under Sources/. The host closes what has it open.
    OperationStep Delete(ToolCall toolCall, Guid id, StringBuilder outError);

    /// One source asset renamed within its group, its guid kept (asset_rename), through
    /// EditorProject.RenameAsset; `outError` is the refusal. Finished once the asset has the name.
    OperationStep Rename(ToolCall toolCall, Guid id, string name, StringBuilder outError);

    /// One new asset from a creator (AssetCreation.Run), and whatever the host does after a creation:
    /// the editor's cook request and default scene; nothing on the stdio host, whose agent cooks
    /// next.
    OperationStep Create(ToolCall toolCall, CreateRequest request, CreateOutcome outOutcome,
        StringBuilder outError);

    /// A shippable dist of the open project through the one export entry point.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "An export cooks through the serializable registry; see open question 6.")]
    OperationStep Export(ToolCall toolCall, ExportRequest request, ExportResult outResult,
        StringBuilder outError);
}

/// The project every tool works on, null until one is open.
///
/// NON OWNING: the editor host points it at the editor's live project, so there is one content
/// database and one writer, and the stdio host at the project it opened and keeps in its
/// ProjectOwner. The project must outlive the server the tools are registered on.
public sealed class ProjectSession
{
    public EditorProject? Project;

    /// A tool wrote a source asset (scene_write or prefab_write, created or overwritten): the host
    /// reacts as it does to any change made outside a page. The editor host tells the open pages
    /// editing it (EditorContext.NotifyAssetExternallyModified); the stdio host has no pages and
    /// leaves it unset.
    public Action<Guid>? OnAssetWritten;

    /// project_settings_set saved new settings: the editor host re-applies what depends on them, as
    /// its Project Settings dialog's Save does; the stdio host leaves it unset.
    public Action? OnSettingsChanged;

    /// The process's plugin host, which enabled the project's plugins: plugin_list reports each entry
    /// against it and plugin_settings_set edits the settings it holds. Null where the host enables no
    /// plugins. BORROWED.
    public PluginHost? Plugins;

    /// The export hooks the project's plugins added, which project_export runs; null for none.
    /// BORROWED.
    public ExportPluginServices? ExportHooks;

    /// The plugin parts this host links, what plugin_list offers the project; null is the parts that
    /// registered in this binary (PluginRegistry). BORROWED.
    public IReadOnlyList<PluginPart>? PluginParts;

    /// What finds references in a log line's text, for log_read: the editor's, with what its plugins
    /// and languages add. Null: log_read finds the project's files and assets itself. BORROWED.
    public LogReferenceRecognizers? LogRecognizers;

    /// Whether a run is using play in editor's saves now (a Game tab playing), so the save tools
    /// refuse to write what its run would write over as it stops. The editor host sets it; the stdio
    /// host plays nothing and leaves it unset.
    public Func<bool>? SavesInUse;

    public bool IsOpen => Project != null;
}

/// asset_create's work, the same on every host: the group resolved (made when missing), a name the
/// New dialog refuses (EditorProject.AssetNameRefusal: a name is one plain file name) or a taken one
/// refused, the creator run. Main thread: it writes the source database.
public static class AssetCreation
{
    /// The new instance, or null with the reason in `outError`.
    public static Instance? Run(EditorProject project, CreateRequest request,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outError);
        AssetCreator creator = request.Creator!;
        Group root = project.SourceDb.RootGroup;
        Group? picked = (request.GroupPath.Length == 0)
            ? null
            : McpTools.ResolveGroupPath(root, request.GroupPath);
        if (request.Name.Length > 0)
        {
            StringBuilder refused = new StringBuilder();
            EditorProject.AssetNameRefusal(request.Name, refused);
            if (refused.Length > 0)
            {
                _ = outError.Append(refused);
                return null;
            }

            // Where the creator will put it; a name taken there is refused, not suffixed: an agent
            // that names an asset means that name.
            Group? target = creator.TargetFor(picked, root);
            if (target?.GetInstance(request.Name) != null)
            {
                _ = outError.Append(System.Globalization.CultureInfo.InvariantCulture,
                    $"an asset named '{request.Name}' already exists in '{McpTools.GroupPath(target)}'");
                return null;
            }
        }

        AssetCreationContext context = new AssetCreationContext(picked, root,
            project.SourcesRoot(), request.Name, creator.DefaultGroup, project.CodeRoot());
        Instance? instance = creator.Run(context);
        if (instance == null)
        {
            _ = outError.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"the {creator.Label} creator made nothing (a write was refused)");
        }

        return instance;
    }
}

/// A scene's or prefab's DIRECT references, the way the export's reachability scan finds them, over
/// the full manager set. Shared by asset_uses, project_health and project_export.
public static class SceneReferences
{
    /// False when the stored stream does not load: project_health counts those, asset_uses skips
    /// them.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "The scan respawns prefab instances and walks every manager's components; see open question 6.")]
    public static bool Collect(Instance instance, ContentDatabase db, List<Guid> outResources,
        List<Guid> outPrefabs) =>
        Engine.Composition.SceneExportSupport.ScanSceneReferences(instance, db, outResources,
            outPrefabs);

    public static bool Contains(List<Guid> list, Guid id)
    {
        ArgumentNullException.ThrowIfNull(list);
        return list.Contains(id);
    }
}
