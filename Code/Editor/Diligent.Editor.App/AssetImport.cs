using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Pipeline.Importer;

using CoreAsset = Diligent.Pipeline.Core.Asset;

namespace Diligent.Editor.App;

// Importing files into the project: one import of one file or many (a drop, Import...), into one
// group. Each file gets the importers that take its extension (one no importer takes is said and
// left out), the first chosen; its options; and its review plan, what the import would create, each
// resource kept or not and named (described at once by a light importer, after reading the file on a
// worker by a heavy one, its previous import's choices in that group laid over it). The import waits
// until every file kept is read and described, saying why; then each is imported (its bulk writes
// flushed on a worker), the editor is told, and the group's assets are cooked. Nothing changes the
// databases while a cook reads them: an import waits for it, saying so. The group is held by its
// picker key and found again when it is used, so one deleted meanwhile is never reached. A name
// another asset holds (ImportPaths.FindImportClash) is said on the file: one of another type must be
// renamed; another file's of its type is replaced or kept beside as the user chooses. The import
// window is its view.

/// What an AssetImport works over.
public sealed class AssetImportServices
{
    /// The project, its importers, and where what happened is said. Borrowed.
    public EditorContext? Context;

    /// The cook an import waits for and asks of; null: nothing waits (a test). Borrowed.
    public EditorCookService? Cook;

    /// Where a heavy file is read and an import's bulk writes are flushed, and on which lane (the
    /// context's build lane); null: everything on this thread (a test). Borrowed.
    public TaskPool? Tasks;

    public TaskLane Lane = TaskLane.Shared;
}

public sealed class AssetImport
{
    private readonly AssetImportServices m_services;

    public AssetImport(AssetImportServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    public enum FileState
    {
        /// A heavy importer reads it on a worker.
        Reading,

        /// Described: its plan is what the import would create.
        Ready,

        /// It could not be read.
        Failed,
    }

    /// The open project's source content, whose groups an import goes in (the import window's group
    /// picker lists them); null with no project.
    public ContentDatabase? Sources => Context.Project?.SourceDb;

    private EditorContext Context => m_services.Context!;

    /// Whether `session` needs no review: one file whose one importer has no options and plans
    /// nothing (a script, a UI document), imported at once.
    [RequiresUnreferencedCode("Reaches ImportOptions.HasSettings, which reflects; see open question 6.")]
    public static bool NeedsNoReview(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Files.Count != 1)
        {
            return false;
        }

        File file = session.Files[0];
        if ((file.State != FileState.Ready) || !file.Plan.IsEmpty || (file.Options == null)
            || (file.Importers.Count != 1))
        {
            return false;
        }

        ImportClash clash = new ImportClash();
        ClashOf(session, file, clash);
        return !file.Options.HasSettings()
            && ImportPaths.ImportClashAllows(clash, ImportConflictChoice.Refuse);
    }

    /// The name clash a file's import would meet in the session's group under its plan's names,
    /// into `outClash` (none while it is being read).
    public static void ClashOf(Session session, File file, ImportClash outClash)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(outClash);
        outClash.Clear();
        if ((file.State != FileState.Ready) || (file.Importer == null)
            || (session.FindGroup == null))
        {
            return;
        }

