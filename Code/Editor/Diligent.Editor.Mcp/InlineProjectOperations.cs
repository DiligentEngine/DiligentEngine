using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Mcp;
using Diligent.Pipeline.Cook;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.VFS;

namespace Diligent.Editor.Mcp;

/// The stdio host's operations: everything runs on the calling thread and every step answers at
/// once. The cook is the driver's plan and execute over second mounts on Sources/ and .cache/ with
/// its own job system (so its timings mean what the editor's would); the import is the editor's two
/// phase path run inline (the worker prepare, the main thread placement, the deferred flush), timed
/// apart so the tool reports what the editor's interface thread would have paid; the export is
/// RunExport. The player directory and the data root are the export's.
public sealed class InlineProjectOperations : IProjectOperations
{
    private readonly ProjectSession m_session;
    private readonly BuilderRegistry m_builders;
    private readonly string m_playerDirectory;
    private readonly string m_dataRoot;

    /// `playerDirectory` is where the player beside the host lives, the export's host template;
    /// `dataRoot` the engine data root whose Shaders the export cooks.
    public InlineProjectOperations(ProjectSession session, BuilderRegistry builders,
        string playerDirectory, string dataRoot)
    {
        m_session = session;
        m_builders = builders;
        m_playerDirectory = playerDirectory;
        m_dataRoot = dataRoot;
    }

    /// After an import has landed: what the host's pipeline makes of it, a model's prefab among them
    /// (ModelPrefab.GenerateForImport), as the editor's import does. Unset, an import creates only
    /// what its importer makes.
    public Action<Instance, ImportOptions?>? OnImported { get; set; }

    /// The INLINE export: what the stdio host runs on the calling thread and what the export CLI
    /// does. Templates from the shared root plus the player beside the host, scene streams
    /// pre-transcoded over the full composition, the reachability scanner over the same scan
    /// asset_uses runs, then ExportOne with the cook folded in.
    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    public static OperationStep RunExport(ProjectSession session, BuilderRegistry builders,
        string playerDirectory, string dataRoot, ExportRequest request, ExportResult outResult,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(outResult);
        ArgumentNullException.ThrowIfNull(outError);
        EditorProject project = session.Project!;
        TemplateRegistry templates = new TemplateRegistry();
        templates.Refresh(ExportTemplates.ResolveRoot(string.Empty), playerDirectory);
        Dictionary<Guid, List<byte>> sceneStreams = [];
        SceneExportSupport.CollectSceneStreams(project.SourceDb.RootGroup, sceneStreams);
        static void Scanner(Instance instance, ContentDatabase db,
            Project.SceneReferences outReferences) =>
            SceneExportSupport.ScanSceneReferences(instance, db, outReferences.Resources,
                outReferences.Prefabs);

        if (ExportDriver.ExportOne(project, request.Preset!, templates, builders, request.OutRoot,
            dataRoot, request.Rebuild, outResult, null, true, sceneStreams, Scanner, null,
            session.ExportHooks, session.Plugins, publisher: new PublishedPlayer()).IsError)
        {
            _ = (outResult.Refusal.Length > 0)
                ? outError.Append(CultureInfo.InvariantCulture,
                    $"export of preset '{request.Preset!.Name}' refused: {outResult.Refusal}")
                : outError.Append(CultureInfo.InvariantCulture,
                    $"export of preset '{request.Preset!.Name}' failed - read log_read (category Export/Cook) for the failing step");
            return OperationStep.Failed;
        }

        return OperationStep.Finished;
    }

    [RequiresUnreferencedCode(
        "A cook reads and writes assets through the serializable registry.")]
    public OperationStep Cook(ToolCall toolCall, bool force, ref CookOutcome outOutcome,
        StringBuilder outError)
    {
        EditorProject project = m_session.Project!;

        // Second mounts on Sources/ and .cache/: the cook driver hashes source files and persists
        // its records through these; the source and cooked databases are open already.
        NativeFileSystem sourcesMount = new NativeFileSystem(project.SourcesRoot());
        project.LinkSourceFolders(sourcesMount);
        NativeFileSystem cacheMount = new NativeFileSystem(project.CacheRoot());

        // The driver fans its asset batch out over these, and hands them to every build through the
        // context so a texture's block rows and mip rows split too.
        using JobSystem jobs = new JobSystem();
        CookDriver driver = new CookDriver(project.SourceDb, project.CookedDb, m_builders,
            sourcesMount, cacheMount, jobs);
        CookPlan plan = new CookPlan();
        driver.Plan(plan, force);
        CookStats stats = new CookStats();
        driver.Execute(plan, stats);
        outOutcome.Planned = plan.Dirty.Count;
        outOutcome.Cooked = stats.Cooked;
        outOutcome.Failed = stats.Failed;
        outOutcome.Skipped = stats.Skipped;
        outOutcome.OrphansSwept = stats.OrphansSwept;
        outOutcome.UpToDate = plan.UpToDate;
        outOutcome.Unbuildable = plan.Unbuildable;
        outOutcome.Unreadable = plan.Unreadable;
        return OperationStep.Finished;
    }

