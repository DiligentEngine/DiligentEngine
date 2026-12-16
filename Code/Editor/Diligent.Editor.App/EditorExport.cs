using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.App;

/// What an EditorExport works over. The services are borrowed for its life; the strings and the
/// callbacks are its own.
public sealed class EditorExportServices
{
    /// Where it says what happened (Notify, SetStatus), and the scene stager and reference scanner,
    /// when wired.
    public EditorContext? Context;

    public EditorCookService? Cook;

    /// The pool and lane the export runs on (the context's build lane). Borrowed.
    public TaskPool? Tasks;

    public TaskLane Lane = TaskLane.Shared;

    public BuilderRegistry? Builders;

    /// The per-user editor settings: the templates root override. Null reads as no override.
    public SettingsStore? UserSettings;

    /// The engine data root; the shader cook reads &lt;DataRoot&gt;/Shaders.
    public string DataRoot = string.Empty;

    /// The export was written to `folder` (the application offers to open it).
    public System.Action<string>? OnExported { get; set; }

    /// Asks the user for a name or a secret (the keystore's password an Android export signs with).
    /// Null asks nothing.
    public System.Action<NameRequest>? AskName { get; set; }
}

/// Project &gt; Export, out of the application: the same ExportOne and ExportAll the export CLI
/// calls, in two phases so the UI never freezes. An export asked for waits for a background cook
/// through the cook service; once it is done the scenes' text sources are transcoded to the wire and,
/// when a preset prunes to what is reachable, the reachable closure found, both on the main thread
/// (they load scenes), then the cook-free pack, stage and player copy run as a job, reader-only. It
/// also keeps the presets the Export dialog edits, finds the templates (the user's override, else the
/// environment's, else the user data's) and reports the resource manager's live products to the log.
///
/// The running job reads this object's scene streams and presets, so the owner shuts the job service
/// down, or stops pumping it, before this goes.
public sealed class EditorExport
{
    private readonly EditorExportServices m_services;

    private readonly Pending m_pending = new Pending();

    /// Backs the Export dialog.
    private readonly ExportPresetsController m_presetsController = new ExportPresetsController();

    /// The running job's transcoded scenes.
    private readonly Dictionary<Guid, List<byte>> m_sceneStreams = [];

    /// The running job's presets, loaded on the main thread.
    private readonly ExportPresetSet m_presets = new ExportPresetSet();

    /// The running job's reachable closure.
    private readonly List<Guid> m_reachableRoots = [];

    /// Borrowed: the session's.
    private EditorProject? m_project;

    /// True when the pre-scan ran; otherwise no pruning this run.
    private bool m_reachableValid;

    /// The running job's reach for presets that do not prune, in a project with plugin content.
    private readonly List<Guid> m_contentReach = [];
    private bool m_contentReachValid;

    public EditorExport(EditorExportServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        m_services = services;
    }

    /// An export asked for and not yet handed to the jobs.
    public bool IsPending => m_pending.Active;

    /// The presets the Export dialog edits; SavePresets writes them to the project.
    public ExportPresetsController Presets => m_presetsController;

    /// The resource manager's live products by type, to the log (Project &gt; Report Resource
    /// Memory); null, with no project open, is a line saying so.
    public static void ReportResourceMemory(ResourceManager? resources)
    {
        if (resources == null)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: resource report: no resource manager (no project open)");
            return;
        }

