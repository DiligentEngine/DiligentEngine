using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.Editor.App;

/// What the operations run on: the application's services for the open project. Every reference is
/// borrowed for the project's life; the strings are resolved on the main thread.
public sealed class EditorProjectOperationsSeams
{
    public EditorProject? Project;

    /// SceneStreamStager and SceneRefScanner, when wired.
    public EditorContext? Context;

    public EditorCookService? Cook;

    /// The pool and lane each step runs on (the context's build lane). Borrowed.
    public TaskPool? Tasks;

    public TaskLane Lane = TaskLane.Shared;

    public BuilderRegistry? Builders;

    /// The player and its sidecars beside the executable: the host template.
    public string PlayerDir = string.Empty;

    /// The resolved templates root (reading it reads settings: main thread).
    public string TemplatesRoot = string.Empty;

    /// The engine data root; the shader cook reads &lt;DataRoot&gt;/Shaders.
    public string DataRoot = string.Empty;

    /// A step still running past this answers with an error.
    public double TimeoutSeconds = 600.0;

    /// After a creation: the editor's effects (a first scene as the default, the browser, the cook),
    /// the ones File &gt; New has.
    public System.Action<AssetCreator, Instance>? OnCreated { get; set; }

    /// After an import: the editor's effects, the ones an import from the Assets browser has (the
    /// import listeners, a model's prefab among them; the cook of what it made; the browser).
    public System.Action<Instance, ImportOptions?>? OnImported { get; set; }

    /// An agent's delete, the browser's own (its page closed, the default scene and the browser kept
    /// honest). Unset falls back to the database's delete.
    public Func<Guid, bool>? OnDelete { get; set; }
}

/// The editor host's IProjectOperations. The cook rides the cook service (requested, then awaited by
/// revision); the import runs the editor's two phase path (the worker prepare and the deferred write
/// flush on the job service, the cheap main thread placement between them, held while a cook reads
/// the databases); the export cooks through the cook service and then runs the one export entry point
/// on the job service: the same paths the menus take, so the editor stays live while an agent's call
/// waits. Every step is re-entered from the host's pump: the first entry starts the work, later
/// entries poll it, and a step that outlives the timeout answers with an error instead of waiting
/// forever. Each call's progress is its own, kept in the call's State, so two agents' imports (or
/// cooks, or exports) run side by side.
///
/// WHERE THE BEEF COUNTED REFERENCES on the state a job shares with its completion, the collector
/// keeps it: a job still running when these operations go holds the object it was handed, so nothing
/// it writes lands in freed memory.
public sealed class EditorProjectOperations : IProjectOperations
{
    private readonly EditorProjectOperationsSeams m_seams;

    public EditorProjectOperations(EditorProjectOperationsSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        m_seams = seams;
    }

    private enum ImportPhase
    {
        Preparing,
        Placing,
        Flushing,
    }

    private enum ExportPhase
    {
        Cooking,
        Running,
    }

    [RequiresUnreferencedCode("A cook reads and writes assets through the serializable registry.")]
    public OperationStep Cook(ToolCall toolCall, bool force, ref CookOutcome outOutcome,
        StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outError);
        if (!m_seams.Cook!.IsReady)
        {
            _ = outError.Append("the editor has no cook service for the open project");
            return OperationStep.Failed;
        }

        if (toolCall.State is not CookWait wait)
        {
            wait = new CookWait();
            toolCall.State = wait;
            BeginCook(wait, force);
        }

        OperationStep step = PollCook(wait, outError);
        if (step != OperationStep.Finished)
        {
            return step;
        }