    [RequiresUnreferencedCode("An import records its options by reflection.")]
    public OperationStep Import(ToolCall toolCall, ImportRequest request, ImportOutcome outOutcome,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outOutcome);
        ArgumentNullException.ThrowIfNull(outError);
        EditorProject project = m_session.Project!;
        Group group = McpTools.ResolveGroupPath(project.SourceDb.RootGroup, request.GroupPath);
        ImportContext importContext = new ImportContext(project.SourcesMount)
        {
            OnConflict = request.OnConflict,
            LedgerPath = ImportPaths.ImportLedgerPath(project.CacheRoot()),
        };
        IFileImporter importer = request.Importer!;

        long started = Stopwatch.GetTimestamp();
        object? prepared = importer.WantsWorkerPrepare
            ? importer.PrepareOnWorker(request.Source)
            : null;
        outOutcome.PrepareMs = Milliseconds(started);

        // The writes borrow from the prepared payload, so they go before it.
        List<DeferredImportWrite> deferred = [];
        started = Stopwatch.GetTimestamp();
        Result<Instance> imported = importer.Import(request.Source, importContext, group,
            request.Options, prepared, deferred);
        outOutcome.MainMs = Milliseconds(started);
        if (imported.IsError)
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"import of '{request.Source}' failed");
            return OperationStep.Failed;
        }

        started = Stopwatch.GetTimestamp();
        foreach (DeferredImportWrite write in deferred)
        {
            if (write.Execute().IsError)
            {
                _ = outError.Append(CultureInfo.InvariantCulture,
                    $"import of '{request.Source}': deferred write '{write.Label}' failed");
                return OperationStep.Failed;
            }
        }

        outOutcome.FlushMs = Milliseconds(started);
        outOutcome.DeferredWrites = deferred.Count;
        _ = imported.TryGetValue(out Instance? instance);
        outOutcome.SetIdentity(instance!);

        // A reimport starts from them.
        ImportPaths.RecordImportSettings(instance, request.Options);
        OnImported?.Invoke(instance!, request.Options);
        return OperationStep.Finished;
    }

    /// Deletes at once: no pages here, and the next cook sweeps the orphaned product.
    public OperationStep Delete(ToolCall toolCall, Guid id, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outError);
        Instance? instance = m_session.Project!.SourceDb.GetInstance(id);
        Result deleted = m_session.Project.SourceDb.DeleteInstance(id);
        if (deleted.IsError)
        {
            if ((deleted.Error == ErrorCode.ReadOnly) && (instance != null))
            {
                EditorProject.ReadOnlyContent(instance, outError);
            }
            else
            {
                _ = outError.Append(CultureInfo.InvariantCulture, $"could not delete asset {id}");
            }

            return OperationStep.Failed;
        }

        return OperationStep.Finished;
    }

    /// Renames at once: no pages here, and nothing reads the databases meanwhile.
    public OperationStep Rename(ToolCall toolCall, Guid id, string name, StringBuilder outError) =>
        m_session.Project!.RenameAsset(id, name, outError)
            ? OperationStep.Finished
            : OperationStep.Failed;

    /// Creates at once; nothing follows it here: the agent cooks next.
    public OperationStep Create(ToolCall toolCall, CreateRequest request, CreateOutcome outOutcome,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(outOutcome);
        Instance? instance = AssetCreation.Run(m_session.Project!, request, outError);
        if (instance == null)
        {
            return OperationStep.Failed;
        }

        outOutcome.SetFrom(instance);
        return OperationStep.Finished;
    }

    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    public OperationStep Export(ToolCall toolCall, ExportRequest request, ExportResult outResult,
        StringBuilder outError) =>
        RunExport(m_session, m_builders, m_playerDirectory, m_dataRoot, request, outResult,
            outError);

    /// The Beef divided the raw ticks by 1000, which its Stopwatch counted in microseconds; here
    /// the frequency is the clock's, so the conversion is explicit.
    private static long Milliseconds(long since) =>
        (Stopwatch.GetTimestamp() - since) * 1000 / Stopwatch.Frequency;
}