        Group? group = session.FindGroup();
        if (group != null)
        {
            file.Importer.FindClash(group, file.Path, file.Plan, session.LedgerPath, outClash);
        }
    }

    /// How the import's group is named to the user, "Content" or its path.
    public static string ShownGroup(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);

        // The key is the top's name, or that, a slash and the group's path (GroupPicker.KeyOf).
        string key = session.GroupKey;
        return (key.Length > GroupPicker.Top.Length)
            ? key[(GroupPicker.Top.Length + 1)..]
            : key;
    }

    /// Whether the import can run now, what it does appended to `outWhy`; when not, why (a file
    /// still being read, one that failed, nothing kept).
    public static bool CanImport(Session session, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(outWhy);
        int kept = 0;
        foreach (File file in session.Files)
        {
            if (!file.Kept)
            {
                continue;
            }

            kept++;
            if (file.State == FileState.Reading)
            {
                _ = outWhy.Append(CultureInfo.InvariantCulture, $"Reading {file.Name}...");
                return false;
            }

            if (file.State == FileState.Failed)
            {
                _ = outWhy.Append(CultureInfo.InvariantCulture,
                    $"{file.Name} could not be read: leave it out.");
                return false;
            }

            ImportClash clash = new ImportClash();
            ClashOf(session, file, clash);
            if (!ImportPaths.ImportClashAllows(clash, file.OnConflict))
            {
                _ = outWhy.Append(ImportPaths.DescribeImportClash(clash));
                return false;
            }
        }

        if (kept == 0)
        {
            _ = outWhy.Append("No file is kept.");
            return false;
        }

        string into = ShownGroup(session);
        _ = (session.Files.Count == 1)
            ? outWhy.Append(CultureInfo.InvariantCulture, $"Into {into}.")
            : outWhy.Append(CultureInfo.InvariantCulture,
                $"{kept} of {session.Files.Count} files into {into}.");
        return true;
    }

    /// An import of `paths` into `into`: each file with the importers that take it (one none takes
    /// is said and left out), each described or being read, its settings starting from `settings`
    /// when given (as an earlier import recorded them). Null when none is left.
    [RequiresUnreferencedCode("Reaches AssetImport.Describe, which reflects; see open question 6.")]
    public Session? Begin(IReadOnlyList<string> paths, Group into, string settings = "")
    {
        ArgumentNullException.ThrowIfNull(paths);
        Session session = new Session
        {
            GroupKey = GroupPicker.KeyOf(into),
        };
        session.FindGroup = () => GroupOf(session);
        EditorProject? project = Context.Project;
        if (project != null)
        {
            session.LedgerPath = ImportPaths.ImportLedgerPath(project.CacheRoot());
        }

        foreach (string path in paths)
        {
            File file = new File();
            Context.Importers.FindAllFor(ImportPaths.ExtensionLower(path), file.Importers);
            if (file.Importers.Count == 0)
            {
                Context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                    $"Nothing imports {new string(ImportPaths.FileNameOf(path))}."));
                continue;
            }

            file.Path = path;
            file.Settings = settings;
            session.Files.Add(file);
        }

        if (session.Files.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < session.Files.Count; i++)
        {
            Describe(session, i);
        }

        return session;
    }

    /// Finds what reimporting asset `id` takes, into `outFound`; false, with why in `outWhy`, when
    /// it cannot be: no such asset, an asset made from no file of its own (a model's mesh: reimport
    /// its model), or a file nothing imports.
    public bool FindReimport(Guid id, Reimport outFound, out string outWhy)
    {
        ArgumentNullException.ThrowIfNull(outFound);
        outWhy = string.Empty;
        EditorProject? project = Context.Project;
        Instance? instance = project?.SourceDb.GetInstance(id);
        if (instance == null)
        {
            outWhy = "There is no such asset.";
            return false;
        }

        if ((instance.ReadObject() is not CoreAsset asset) || asset.FileName.IsEmpty)
        {
            outWhy = string.Create(CultureInfo.InvariantCulture,
                $"{instance.Name} was not imported from a file of its own.");
            return false;
        }

        string sourcesName = asset.FileName.Value;
        string ledger = ImportPaths.ImportLedgerPath(project!.CacheRoot());
        string origin = ImportPaths.ImportOriginOf(ledger, sourcesName);
        outFound.Path = ((origin.Length > 0) && FileSystem.FileExists(origin))
            ? origin
            : project.SourceFile(sourcesName);
        if (!FileSystem.FileExists(outFound.Path))
        {
            outWhy = string.Create(CultureInfo.InvariantCulture,
                $"Its file, {sourcesName}, is missing.");
            return false;
        }

        List<IFileImporter> importers = [];
        Context.Importers.FindAllFor(ImportPaths.ExtensionLower(outFound.Path), importers);
        if (importers.Count == 0)
        {
            outWhy = string.Create(CultureInfo.InvariantCulture,
                $"Nothing imports {new string(ImportPaths.FileNameOf(outFound.Path))}.");
            return false;
        }

        outFound.Group = instance.OwningGroup;
        if (importers[0].ImportsIntoItsOwnGroup && (outFound.Group?.Parent != null))
        {
            outFound.Group = outFound.Group.Parent;
        }

        outFound.Settings = ImportPaths.RecordedImportSettings(instance);
        return true;
    }

    /// Starts a reimport of asset `id`: its file, into its group, its settings as its import
    /// recorded them and its choices as it made them. Null, with why in `outWhy`, when it cannot
    /// be.
    [RequiresUnreferencedCode("Reaches AssetImport.Begin, which reflects; see open question 6.")]
    public Session? BeginReimport(Guid id, out string outWhy)
    {
        Reimport found = new Reimport();
        if (!FindReimport(id, found, out outWhy))
        {
            return null;
        }

        Session? session = Begin([found.Path], found.Group!, found.Settings);
        if (session == null)
        {
            outWhy = string.Create(CultureInfo.InvariantCulture,
                $"Nothing imports {new string(ImportPaths.FileNameOf(found.Path))}.");
        }

        return session;
    }

    /// Chooses another importer for a file: its options anew, described again.
    [RequiresUnreferencedCode("Reaches AssetImport.Describe, which reflects; see open question 6.")]
    public void SetImporter(Session session, int fileIndex, int importerIndex)
    {
        ArgumentNullException.ThrowIfNull(session);
        if ((fileIndex >= session.Files.Count)
            || (importerIndex >= session.Files[fileIndex].Importers.Count)
            || (session.Files[fileIndex].ImporterIndex == importerIndex))
        {
            return;
        }

        session.Files[fileIndex].ImporterIndex = importerIndex;
        Describe(session, fileIndex);
    }

    /// Moves the import to another group: a previous import's choices there laid over each plan.
    public void SetGroup(Session session, Group group)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.GroupKey = GroupPicker.KeyOf(group);
        foreach (File file in session.Files)
        {
            if ((file.State == FileState.Ready) && (file.Importer != null))
            {
                LayStoredOver(session, file);
            }
        }
    }

    /// The group the import goes in, found by its key; null when it is gone (or no project is
    /// open).
    public Group? GroupOf(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ContentDatabase? sources = Sources;
        return (sources != null) ? GroupPicker.Find(sources, session.GroupKey) : null;
    }

    /// Imports every file kept, each under its plan as chosen; false when it cannot (yet, or
    /// again), the group gone said.
    [RequiresUnreferencedCode("Reaches AssetImport.ImportOne, which reflects; see open question 6.")]
    public bool Commit(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Committed || !CanImport(session, new StringBuilder()))
        {
            return false;
        }

        if (GroupOf(session) == null)
        {
            Context.Notify(NoticeKind.Warning,
                "The group the import goes in is gone: choose another.");
            return false;
        }

        session.Committed = true;
        foreach (File file in session.Files)
        {
            if (!file.Kept)
            {
                continue;
            }

            Pending pending = new Pending
            {
                Path = file.Path,
                Importer = file.Importer,
                GroupKey = session.GroupKey,
                OnConflict = file.OnConflict,
                LedgerPath = session.LedgerPath,

                // The options and what was read go with the import, the plan's choices on the
                // options.
                Options = file.Options,
                Prepared = file.Prepared,
            };
            file.Options = null;
            pending.Options!.Selection.CopyFrom(file.Plan);
            file.Prepared = null;
            ImportOne(pending);
        }

        return true;
    }

    /// Describes file `index` again with its settings as they are now (one changed: a model without
    /// textures makes none), keeping what was read and the choices made on its plan.
    public void RefreshPlan(Session session, int index)
    {
        ArgumentNullException.ThrowIfNull(session);
        if ((index < 0) || (index >= session.Files.Count))
        {
            return;
        }

        File file = session.Files[index];
        IFileImporter? importer = file.Importer;
        if ((importer == null) || (file.State != FileState.Ready))
        {
            return;
        }

        ImportPlan chosen = new ImportPlan();
        chosen.CopyFrom(file.Plan);
        file.Plan.Entries.Clear();
        importer.DescribeImport(file.Path, file.Options, file.Prepared, file.Plan);
        LayStoredOver(session, file);

        // What was chosen here wins.
        file.Plan.MergeStoredSelection(chosen);
    }

    /// What follows any finished import (this one's, or an agent's asset_import): the editor told
    /// (its import listeners, a model's prefab among them), and the assets of the primary's group,
    /// all the way down, cooked: a re-import of the same bytes copies nothing a watcher would
    /// notice, so without it what was made would stay uncooked. `options` null is the importer's
    /// defaults.
    public void AfterImport(Instance primary, ImportOptions? options)
    {
        ArgumentNullException.ThrowIfNull(primary);
        Context.NotifyImported(primary, options);
        if (m_services.Cook == null)
        {
            return;
        }

        List<Guid> ids = [];
        AssetOperations.CollectAssets(primary.OwningGroup!, ids);
        m_services.Cook.RequestCookFor([.. ids], false);
    }

    // A previous import's choices in the session's group, laid over the file's plan.
    private void LayStoredOver(Session session, File file)
    {
        Group? group = GroupOf(session);
        if (group == null)
        {
            return;
        }

        ImportPlan stored = new ImportPlan();
        file.Importer!.StoredSelection(group, file.Path, stored);
        file.Plan.MergeStoredSelection(stored);
    }

    // A file described at once (a light importer), or read on a worker first (a heavy one).
    [RequiresUnreferencedCode("Reaches ImportOptions.ReadSettingsText, which reflects; see open question 6.")]
    private void Describe(Session session, int index)
    {
        File file = session.Files[index];
        IFileImporter importer = file.Importer!;

        // A bare one carries the plan's choices.
        file.Options = importer.CreateOptions() ?? new ImportOptions();

        // As the importer chooses for this file.
        importer.InitializeOptions(file.Path, file.Options);
        if (file.Settings.Length > 0)
        {
            // Then as it was imported before.
            file.Options.ReadSettingsText(file.Settings);
        }

        file.Prepared = null;
        file.Plan.Entries.Clear();
        ulong generation = ++file.Generation;
        if (!importer.WantsWorkerPrepare || (m_services.Tasks == null))
        {
            importer.DescribeImport(file.Path, file.Options, null, file.Plan);
            LayStoredOver(session, file);
            file.State = FileState.Ready;
            return;
        }

        file.State = FileState.Reading;
        string path = file.Path;
        ReadSlot slot = new ReadSlot();
        _ = m_services.Tasks.Submit(string.Create(CultureInfo.InvariantCulture,
            $"Reading {file.Name}"),
            task =>
            {
                task.SetStep("loading and decoding", 1, 2);
                slot.Value = importer.PrepareOnWorker(path);
                return (slot.Value != null)
                    ? Result.Ok
                    : Result.Fail(ErrorCode.InvalidArgument);
            },
            result =>
            {
                if (session.Closed || (index >= session.Files.Count)
                    || (session.Files[index].Generation != generation))
                {
                    // The window went, or another importer was chosen meanwhile: the read goes.
                    return;
                }

                File read = session.Files[index];
                if (result.IsError)
                {
                    read.State = FileState.Failed;
                    read.Kept = false;
                    Context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                        $"{read.Name} could not be read (see the Console)."));
                }
                else
                {
                    read.Prepared = slot.Value;
                    slot.Value = null;
                    read.Importer!.DescribeImport(read.Path, read.Options, read.Prepared,
                        read.Plan);
                    LayStoredOver(session, read);
                    read.State = FileState.Ready;
                }

                session.OnChanged?.Invoke(index);
            }, m_services.Lane);
    }

    // One file into its group, found again by its key: waiting for a cook; its bulk writes flushed
    // on a worker.
    [RequiresUnreferencedCode("Reaches AssetImport.Finish, which reflects; see open question 6.")]
    private void ImportOne(Pending pending)
    {
        EditorProject? project = Context.Project;
        if (project == null)
        {
            return;
        }

        if ((m_services.Cook != null) && m_services.Cook.MutationLocked)
        {
            m_services.Cook.RunWhenIdle(() => ImportOne(pending));
            Context.Notify(NoticeKind.Info, "The import waits for the cook to finish.");
            return;
        }

        string name = new string(ImportPaths.FileNameOf(pending.Path));
        Group? group = GroupPicker.Find(project.SourceDb, pending.GroupKey);
        if (group == null)
        {
            Context.Notify(NoticeKind.Warning, string.Create(CultureInfo.InvariantCulture,
                $"{name} was not imported: its group is gone."));
            return;
        }

        long started = Stopwatch.GetTimestamp();
        ImportContext context = new ImportContext(project.SourcesMount)
        {
            OnConflict = pending.OnConflict,
            LedgerPath = pending.LedgerPath,
        };
        Result<Instance> imported = pending.Importer!.Import(pending.Path, context, group,
            pending.Options, pending.Prepared,
            (m_services.Tasks != null) ? pending.Writes : null);
        long milliseconds = (Stopwatch.GetTimestamp() - started) * 1000 / Stopwatch.Frequency;
        GlobalLogger.Log(LogLevel.Information,
            $"Import: '{name}': {milliseconds} ms on the main thread, "
            + $"{pending.Writes.Count} deferred write(s)");
        if (!imported.TryGetValue(out Instance? primary) || (primary == null))
        {
            Context.Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"{name} could not be imported (see the Console)."));
            return;
        }

        if ((pending.Writes.Count == 0) || (m_services.Tasks == null))
        {
            Finish(primary, pending);
            return;
        }

        // The bulk writes on a worker (pure file IO; the job keeps cooks out), what was read kept
        // alive with the pending import for the writes that borrow from it.
        Guid primaryId = primary.Id;
        _ = m_services.Tasks.Submit(string.Create(CultureInfo.InvariantCulture,
            $"Writing {name}"),
            task =>
            {
                Result result = Result.Ok;
                List<DeferredImportWrite> writes = pending.Writes;
                for (int i = 0; i < writes.Count; i++)
                {
                    task.SetStep(writes[i].Label, i + 1, writes.Count);
                    task.SetFraction((float)i / writes.Count);
                    Result one = writes[i].Execute();
                    if (one.IsError)
                    {
                        GlobalLogger.Log(LogLevel.Error,
                            $"Import: a deferred write failed: '{writes[i].Label}'");
                        result = one;
                    }
                }

                return result;
            },
            result =>
            {
                Instance? written = Context.Project?.SourceDb.GetInstance(primaryId);
                if (result.IsError || (written == null))
                {
                    Context.Notify(NoticeKind.Error,
                        "The import's data could not be written (see the Console).");
                    return;
                }

                Finish(written, pending);
            }, m_services.Lane);
    }

    // Said, then what follows any import.
    [RequiresUnreferencedCode("Reaches ImportPaths.RecordImportSettings, which reflects; see open question 6.")]
    private void Finish(Instance primary, Pending pending)
    {
        // A reimport starts from them.
        ImportPaths.RecordImportSettings(primary, pending.Options);
        Context.Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
            $"Imported {primary.Name} ({pending.Importer!.Label})."));
        AfterImport(primary, pending.Options);
    }

    /// One file of an import.
    public sealed class File
    {
        public string Path = string.Empty;

        /// The one chosen.
        public int ImporterIndex;

        /// Its options, a bare set when its importer has none: they carry the plan's choices.
        public ImportOptions? Options;

        /// What a worker read, for the import.
        public object? Prepared;

        /// In the import.
        public bool Kept = true;

        public FileState State = FileState.Reading;

        /// Bumped by each describe: a read for an importer since replaced is let go.
        public ulong Generation;

        /// What it does over another file's asset of its type under its name (ClashOf): Refuse
        /// until the user chooses.
        public ImportConflictChoice OnConflict = ImportConflictChoice.Refuse;

        /// Settings to start from, as an earlier import recorded them (a reimport); empty: none.
        public string Settings = string.Empty;

        /// Those that take its extension, in the registry's order. Borrowed: the registry owns
        /// them.
        public List<IFileImporter> Importers { get; } = [];

        /// What it would create, each resource kept and named.
        public ImportPlan Plan { get; } = new ImportPlan();

        public IFileImporter? Importer =>
            (ImporterIndex < Importers.Count) ? Importers[ImporterIndex] : null;

        public string Name => new string(ImportPaths.FileNameOf(Path));
    }

    /// One import: its files and the group they go in. The Beef counted the window's and a worker
    /// read's references; the collector keeps it while either holds it.
    public sealed class Session
    {
        /// Where they go, by its group picker key ("Content", "Content/Town").
        public string GroupKey = string.Empty;

        /// A file's state or plan changed (a worker's read arrived): its view shows it again.
        public System.Action<int>? OnChanged;

        /// The window went: a read that arrives after is let go.
        public bool Closed;

        /// Imported: what the files' options and reads held went with the import, so it runs once.
        public bool Committed;

        /// The project's import ledger (ImportPaths.ImportLedgerPath).
        public string LedgerPath = string.Empty;

        /// The group they go in found again (AssetImport.GroupOf), for the clash check.
        public Func<Group?>? FindGroup;

        public List<File> Files { get; } = [];
    }

    /// What reimporting an asset takes: the file it came from (the OS file the ledger names, while
    /// it is there, else its copy in Sources/), the group the import goes in, and the settings its
    /// import recorded.
    public sealed class Reimport
    {
        public string Path = string.Empty;

        /// Borrowed: the project's.
        public Group? Group;

        public string Settings = string.Empty;
    }

    /// One file's import under way: what it needs, taken from its session's file, alive across a
    /// wait for the cook and through the flush of its bulk writes, which borrow from what was read.
    private sealed class Pending
    {
        public string Path = string.Empty;

        /// Borrowed: the registry owns it.
        public IFileImporter? Importer;

        public ImportOptions? Options;

        public object? Prepared;

        public string GroupKey = string.Empty;

        public ImportConflictChoice OnConflict = ImportConflictChoice.Refuse;

        public string LedgerPath = string.Empty;

        public List<DeferredImportWrite> Writes { get; } = [];
    }

    /// What a worker read, handed from the job to its completion.
    private sealed class ReadSlot
    {
        public object? Value;
    }
}