        CookSummary summary = m_seams.Cook.LastCookSummary;
        outOutcome.Planned = summary.Planned;
        outOutcome.Cooked = summary.Cooked;
        outOutcome.Failed = summary.Failed;
        outOutcome.Skipped = summary.Skipped;
        outOutcome.OrphansSwept = summary.OrphansSwept;
        outOutcome.UpToDate = summary.UpToDate;
        outOutcome.Unbuildable = summary.Unbuildable;
        outOutcome.Unreadable = summary.Unreadable;
        return OperationStep.Finished;
    }

    [RequiresUnreferencedCode("An import records its options by reflection.")]
    public OperationStep Import(ToolCall toolCall, ImportRequest request,
        ImportOutcome outOutcome, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outOutcome);
        ArgumentNullException.ThrowIfNull(outError);
        if (toolCall.State is not ImportState import)
        {
            import = new ImportState();
            toolCall.State = import;
            if (request.Importer!.WantsWorkerPrepare)
            {
                // Phase 1, the load, on the worker: the bulk of a mesh or texture import.
                import.Phase = ImportPhase.Preparing;
                ImportShared shared = import.Shared;
                IFileImporter importer = request.Importer;
                string source = request.Source;
                _ = m_seams.Tasks!.Submit(string.Create(CultureInfo.InvariantCulture,
                        $"Reading {ImportPaths.FileNameOf(request.Source)}"),
                    task =>
                    {
                        task.SetStep("loading + decoding", 1, 2);
                        long started = Stopwatch.GetTimestamp();
                        shared.Prepared = importer.PrepareOnWorker(source);
                        shared.PrepareMs = Milliseconds(started);
                        return (shared.Prepared != null)
                            ? Result.Ok
                            : Result.Fail(ErrorCode.InvalidArgument);
                    },
                    result =>
                    {
                        shared.JobOk = result.IsOk;
                        shared.JobDone = true;
                    }, m_seams.Lane);
                return OperationStep.NotYet;
            }
        }

        if (import.Phase == ImportPhase.Preparing)
        {
            if (!import.Shared.JobDone)
            {
                return TimedOut(import.Started)
                    ? FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                        $"import of '{request.Source}': reading the file did not finish within {(long)m_seams.TimeoutSeconds} s"))
                    : OperationStep.NotYet;
            }

            if (!import.Shared.JobOk)
            {
                return FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                    $"import of '{request.Source}' failed: the file could not be read (see log_read, category Import)"));
            }

            import.Phase = ImportPhase.Placing;
        }

        if (import.Phase == ImportPhase.Placing)
        {
            // Phase 2, the cheap main thread fan out, but never while a cook (or an export job)
            // reads the databases: the worker holds instance references snapshotted at plan time.
            if (m_seams.Cook!.MutationLocked)
            {
                return TimedOut(import.Started)
                    ? FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                        $"import of '{request.Source}': the databases stayed locked by a cook or export for {(long)m_seams.TimeoutSeconds} s"))
                    : OperationStep.NotYet;
            }

            EditorProject project = m_seams.Project!;
            Group group = McpTools.ResolveGroupPath(project.SourceDb.RootGroup,
                request.GroupPath);
            ImportContext context = new ImportContext(project.SourcesMount)
            {
                OnConflict = request.OnConflict,
                LedgerPath = ImportPaths.ImportLedgerPath(project.CacheRoot()),
            };
            long placeStarted = Stopwatch.GetTimestamp();
            Result<Instance> imported = request.Importer!.Import(request.Source, context, group,
                request.Options, import.Shared.Prepared, import.Shared.Writes);
            import.Outcome.MainMs = Milliseconds(placeStarted);
            if (imported.IsError || !imported.TryGetValue(out Instance? instance))
            {
                return FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                    $"import of '{request.Source}' failed - see log_read, category Import"));
            }

            import.Outcome.SetIdentity(instance!);
            import.Outcome.DeferredWrites = import.Shared.Writes.Count;
            import.Outcome.PrepareMs = import.Shared.PrepareMs;
            if (import.Shared.Writes.Count == 0)
            {
                return FinishImport(import, outOutcome, request.Options);
            }

            // Phase 3, the bulk stream writes, on the worker.
            import.Phase = ImportPhase.Flushing;
            SubmitImportFlush(import.Shared, request.Source);
            return OperationStep.NotYet;
        }

        // Flushing.
        if (!import.Shared.JobDone)
        {
            return TimedOut(import.Started)
                ? FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                    $"import of '{request.Source}': writing its data did not finish within {(long)m_seams.TimeoutSeconds} s"))
                : OperationStep.NotYet;
        }

        if (!import.Shared.JobOk)
        {
            return FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                $"import of '{request.Source}': a deferred write failed (see log_read, category Import)"));
        }

        return FinishImport(import, outOutcome, request.Options);
    }

    /// On the main thread, never while a cook or an export reads the databases (it waits, as a
    /// placement does); then the host's effects through OnCreated.
    public OperationStep Create(ToolCall toolCall, CreateRequest request,
        CreateOutcome outOutcome, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outOutcome);
        ArgumentNullException.ThrowIfNull(outError);
        if (m_seams.Cook!.MutationLocked)
        {
            return Waiting(toolCall, outError, string.Create(CultureInfo.InvariantCulture,
                $"create of a {request.Creator!.Label}: the databases stayed locked by a cook or export for {(long)m_seams.TimeoutSeconds} s"));
        }

        Instance? instance = AssetCreation.Run(m_seams.Project!, request, outError);
        if (instance == null)
        {
            return OperationStep.Failed;
        }

        m_seams.OnCreated?.Invoke(request.Creator!, instance);
        outOutcome.SetFrom(instance);
        return OperationStep.Finished;
    }

    /// On the main thread, never while a cook or an export reads the databases (it waits, as a
    /// creation does); then the browser's own delete through OnDelete.
    public OperationStep Delete(ToolCall toolCall, Guid id, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outError);
        if (m_seams.Cook!.MutationLocked)
        {
            return Waiting(toolCall, outError, string.Create(CultureInfo.InvariantCulture,
                $"delete of asset {id}: the databases stayed locked by a cook or export for {(long)m_seams.TimeoutSeconds} s"));
        }

        Instance? instance = m_seams.Project!.SourceDb.GetInstance(id);
        if ((instance != null) && instance.OwningGroup.Database.IsReadOnly(instance.OwningGroup))
        {
            EditorProject.ReadOnlyContent(instance, outError);
            return OperationStep.Failed;
        }

        bool deleted = (m_seams.OnDelete != null)
            ? m_seams.OnDelete(id)
            : m_seams.Project!.SourceDb.DeleteInstance(id).IsOk;
        if (!deleted)
        {
            _ = outError.Append(CultureInfo.InvariantCulture,
                $"could not delete asset {id} (log_read says why)");
            return OperationStep.Failed;
        }

        return OperationStep.Finished;
    }

    /// On the main thread, never while a cook or an export reads the databases (it waits, as a
    /// delete does); then renames through the project, as the browser does.
    public OperationStep Rename(ToolCall toolCall, Guid id, string name, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outError);
        if (m_seams.Cook!.MutationLocked)
        {
            return Waiting(toolCall, outError, string.Create(CultureInfo.InvariantCulture,
                $"rename of asset {id}: the databases stayed locked by a cook or export for {(long)m_seams.TimeoutSeconds} s"));
        }

        return m_seams.Project!.RenameAsset(id, name, outError)
            ? OperationStep.Finished
            : OperationStep.Failed;
    }

    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    public OperationStep Export(ToolCall toolCall, ExportRequest request,
        ExportResult outResult, StringBuilder outError)
    {
        ArgumentNullException.ThrowIfNull(toolCall);
        ArgumentNullException.ThrowIfNull(outResult);
        ArgumentNullException.ThrowIfNull(outError);
        if (toolCall.State is not ExportState export)
        {
            if (!m_seams.Cook!.IsReady)
            {
                _ = outError.Append("the editor has no cook service for the open project");
                return OperationStep.Failed;
            }

            export = new ExportState();
            toolCall.State = export;
            request.Preset!.CopyTo(export.Shared.Preset);
            export.Shared.OutRoot = request.OutRoot;

            // Cook first, through the cook service: what the Export menu does before its job.
            BeginCook(export.Cook, request.Rebuild);
        }

        if (export.Phase == ExportPhase.Cooking)
        {
            OperationStep polled = PollCook(export.Cook, outError);
            if (polled != OperationStep.Finished)
            {
                return polled;
            }

            // The main thread pre-pass: scene streams over the full composition, and the reachable
            // closure when the preset prunes (both need the scene machinery only the main thread
            // may run). An unwired seam leaves that half out, as the menu does.
            EditorProject project = m_seams.Project!;
            EditorContext? context = m_seams.Context;
            if (context?.SceneStreamStager != null)
            {
                ExportDriver.CollectSceneStreams(project.SourceDb.RootGroup,
                    context.SceneStreamStager, export.Shared.SceneStreams);
            }

            if (export.Shared.Preset.PruneToReachable && (context?.SceneRefScanner != null))
            {
                void Adapter(Instance instance, ContentDatabase db,
                    Project.SceneReferences refs) =>
                    _ = context.SceneRefScanner(instance, db, refs.Resources, refs.Prefabs);

                List<ExportRoot> seeds = [];
                ExportDriver.CollectExportRoots(project, context.Plugins,
                    export.Shared.Preset.Platform, seeds);
                ExportDriver.ExpandReachableRoots(project, seeds, Adapter,
                    export.Shared.ReachableRoots);
                export.Shared.ReachableValid = true;
            }

            // Not pruning, with plugin content: the reach a plugin's content ships by.
            if (!export.Shared.Preset.PruneToReachable && (project.PluginLinks.Count != 0)
                && (context?.SceneRefScanner != null))
            {
                void ContentAdapter(Instance instance, ContentDatabase db,
                    Project.SceneReferences refs) =>
                    _ = context.SceneRefScanner(instance, db, refs.Resources, refs.Prefabs);

                List<ExportRoot> seeds = [];
                ExportDriver.ContentRoots(project, context.Plugins,
                    export.Shared.Preset.Platform, seeds);
                ExportDriver.ExpandReachableRoots(project, seeds, ContentAdapter,
                    export.Shared.ContentReach);
                export.Shared.ContentReachValid = true;
            }

            export.Phase = ExportPhase.Running;
            SubmitExportJob(export.Shared);
            return OperationStep.NotYet;
        }

        // Running.
        if (!export.Shared.JobDone)
        {
            return TimedOut(export.Started)
                ? FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                    $"export of preset '{request.Preset!.Name}' did not finish within {(long)m_seams.TimeoutSeconds} s"))
                : OperationStep.NotYet;
        }

        if (!export.Shared.JobOk)
        {
            return FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                $"export of preset '{request.Preset!.Name}' failed - read log_read (category Export/Cook) for the failing step"));
        }

        export.Shared.Result.CopyTo(outResult);
        return OperationStep.Finished;
    }

    private static OperationStep FailStep(StringBuilder outError, string message)
    {
        _ = outError.Clear().Append(message);
        return OperationStep.Failed;
    }

    private static long Milliseconds(long since) =>
        (Stopwatch.GetTimestamp() - since) * 1000 / Stopwatch.Frequency;

    private bool TimedOut(long startedTicks) =>
        ((double)(Stopwatch.GetTimestamp() - startedTicks) / Stopwatch.Frequency)
            > m_seams.TimeoutSeconds;

    /// The one shape the main thread steps share: the gate waited on, with the timeout's message.
    private OperationStep Waiting(ToolCall toolCall, StringBuilder outError, string timedOut)
    {
        toolCall.State ??= new CreateWait();
        return TimedOut(((CreateWait)toolCall.State).Started)
            ? FailStep(outError, timedOut)
            : OperationStep.NotYet;
    }

    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    private void BeginCook(CookWait wait, bool force)
    {
        wait.SinceRevision = m_seams.Cook!.Revision;
        wait.StartedTicks = Stopwatch.GetTimestamp();

        // Remembered by the service if one is in flight.
        m_seams.Cook.RequestCook(force);
    }

    /// Finished, still cooking (NotYet), or Failed once the wait outlives the timeout.
    private OperationStep PollCook(CookWait wait, StringBuilder outError)
    {
        if ((m_seams.Cook!.Revision > wait.SinceRevision) && m_seams.Cook.IsIdle)
        {
            return OperationStep.Finished;
        }

        if (TimedOut(wait.StartedTicks))
        {
            return FailStep(outError, string.Create(CultureInfo.InvariantCulture,
                $"the cook did not finish within {(long)m_seams.TimeoutSeconds} s - read log_read (category Cook) for where it stands"));
        }

        return OperationStep.NotYet;
    }

    private void SubmitImportFlush(ImportShared shared, string source)
    {
        shared.JobDone = false;
        _ = m_seams.Tasks!.Submit(string.Create(CultureInfo.InvariantCulture,
                $"Writing {ImportPaths.FileNameOf(source)}"),
            task =>
            {
                // Pure mount IO on the worker; the build lane keeps cooks out meanwhile.
                Result result = Result.Ok;
                long started = Stopwatch.GetTimestamp();
                List<DeferredImportWrite> writes = shared.Writes;
                for (int i = 0; i < writes.Count; i++)
                {
                    task.SetStep(writes[i].Label, i + 1, writes.Count);
                    task.SetFraction((float)i / writes.Count);
                    Result written = writes[i].Execute();
                    if (written.IsError)
                    {
                        GlobalLogger.Log(LogLevel.Error,
                            $"Import: '{ImportPaths.FileNameOf(source)}': deferred write failed: '{writes[i].Label}'");
                        result = written;
                    }
                }

                shared.FlushMs = Milliseconds(started);
                return result;
            },
            result =>
            {
                shared.JobOk = result.IsOk;
                shared.JobDone = true;
            }, m_seams.Lane);
    }

    [RequiresUnreferencedCode("An import records its options by reflection.")]
    private OperationStep FinishImport(ImportState import, ImportOutcome outOutcome,
        ImportOptions? options)
    {
        import.Outcome.FlushMs = import.Shared.FlushMs;
        import.Outcome.CopyTo(outOutcome);

        // Every write has landed: the import is whole, so what follows an import runs now, its
        // settings recorded first (a reimport starts from them).
        Instance? primary = m_seams.Project?.SourceDb.GetInstance(outOutcome.Id);
        if (primary != null)
        {
            ImportPaths.RecordImportSettings(primary, options);
            m_seams.OnImported?.Invoke(primary, options);
        }

        return OperationStep.Finished;
    }

    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    private void SubmitExportJob(ExportShared shared)
    {
        shared.JobDone = false;
        EditorProject project = m_seams.Project!;
        BuilderRegistry builders = m_seams.Builders!;
        string playerDir = m_seams.PlayerDir;
        string templatesRoot = m_seams.TemplatesRoot;
        string dataRoot = m_seams.DataRoot;
        ExportPluginServices? hooks = m_seams.Context?.ExportHooks;
        Runtime.PluginHost? plugins = m_seams.Context?.Plugins;
        _ = m_seams.Tasks!.Submit(string.Create(CultureInfo.InvariantCulture,
                $"Export {shared.Preset.Name}"),
            task =>
            {
                TemplateRegistry templates = new TemplateRegistry();
                templates.Refresh(templatesRoot, playerDir);
                void OnProgress(string step, float fraction)
                {
                    task.SetStep(step);
                    task.SetFraction(fraction);
                }

                // The cook already ran through the cook service (cook false); the scene streams and
                // the reachable set were computed on the main thread.
                return ExportDriver.ExportOne(project, shared.Preset, templates, builders,
                    shared.OutRoot, dataRoot, false, shared.Result, OnProgress, false,
                    shared.SceneStreams, null,
                    shared.ReachableValid ? shared.ReachableRoots : null, hooks, plugins, false,
                    shared.ContentReachValid ? shared.ContentReach : null,
                    new PublishedPlayer());
            },
            result =>
            {
                shared.JobOk = result.IsOk;
                shared.JobDone = true;
            }, m_seams.Lane);
    }

    /// A cook requested and awaited: finished once the service's revision has moved past the one
    /// seen at the request and the service is idle again (a request that arrived mid cook is
    /// remembered by the service and lands one cook later).
    private sealed class CookWait
    {
        public ulong SinceRevision;

        public long StartedTicks;
    }

    /// The state an import job shares with the callbacks it hands the job service.
    private sealed class ImportShared
    {
        /// The worker's payload, alive through the flush: the writes borrow from it.
        public object? Prepared;

        /// Worker written before completion, main read after it.
        public long PrepareMs;

        public long FlushMs;

        /// Set on the main thread by the job's completion.
        public bool JobDone;

        public bool JobOk = true;

        public List<DeferredImportWrite> Writes { get; } = [];
    }

    /// One import call's progress.
    private sealed class ImportState
    {
        public ImportPhase Phase = ImportPhase.Placing;

        public long Started = Stopwatch.GetTimestamp();

        public ImportShared Shared { get; } = new ImportShared();

        public ImportOutcome Outcome { get; } = new ImportOutcome();
    }

    private sealed class ExportShared
    {
        public string OutRoot = string.Empty;

        public bool ReachableValid;

        /// A preset that does not prune, with plugin content: the reach a plugin's content ships
        /// by.
        public bool ContentReachValid;

        public bool JobDone;

        public bool JobOk = true;

        public ExportPreset Preset { get; } = new ExportPreset();

        public Dictionary<Guid, List<byte>> SceneStreams { get; } = [];

        public List<Guid> ReachableRoots { get; } = [];

        public List<Guid> ContentReach { get; } = [];

        public ExportResult Result { get; } = new ExportResult();
    }

    /// One export call's progress.
    private sealed class ExportState
    {
        public ExportPhase Phase = ExportPhase.Cooking;

        public long Started = Stopwatch.GetTimestamp();

        public CookWait Cook { get; } = new CookWait();

        public ExportShared Shared { get; } = new ExportShared();
    }

    /// A creation waiting on the cook gate: when it first waited.
    private sealed class CreateWait
    {
        public long Started = Stopwatch.GetTimestamp();
    }
}