        List<LiveProductRow> rows = [];
        resources.ReportLiveProducts(rows);
        int totalLive = 0;
        int totalUnreferenced = 0;
        foreach (LiveProductRow row in rows)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Editor: resource report: type {row.ProductTypeId:X}: live {row.Live}, pending {row.Pending}, failed {row.Failed}, unreferenced {row.Unreferenced}");
            totalLive += row.Live;
            totalUnreferenced += row.Unreferenced;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Editor: resource report: {totalLive} live products total, {totalUnreferenced} unreferenced (cache-only, what a purge would release)");
    }

    /// The project it exports (null between projects), its presets read from it (its
    /// export_presets.xml, else the default one), as the old editor read them when its Export dialog
    /// opened: they were saved and never read back, so a restart lost them.
    public void SetProject(EditorProject? project)
    {
        m_project = project;
        if (m_project == null)
        {
            return;
        }

        m_presetsController.Load(new NativeFileSystem(m_project.Directory));
    }

    /// Exports `presetName`, or every preset when `all`: a background cook first, then the job,
    /// which Pump submits once the cook is done.
    [RequiresUnreferencedCode("The editor's parts read types by reflection.")]
    public void Run(string presetName, bool all)
    {
        EditorContext context = m_services.Context!;
        if (m_project == null)
        {
            context.Notify(NoticeKind.Info, "Open a project first.");
            return;
        }

        if (m_services.Tasks!.IsLaneBusy(m_services.Lane) || m_pending.Active)
        {
            context.Notify(NoticeKind.Info, "An export is already in progress.");
            return;
        }

        // An Android app signed with a release keystore needs its password, which no preset holds:
        // asked for here when the environment lacks it, and kept in this editor's environment,
        // where the export's Gradle build reads it, until the editor closes.
        if (NeedsKeystorePassword(presetName, all) && (m_services.AskName != null))
        {
            NameRequest request = new NameRequest
            {
                Title = "Keystore Password",
                Accept = "Export",
                Secret = true,
            };
            request.Refusal = (text, outWhy) =>
            {
                if (text.Length == 0)
                {
                    _ = outWhy.Append("Type the keystore's password.");
                }
            };
            request.Describe = (text, outText) => _ = outText.Append(
                "Signs the Android app; kept until the editor closes, never saved.");
            request.Accepted = password =>
            {
                Environment.SetEnvironmentVariable(ExportAndroid.StorePasswordVariable,
                    password);
                Run(presetName, all);
            };
            m_services.AskName(request);
            return;
        }

        m_pending.PresetName = presetName;
        m_pending.All = all;
        m_pending.WaitingCook = true;
        m_pending.Active = true;
        m_pending.CookRevision = m_services.Cook!.Revision;
        m_pending.Failed = 0;
        m_pending.Unreadable = 0;
        context.Notify(NoticeKind.Info, "Cooking before export...");

        // The safe background cook; Pump submits the job after it.
        m_services.Cook.RequestCook();
    }

    /// Whether the export of `presetName` (or every preset) signs an Android app with a keystore
    /// whose password the environment does not give.
    public bool NeedsKeystorePassword(string presetName, bool all)
    {
        string? given = Environment.GetEnvironmentVariable(
            ExportAndroid.StorePasswordVariable);
        if (!string.IsNullOrEmpty(given))
        {
            return false;
        }

        ExportPresetSet presets = new ExportPresetSet();
        if (ExportPresetsFile.Load(new NativeFileSystem(m_project!.Directory), presets).IsError)
        {
            return false;
        }

        foreach (ExportPreset preset in presets.Presets)
        {
            if ((all || (preset.Name == presetName))
                && ExportAndroid.IsAndroidPlatform(preset.Platform)
                && (preset.AndroidKeystore.Length > 0))
            {
                return true;
            }
        }

        return false;
    }

    /// Each frame, after the cook service's Update: an export waiting on its cook goes to the jobs
    /// once the cook is done, and the cook it remembered after it too (IsIdle). A cook that left an
    /// asset failed or unread stops the export, with a notice: the game would ship without it.
    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    public void Pump()
    {
        if (!m_pending.Active || !m_pending.WaitingCook)
        {
            return;
        }

        EditorCookService cook = m_services.Cook!;

        // Each cook that finishes while the export waits is counted (Revision moves once a cook),
        // so a later, smaller cook does not hide what an earlier one failed.
        if (cook.Revision != m_pending.CookRevision)
        {
            m_pending.CookRevision = cook.Revision;
            m_pending.Failed += cook.LastCookSummary.Failed;
            m_pending.Unreadable += cook.LastCookSummary.Unreadable;
        }

        if (!cook.IsIdle)
        {
            return;
        }

        if ((m_pending.Failed > 0) || (m_pending.Unreadable > 0))
        {
            m_services.Context!.Notify(NoticeKind.Error,
                string.Create(CultureInfo.InvariantCulture,
                    $"Export stopped: {m_pending.Failed} asset(s) failed to cook and {m_pending.Unreadable} did not read; the Console names them. Fix or remove them, then export again."));
            m_pending.WaitingCook = false;
            m_pending.Active = false;
            return;
        }

        m_pending.WaitingCook = false;
        SubmitJob(m_pending.PresetName, m_pending.All);

        // The job owns it now.
        m_pending.Active = false;
    }

    /// The export templates root: the EditorExportSettings override when set, else the environment,
    /// else the user-data default, the same order as the CLI.
    public string TemplatesRoot()
    {
        string overrideRoot = m_services.UserSettings?.Find<EditorExportSettings>()?
            .TemplatesRoot ?? string.Empty;
        return ExportTemplates.ResolveRoot(overrideRoot);
    }

    /// The templates as the main thread sees them (the Export dialog's list): the host template
    /// beside this editor plus the bundles under the templates root.
    public void BuildTemplateRegistry(TemplateRegistry outRegistry)
    {
        ArgumentNullException.ThrowIfNull(outRegistry);
        outRegistry.Refresh(TemplatesRoot(),
            BuildLayout.PlayerDirectoryBeside(FileSystem.ExecutableDirectory));
    }

    /// Writes the dialog's presets to the project's export_presets.xml.
    public void SavePresets()
    {
        if (m_project == null)
        {
            return;
        }

        if (m_presetsController.Save(new NativeFileSystem(m_project.Directory)).IsError)
        {
            m_services.Context!.Notify(NoticeKind.Error,
                "Saving export presets FAILED (see console).");
        }
    }

    /// The absolute form of a path, resolved against the working directory: the project directory
    /// can be relative, but the folder reveal needs an absolute path.
    private static string Absolutize(string path) =>
        CorePath.IsAbsolute(path) ? path : CorePath.Join(FileSystem.CurrentDirectory, path);

    /// Does this run include a preset that prunes to reachable? Decides whether the main-thread
    /// reachability pre-scan is worth running.
    private bool AnyPresetPrunes(bool all, string presetName)
    {
        if (all)
        {
            foreach (ExportPreset p in m_presets.Presets)
            {
                if (p.PruneToReachable)
                {
                    return true;
                }
            }

            return false;
        }

        ExportPreset? found = m_presets.Find(presetName);
        return (found != null) && found.PruneToReachable;
    }

    /// Phase two: pack, stage and player as a background job, the cook having already run. File I/O
    /// only, no database mutation, so it is safe alongside the main thread's reads.
    [RequiresUnreferencedCode("An export cooks through the serializable registry.")]
    private void SubmitJob(string presetName, bool all)
    {
        EditorProject project = m_project!;
        BuilderRegistry builders = m_services.Builders!;
        EditorContext context = m_services.Context!;

        // The main-thread pre-pass: scene and prefab text sources transcode to the binary wire,
        // since the stager needs the scene subsystem. One export at a time, so the member map stays
        // valid for the job's lifetime.
        m_sceneStreams.Clear();
        if (context.SceneStreamStager != null)
        {
            ExportDriver.CollectSceneStreams(project.SourceDb.RootGroup,
                context.SceneStreamStager, m_sceneStreams);
        }

        // The presets load on the main thread: the pre-scan needs to know whether pruning is
        // requested, and the job reuses this copy.
        m_presets.Presets.Clear();
        if (ExportPresetsFile.Load(new NativeFileSystem(project.Directory), m_presets).IsError)
        {
            ExportPresetsFile.Defaults(m_presets);
        }

        // The main-thread reachability pre-scan: pruning needs the scene-to-asset edges, which means
        // loading scenes, unsafe off the main thread. When a preset prunes and the scene editor
        // supplied a scanner, the reachable closure expands now and the guid set goes to the job.
        // Without a scanner the job packs everything.
        m_reachableRoots.Clear();
        m_reachableValid = false;
        if (AnyPresetPrunes(all, presetName) && (context.SceneRefScanner != null))
        {
            void Adapter(Instance instance, ContentDatabase db, SceneReferences refs) =>
                _ = context.SceneRefScanner(instance, db, refs.Resources, refs.Prefabs);

            // One reachable set serves every preset the job exports, so it starts from the roots
            // of each pruning preset's platform (a plugin's assets go where it is enabled).
            List<ExportRoot> seeds = [];
            List<ExportRoot> platformRoots = [];
            foreach (ExportPreset p in m_presets.Presets)
            {
                if (!p.PruneToReachable || (!all && (p.Name != presetName)))
                {
                    continue;
                }

                ExportDriver.CollectExportRoots(project, context.Plugins, p.Platform,
                    platformRoots);
                foreach (ExportRoot root in platformRoots)
                {
                    bool known = false;
                    foreach (ExportRoot seen in seeds)
                    {
                        known = known || (seen.Id == root.Id);
                    }

                    if (!known)
                    {
                        seeds.Add(root);
                    }
                }

                platformRoots.Clear();
            }

            ExportDriver.ExpandReachableRoots(project, seeds, Adapter, m_reachableRoots);
            m_reachableValid = true;
        }

        List<Guid>? reachableRoots = m_reachableValid ? m_reachableRoots : null;

        // A preset that does not prune, in a project with plugin content, ships a plugin's content
        // only where the project's own reaches it: that reach is found here too, from the roots of
        // each such preset's platform.
        m_contentReach.Clear();
        m_contentReachValid = false;
        if ((project.PluginLinks.Count != 0) && (context.SceneRefScanner != null))
        {
            void ContentAdapter(Instance instance, ContentDatabase db, SceneReferences refs) =>
                _ = context.SceneRefScanner(instance, db, refs.Resources, refs.Prefabs);

            List<ExportRoot> seeds = [];
            List<ExportRoot> platformRoots = [];
            foreach (ExportPreset p in m_presets.Presets)
            {
                if (p.PruneToReachable || (!all && (p.Name != presetName)))
                {
                    continue;
                }

                ExportDriver.ContentRoots(project, context.Plugins, p.Platform, platformRoots);
                foreach (ExportRoot root in platformRoots)
                {
                    bool known = false;
                    foreach (ExportRoot seen in seeds)
                    {
                        known = known || (seen.Id == root.Id);
                    }

                    if (!known)
                    {
                        seeds.Add(root);
                    }
                }

                platformRoots.Clear();
            }

            if (seeds.Count != 0)
            {
                ExportDriver.ExpandReachableRoots(project, seeds, ContentAdapter, m_contentReach);
                m_contentReachValid = true;
            }
        }

        List<Guid>? contentReach = m_contentReachValid ? m_contentReach : null;
        ExportPresetSet presets = m_presets;
        Dictionary<Guid, List<byte>> sceneStreams = m_sceneStreams;
        ExportPluginServices? hooks = context.ExportHooks;
        Runtime.PluginHost? plugins = context.Plugins;

        // Resolved here, on the main thread (the templates root reads settings).
        string toolDir = FileSystem.ExecutableDirectory;
        string templatesRoot = TemplatesRoot();
        string dataRoot = m_services.DataRoot;
        string outRoot = Absolutize(CorePath.Join(project.Directory, ProjectLayout.DistDir));
        _ = m_services.Tasks!.Submit(all ? "Export All" : "Export",
            task =>
            {
                TemplateRegistry registry = new TemplateRegistry();
                registry.Refresh(templatesRoot,
                    BuildLayout.PlayerDirectoryBeside(toolDir));
                void OnProgress(string step, float fraction)
                {
                    task.SetStep(step);
                    task.SetFraction(fraction);
                }

                if (all)
                {
                    return ExportDriver.ExportAll(project, presets.Presets, registry, builders,
                        outRoot, dataRoot, false, OnProgress, false, sceneStreams, null,
                        reachableRoots, hooks, plugins, contentReach, new PublishedPlayer());
                }

                ExportPreset? preset = presets.Find(presetName);
                return (preset == null)
                    ? Result.Fail(ErrorCode.NotFound)
                    : ExportDriver.ExportOne(project, preset, registry, builders, outRoot,
                        dataRoot, false, null, OnProgress, false, sceneStreams, null,
                        reachableRoots, hooks, plugins, false, contentReach,
                        new PublishedPlayer());
            },

            // The main thread.
            result =>
            {
                if (result.IsError)
                {
                    m_services.Context!.Notify(NoticeKind.Error,
                        "Export failed (see Console).");
                    return;
                }

                m_services.Context!.SetStatus("Export complete.");
                m_services.OnExported?.Invoke(outRoot);
            }, m_services.Lane);
    }

    /// An export waiting on its pre-cook: Run records it, Pump submits the job once the cook
    /// finishes.
    private sealed class Pending
    {
        public string PresetName = string.Empty;

        public bool All;

        public bool WaitingCook;

        public bool Active;

        /// The cook service's Revision last counted.
        public ulong CookRevision;

        /// Items the cooks it waited on failed, and sources they could not read.
        public int Failed;

        public int Unreadable;
    }
}
