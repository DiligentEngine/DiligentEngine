namespace Diligent.Editor.App.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.DefaultApp;
using Diligent.Engine.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;
using Thread = System.Threading.Thread;

/// EditorSession, headless: no embedded runtime (its host and application stay null, and the
/// session skips the attach, the content database and the game UI's defaults), the real cook, job
/// and thumbnail services over a scratch project. An open with no project says why on the status
/// line; a scaffold makes one, seeded only when asked and only when this open made it; the context
/// holds the project's services from before the opened hook until after the closing one; a cook's
/// finish reaches the views after the thumbnails drop; the per-project store loads with the
/// project, saves on a favourite's change and on close, what the views captured into it included;
/// the dock's layout is captured into it each time it is written and before the views close, and a
/// project that opens takes its saved layout, else the default; a close is idempotent and runs on
/// disposal; the thumbnails' stage lives with a project over an embedded runtime's host, and only
/// then.
public class EditorSessionTests
{
    [Fact]
    public void AnOpenWithNoProjectSaysWhyAndSetsNothingUp()
    {
        using Bench bench = new Bench();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        Assert.False(session.Open(string.Empty));
        Assert.Equal("No project directory - pass one on the command line.", bench.Last);

        // A directory that is not there, no scaffold: said, and not made.
        string missing = bench.Scratch("scratch_editor_session_missing");
        Assert.False(session.Open(missing));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Failed to open project: {missing}"), bench.Last);
        Assert.False(FileSystem.DirectoryExists(missing));

        // An empty one: the same, and no manifest written into it.
        string empty = bench.Scratch("scratch_editor_session_empty");
        Assert.True(FileSystem.CreateDirectory(empty));
        Assert.False(session.Open(empty));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Failed to open project: {empty}"), bench.Last);
        Assert.Null(EditorProject.Open(empty));

        Assert.Equal(3, bench.Said.Count);
        Assert.Null(session.Project);
        Assert.Null(session.Store);
        Assert.Null(session.Resources);
        Assert.Null(bench.Context.Project);
        Assert.Null(bench.Context.ProjectEditorSettings);
        Assert.Null(bench.Context.Resources);
        Assert.False(bench.Cook.IsReady);
        Assert.Empty(bench.Events);
        Assert.Empty(bench.Projects.Entries.Entries);
    }

    /// Restamp, which the launcher's open gate asks for with --restamp, stamps an older engine's
    /// project with this engine as it opens; an open without it keeps the stamp it found.
    [Fact]
    public void ARestampedOpenStampsTheProjectWithThisEngine()
    {
        using Bench bench = new Bench();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;
        string directory = bench.Scratch("scratch_editor_session_restamp");
        Assert.True(ProjectScaffold.Create(directory, "Older").IsOk);
        string manifest = CorePath.Join(directory, "Project.xml");
        string text = System.IO.File.ReadAllText(manifest);
        System.IO.File.WriteAllText(manifest,
            text.Replace(EngineVersion.Version, "0.0.1", StringComparison.Ordinal));

        Assert.True(session.Open(directory));
        session.Close();
        Assert.Equal("0.0.1", Stamp(directory));

        Assert.True(session.Open(directory, new EditorSessionOpenOptions { Restamp = true }));
        session.Close();
        Assert.Equal(EngineVersion.Version, Stamp(directory));
    }

    /// A project made just before the open (the launcher's New Project applies the template, then
    /// starts the editor with --seed) is seeded when asked, having no default scene yet; opened
    /// again, with its default scene, it is not.
    [Fact]
    public void AProjectMadeBeforeTheOpenIsSeededWhenAsked()
    {
        using Bench bench = new Bench();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;
        string directory = bench.Scratch("scratch_editor_session_seed_made");
        Assert.True(ProjectScaffold.Create(directory, "Made").IsOk);

        EditorSessionOpenOptions options = new EditorSessionOpenOptions { Seed = true };
        Assert.True(session.Open(directory, options));
        Assert.True(bench.EventsAre("opened", "seed"));
        bench.PumpUntilCookFinished();
        session.Close();

        bench.Events.Clear();
        Assert.True(session.Open(directory, options));
        Assert.True(bench.EventsAre("opened"));
        session.Close();
    }

    /// The engine version the manifest in `directory` is stamped with.
    private static string Stamp(string directory)
    {
        ProjectSettings settings = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(directory, settings).IsOk);
        return settings.EngineVersion;
    }

    /// A scaffold makes the bare folder a project under the name given; it seeds only when asked,
    /// the seed's manifest defaults saved and a cook asked for, the status naming the starter
    /// content before the project's line; an open of a project that has a default scene never
    /// seeds, whatever the options say.
    [Fact]
    public void AScaffoldMakesAProjectSeededOnlyWhenAskedAndOnlyWhenMade()
    {
        using Bench bench = new Bench();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        EditorSessionOpenOptions options = new EditorSessionOpenOptions
        {
            Scaffold = true,
            ScaffoldName = "Fresh",
        };

        string bare = bench.Scratch("scratch_editor_session_scaffold");
        Assert.True(session.Open(bare, options));
        Assert.NotNull(session.Project);
        Assert.Equal("Fresh", session.Project.Name);
        Assert.True(bench.EventsAre("opened"));
        Assert.True(bench.Cook.IsIdle, "no seed: no cook asked for");

        // The cook's looks for outside changes run on the context's task pool, off the frame, and
        // are taken in as it pumps.
        bench.Cook.PollSoon();
        bench.Cook.Update();
        Assert.True(bench.Cook.IsSweeping, "swept on the context's pool");
        bench.Context.Tasks.Finish();
        Assert.False(bench.Cook.IsSweeping, "taken in as it pumped");
        Assert.Equal(string.Empty, session.Project.Settings.DefaultScene);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Project: Fresh  ({bare})"), bench.Last);
        Assert.Equal(0, bench.Count("Project created with starter content."));
        session.Close();

        bench.Events.Clear();
        bench.Said.Clear();
        options.Seed = true;

        string seeded = bench.Scratch("scratch_editor_session_seeded");
        Assert.True(session.Open(seeded, options));
        Assert.True(bench.EventsAre("opened", "seed"));
        Assert.False(bench.Cook.IsIdle, "the seed's cook");

        // A new project enables physics and audio with their backends, which this bench (no
        // embedded runtime) loads no plugin for: said first. The Beef's enabled AngelScript too; this
        // engine's scaffold enables no scripting plugin (the ledger records the empty
        // NewProjectLanguages).
        Assert.Equal(3, bench.Said.Count);
        Assert.StartsWith("Plugins not loaded: physics_jolt, physics, audio_miniaudio, audio",
            bench.Said[0],
            StringComparison.Ordinal);
        Assert.Equal("Project created with starter content.", bench.Said[1]);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Project: Fresh  ({seeded})"), bench.Said[2]);

        // Saved: a fresh read of the manifest has the seed's default.
        using (EditorProject? reopened = EditorProject.Open(seeded))
        {
            Assert.NotNull(reopened);
            Assert.Equal("Seeded/Scene", reopened.Settings.DefaultScene);
        }

        bench.PumpUntilCookFinished();

        // An asset of its own, for the reopen's scan below to read.
        EditorAppTestSerializables.RegisterAll();
        Instance? kept = session.Project!.SourceDb.RootGroup.CreateInstance("kept",
            typeof(OpsAsset).FullName!);
        Assert.NotNull(kept);
        Assert.True(kept.WriteObject(new OpsAsset()).IsOk);
        session.Close();

        // The project is there now: opened, not made, so not seeded; the open's scan tells its
        // count of the assets as it reads them.
        bench.Events.Clear();
        int scanned = 0;
        options.OnScanned = count => scanned = count;
        Assert.True(session.Open(seeded, options));
        options.OnScanned = null;
        Assert.True((scanned > 0)
            && (scanned == session.Project!.SourceDb.LastScanStats.Envelopes), $"{scanned} scanned");
        Assert.True(bench.EventsAre("opened"));
        Assert.True(bench.Cook.IsIdle);

        // Without a scaffold a bare folder stays one.
        bench.Events.Clear();
        options.Scaffold = false;

        string refused = bench.Scratch("scratch_editor_session_unscaffolded");
        Assert.True(FileSystem.CreateDirectory(refused));
        Assert.False(session.Open(refused, options));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
            $"Failed to open project: {refused}"), bench.Last);
        Assert.True(bench.EventsAre("closing"), "the open project closed first");
        Assert.Null(session.Project);
    }

    /// The hooks in their order: opened with the services up, a cook's finish after the
    /// thumbnails dropped, a settings save, closing with the services still up; the cook goes with
    /// the close, and the context's cook hooks with it.
    [Fact]
    public void TheHooksRunInOrderWithTheServicesUpAroundThem()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_hooks", "Hooks");
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        Assert.False(bench.Context.IsCookBusy);
        Assert.True(session.Open(dir));
        Assert.True(bench.EventsAre("opened"));
        Assert.True(bench.OpenedSawServicesUp);
        Assert.NotNull(bench.Context.SourceAssetTypesOf);
        Assert.NotNull(bench.Context.AwaitsCook);
        Assert.NotNull(bench.Context.OnCookRequestedFor);

        // A prefab reference's picker offers prefab documents.
        List<Type> accepted = [];
        bench.Context.SourceAssetTypesOf(typeof(Diligent.Scene.Resource.PrefabResource), accepted);
        Assert.Single(accepted);
        Assert.Equal(typeof(Diligent.Scene.Resource.PrefabDocument), accepted[0]);

        // The thumbnails are configured: a miss on an unknown id caches a negative.
        Assert.Null(bench.Thumbnails.Get(Guid.NewGuid()));
        Assert.Equal(1, bench.Thumbnails.CachedCount);

        // The context reaches the cook; its finish drops the thumbnails before the views hear.
        bench.Context.RequestCook();
        Assert.True(bench.Context.IsCookBusy);
        bench.PumpUntilCookFinished();
        Assert.Equal(0, bench.CachedAtCookFinished);
        Assert.True(bench.EventsAre("opened", "cookFinished"));

        bench.Context.NotifyProjectSettingsChanged();
        Assert.True(bench.EventsAre("opened", "cookFinished", "settingsChanged"));

        Assert.Null(bench.Thumbnails.Get(Guid.NewGuid()));
        Assert.Equal(1, bench.Thumbnails.CachedCount);
        session.Close();
        Assert.True(bench.EventsAre("opened", "cookFinished", "settingsChanged", "closing"));
        Assert.True(bench.ClosingSawServicesUp);

        // What the session wired goes with it.
        Assert.False(bench.Cook.IsReady);
        Assert.Null(bench.Cook.OnCookFinished);
        Assert.Equal(0, bench.Thumbnails.CachedCount);
        Assert.Null(bench.Thumbnails.Get(Guid.NewGuid()));
        Assert.Equal(0, bench.Thumbnails.CachedCount);
        Assert.Null(bench.Context.OnCookRequested);
        Assert.Null(bench.Context.CookBusy);
        Assert.Null(bench.Context.AwaitsCook);
        Assert.Null(bench.Context.OnCookRequestedFor);
        Assert.Null(bench.Context.OnProjectSettingsChanged);
        bench.Context.NotifyProjectSettingsChanged();
        Assert.Equal(4, bench.Events.Count);
    }

    /// The context holds the project, its resources and its store while it is open, the
    /// thumbnails' folder made and the open recorded in the registry; the close clears them.
    [Fact]
    public void TheContextHoldsTheProjectWhileItIsOpen()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_context", "Held");
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        Assert.True(session.Open(dir));

        EditorContext context = bench.Context;
        Assert.NotNull(session.Project);
        Assert.Same(session.Project, context.Project);
        Assert.NotNull(session.Resources);
        Assert.Same(session.Resources, context.Resources);
        Assert.NotNull(session.Store);
        Assert.Same(session.Store, context.ProjectEditorSettings);
        Assert.NotNull(context.OnProjectEditorSettingsSaveRequested);
        Assert.NotNull(context.OnFavoritesChanged);
        Assert.False(context.Tasks.IsLaneBusy(context.BuildLane), "the build lane idle");
        Assert.True(bench.Cook.IsReady);
        Assert.NotNull(bench.Cook.ExternalMutationLock);
        Assert.True(FileSystem.DirectoryExists(CorePath.Join(dir, ".cache/thumbs")));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Project: Held  ({dir})"),
            bench.Last);

        List<RecentProjectEntry> entries = bench.Projects.Entries.Entries;
        Assert.Single(entries);
        Assert.Equal(dir, entries[0].Path);
        Assert.Equal("Held", entries[0].Name);

        session.Close();
        Assert.Null(session.Project);
        Assert.Null(session.Resources);
        Assert.Null(session.Store);
        Assert.Null(context.Project);
        Assert.Null(context.Resources);
        Assert.Null(context.ProjectEditorSettings);
        Assert.Null(context.OnProjectEditorSettingsSaveRequested);
        Assert.Null(context.OnFavoritesChanged);
        Assert.Equal("Project closed.", bench.Last);
    }

    /// The store loads with the project (its favourites onto the context), saves when a favourite
    /// changes, and saves on close what the views captured into it as it closed.
    [Fact]
    public void TheStoreLoadsWithTheProjectAndSavesOnClose()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_store", "Stored");
        Guid pinned = Guid.NewGuid();
        Guid added = Guid.NewGuid();
        Guid page = Guid.NewGuid();

        SettingsStore seed = new SettingsStore();
        seed.Section<EditorFavoritesSettings>().Favorites.Add(pinned);
        Assert.True(ProjectEditorSettings.Save(seed, CorePath.Join(dir, "Editor")).IsOk);

        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        Assert.True(session.Open(dir));
        Assert.Single(bench.Context.Favorites);
        Assert.Equal(pinned, bench.Context.Favorites[0]);
        Assert.NotNull(session.Store!.Find<EditorFavoritesSettings>());

        // A favourite's change is captured and written at once.
        bench.Context.ToggleFavorite(added);

        SettingsStore read = ReadStore(dir);
        EditorFavoritesSettings? favorites = read.Find<EditorFavoritesSettings>();
        Assert.NotNull(favorites);
        Assert.Equal(2, favorites.Favorites.Count);
        Assert.Equal(pinned, favorites.Favorites[0]);
        Assert.Equal(added, favorites.Favorites[1]);

        Result none = ProjectEditorSettings.ApplyOpenPages(read, [], out _);
        Assert.True(none.IsError);
        Assert.Equal(ErrorCode.NotFound, none.Error);

        // The views capture the open pages as the project closes; the close writes them.
        bench.PagesToCapture.Add(page);
        session.Close();

        SettingsStore after = ReadStore(dir);
        List<Guid> pages = [];
        Assert.True(ProjectEditorSettings.ApplyOpenPages(after, pages, out Guid active).IsOk);
        Assert.Single(pages);
        Assert.Equal(page, pages[0]);
        Assert.Equal(page, active);
        Assert.Equal(2, after.Find<EditorFavoritesSettings>()!.Favorites.Count);
    }

    /// A close with nothing open does nothing, a second close nothing more; an open over an open
    /// project closes it first; disposal closes, the store saved.
    [Fact]
    public void ACloseIsIdempotentAndDisposalCloses()
    {
        using Bench bench = new Bench();
        string first = bench.MadeProject("scratch_editor_session_first", "First");
        string second = bench.MadeProject("scratch_editor_session_second", "Second");
        Guid page = Guid.NewGuid();
        using (EditorSession session = new EditorSession(bench.Services()))
        {
            bench.Session = session;
            session.Close();
            Assert.Empty(bench.Said);
            Assert.Empty(bench.Events);

            Assert.True(session.Open(first));
            session.Close();
            session.Close();
            Assert.True(bench.EventsAre("opened", "closing"));
            Assert.Equal(1, bench.Count("Project closed."));

            // An open over an open project: the first closes before the second opens.
            Assert.True(session.Open(first));
            Assert.True(session.Open(second));
            Assert.True(bench.EventsAre("opened", "closing", "opened", "closing", "opened"));
            Assert.Equal("Second", session.Project!.Name);
            Assert.Same(session.Project, bench.Context.Project);
            bench.PagesToCapture.Add(page);
        }

        Assert.True(bench.EventsAre("opened", "closing", "opened", "closing", "opened",
            "closing"));
        Assert.Equal("Project closed.", bench.Last);
        Assert.Null(bench.Context.Project);
        Assert.Null(bench.Context.Resources);
        Assert.Null(bench.Context.ProjectEditorSettings);
        Assert.False(bench.Cook.IsReady);

        SettingsStore read = ReadStore(second);
        List<Guid> pages = [];
        Assert.True(ProjectEditorSettings.ApplyOpenPages(read, pages, out _).IsOk);
        Assert.Single(pages);
        Assert.Equal(page, pages[0]);
    }

    /// Each write of the store captures the views' state into it first: a favourite's change
    /// writes the dock as it is then, a later write as it is by then.
    [Fact]
    public void TheViewsStateIsCapturedIntoTheStoreEachTimeItIsWritten()
    {
        using Bench bench = new Bench();
        using DockBed dock = new DockBed();
        bench.DockBed = dock;

        string dir = bench.MadeProject("scratch_editor_session_capture", "Captured");
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;
        Assert.True(session.Open(dir));

        TabConsoleWithAssets(dock);
        bench.Context.ToggleFavorite(Guid.NewGuid());
        Assert.Equal(1, bench.Captures);

        DockLayout? layout = ReadLayout(dir);
        Assert.NotNull(layout);
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));
        Assert.Equal(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));

        // The console closed, the store written again: the dock as it is now.
        Assert.True(dock.Dock.Controller.Close(EditorDock.PanelConsole).Ok);
        session.SaveStore();
        Assert.Equal(2, bench.Captures);

        layout = ReadLayout(dir);
        Assert.NotNull(layout);
        Assert.Equal(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelAssets));
        Assert.False(bench.CapturedAfterClosing);
    }

    /// A close captures the views' state while they are up, before the closing hook: what the
    /// views change as they go is not what is saved, and the write after the hook (what the views
    /// add, the open pages) captures nothing again.
    [Fact]
    public void TheViewsStateIsCapturedBeforeTheProjectCloses()
    {
        using Bench bench = new Bench();
        using DockBed dock = new DockBed();
        bench.DockBed = dock;

        string dir = bench.MadeProject("scratch_editor_session_capture_close", "Closing");
        Guid page = Guid.NewGuid();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;
        Assert.True(session.Open(dir));

        TabConsoleWithAssets(dock);
        bench.CloseConsoleOnClosing = true;
        bench.PagesToCapture.Add(page);
        session.Close();
        Assert.True(bench.EventsAre("opened", "closing"));
        Assert.Equal(1, bench.Captures);
        Assert.False(bench.CapturedAfterClosing);
        Assert.Equal(Docking.NoDock, dock.Layout.StackOf(EditorDock.PanelConsole));

        SettingsStore read = ReadStore(dir);
        EditorDockLayoutSettings? section = read.Find<EditorDockLayoutSettings>();
        Assert.NotNull(section);
        Assert.True(section.Captured);

        // The dock as it was while the views were up.
        DockLayout layout = section.Document.Layout;
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));
        Assert.Equal(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));

        // What the closing views captured, written after them.
        List<Guid> pages = [];
        Assert.True(ProjectEditorSettings.ApplyOpenPages(read, pages, out Guid active).IsOk);
        Assert.Single(pages);
        Assert.Equal(page, pages[0]);
        Assert.Equal(page, active);
    }

    /// A project closed with a page open writes that page, and the page's own save as it closes
    /// keeps it: a save asked for while the views close captures nothing again (a page saving its
    /// state as it goes would write the open pages as they close, the last leaving none to reopen:
    /// a project closed with a scene open would open with none).
    [Fact]
    public void AProjectClosedWithAPageOpenWritesThatPageItsOwnSaveAsItClosesKeepsIt()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_close_pages", "Session");
        Guid page = Guid.NewGuid();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;
        Assert.True(session.Open(dir));
        bench.LivePages.Add(page);
        bench.RequestSaveOnClosing = true;
        session.Close();

        // Opened again: the page is there to reopen.
        SettingsStore read = ReadStore(dir);
        List<Guid> pages = [];
        Assert.True(ProjectEditorSettings.ApplyOpenPages(read, pages, out Guid active).IsOk);
        Assert.Single(pages);
        Assert.Equal(page, pages[0]);
        Assert.Equal(page, active);
    }

    /// A project that opens takes the layout saved with it; one with none saved takes the default,
    /// not what the dock showed for the project before.
    [Fact]
    public void AnOpeningProjectTakesItsSavedLayoutElseTheDefault()
    {
        using Bench bench = new Bench();
        using DockBed dock = new DockBed();
        bench.DockBed = dock;

        string first = bench.MadeProject("scratch_editor_session_layout_first", "First");
        string second = bench.MadeProject("scratch_editor_session_layout_second", "Second");
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        DockLayout layout = dock.Layout;
        Assert.True(session.Open(first));
        TabConsoleWithAssets(dock);

        // The second has none saved: the default, over the first's arrangement.
        Assert.True(session.Open(second));

        DockNodeId assets = layout.StackOf(EditorDock.PanelAssets);
        DockNodeId console = layout.StackOf(EditorDock.PanelConsole);
        Assert.NotEqual(Docking.NoDock, assets);
        Assert.NotEqual(Docking.NoDock, console);
        Assert.NotEqual(assets, console);
        Assert.Same(dock.ParentOf(assets), dock.ParentOf(console));
        Assert.Equal(layout.CentralStack, layout.StackOf(EditorDock.PanelProject));

        // The first again: its own, saved as it closed.
        Assert.True(session.Open(first));
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));
        Assert.Equal(layout.StackOf(EditorDock.PanelAssets),
            layout.StackOf(EditorDock.PanelConsole));
    }

    /// A project's plugins enable with it in the embedded runtime, every part an editor takes, the
    /// Editor part offered the editor's context and the page services, and unload as it closes, in
    /// reverse.
    [Fact]
    public void AProjectsPluginsEnableWithItInTheEmbeddedRuntimeAndUnloadAsItCloses()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_plugins", "Plugins");
        using (EditorProject? project = EditorProject.Open(dir))
        {
            Assert.NotNull(project);
            project.Settings.Plugins.Add(new EnabledPlugin { Id = "four_parts" });
            Assert.True(project.SaveSettings().IsOk);
        }

        PluginManifest manifest = new PluginManifest
        {
            Id = "four_parts",
            Version = "1.0",
            EngineVersion = EngineVersion.Version,
        };

        foreach (PluginPartKind kind in Enum.GetValues<PluginPartKind>())
        {
            manifest.Parts.Add(new PluginManifestPart { Kind = kind.ToString() });
        }

        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });

        Result<string> xml = manifest.Write();
        Assert.True(xml.IsOk);

        List<PluginPart> parts = [];
        foreach (PluginPartKind kind in Enum.GetValues<PluginPartKind>())
        {
            parts.Add(new ManifestPart(new SessionPart(kind), xml.Value));
        }

        using HostOnly host = new HostOnly();
        using DefaultApplication embedded = new DefaultApplication();

        // The host's order: configured, the context started, then the application.
        embedded.Configure(host);
        host.Subsystems.Startup();
        embedded.OnStartup(host);
        SessionPart.Log.Clear();
        SessionPart.ContextSeen = null;
        SessionPart.PageServicesSeen = null;

        AssetPageServicesSource pageServices = new AssetPageServicesSource();
        EditorSessionServices services = bench.Services();
        services.PluginParts = parts;
        services.PageServices = pageServices;
        using (EditorSession session = new EditorSession(services))
        {
            bench.Session = session;
            session.SetEmbedded(host, embedded);
            Assert.True(session.Open(dir));

            PluginHost? plugins = bench.Context.Plugins;
            Assert.NotNull(plugins);
            Assert.Same(embedded.Plugins, plugins);
            Assert.Equal(HostRole.Editor, plugins.Role);
            Assert.True(plugins.IsLoaded("four_parts"));
            Assert.Equal(4, SessionPart.Log.Count);
            Assert.Equal("load:Engine", SessionPart.Log[0]);
            Assert.Equal("load:Editor", SessionPart.Log[3]);
            Assert.Same(bench.Context, SessionPart.ContextSeen);
            Assert.Same(pageServices, SessionPart.PageServicesSeen);

            // A Pipeline part adds to the editor's registries.
            Assert.NotNull(SessionPart.PipelineSeen);
            Assert.Same(bench.Builders, SessionPart.PipelineSeen.Registries.Builders);
            Assert.Same(bench.Context.Importers, SessionPart.PipelineSeen.Registries.Importers);
            Assert.Same(bench.Context.Creators, SessionPart.PipelineSeen.Registries.Creators);
            session.Close();
            Assert.Null(bench.Context.Plugins);
            Assert.Null(embedded.Plugins);
            Assert.Equal(8, SessionPart.Log.Count);
            Assert.Equal("unload:Editor", SessionPart.Log[4]);
        }

        host.Subsystems.Shutdown();
        embedded.OnShutdown(host);
        SessionPart.Log.Clear();
    }

    /// The stage is made as a project opens over an embedded runtime's host, after its resources,
    /// and goes as it closes; a headless session, with no host, has none.
    [Fact]
    public void TheThumbnailsStageLivesWithAProjectOverAnEmbeddedHost()
    {
        using Bench bench = new Bench();
        string dir = bench.MadeProject("scratch_editor_session_stage", "Staged");
        using HostOnly host = new HostOnly();
        using EditorSession session = new EditorSession(bench.Services());
        bench.Session = session;

        Assert.True(session.Open(dir));
        Assert.Null(session.Stage);
        session.Close();

        session.SetEmbedded(host, null!);
        Assert.Null(session.Stage);
        Assert.True(session.Open(dir));
        Assert.NotNull(session.Stage);
        Assert.False(session.Stage.IsBusy);

        // No scene or render subsystem on this host: it stays idle.
        session.Stage.Update();
        Assert.False(session.Stage.IsBusy);
        session.Close();
        Assert.Null(session.Stage);
    }

    /// The store on disk under `dir`, read fresh.
    private static SettingsStore ReadStore(string dir)
    {
        SettingsStore store = new SettingsStore();
        Assert.True(ProjectEditorSettings.Load(store, CorePath.Join(dir, "Editor")).IsOk);
        return store;
    }

    /// The saved layout in the store on disk under `dir`; null when none was written.
    private static DockLayout? ReadLayout(string dir)
    {
        EditorDockLayoutSettings? section = ReadStore(dir).Find<EditorDockLayoutSettings>();
        return ((section != null) && section.Captured) ? section.Document.Layout : null;
    }

    /// The console tabbed in with the assets: an arrangement the default does not make.
    private static void TabConsoleWithAssets(DockBed bed)
    {
        Assert.True(bed.Dock.Controller.Edit(l =>
            l.MoveToTab(EditorDock.PanelConsole, l.StackOf(EditorDock.PanelAssets))).Ok);
        Assert.Equal(bed.Layout.StackOf(EditorDock.PanelAssets),
            bed.Layout.StackOf(EditorDock.PanelConsole));
    }

    /// An embedded runtime's host with no shell, graphics or subsystems: enough for the
    /// thumbnails' stage to be made over it (and to sit disabled).
    private sealed class HostOnly : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }

    /// A part of the four-part plugin: records its kind as it loads and unloads, and the Editor
    /// part whether the editor's context was offered.
    private sealed class SessionPart : PluginPart
    {
        private readonly PluginPartKind m_kind;

        internal SessionPart(PluginPartKind kind) => m_kind = kind;

        internal static List<string> Log { get; } = [];

        internal static EditorContext? ContextSeen { get; set; }

        internal static AssetPageServicesSource? PageServicesSeen { get; set; }

        internal static Pipeline.Importer.PipelinePluginServices? PipelineSeen { get; set; }

        public override string PluginId => "four_parts";

        public override PluginPartKind Kind => m_kind;

        public override void Load(PluginContext context)
        {
            Log.Add(string.Create(CultureInfo.InvariantCulture, $"load:{m_kind}"));
            if (m_kind == PluginPartKind.Editor)
            {
                ContextSeen = context.Find<EditorContext>();
                PageServicesSeen = context.Find<AssetPageServicesSource>();
            }

            if (m_kind == PluginPartKind.Pipeline)
            {
                PipelineSeen = context.Find<Pipeline.Importer.PipelinePluginServices>();
            }
        }

        public override void Unload(PluginContext context) =>
            Log.Add(string.Create(CultureInfo.InvariantCulture, $"unload:{m_kind}"));
    }

    /// A part wrapped with its manifest, so a test's parts carry one as registered parts do.
    private sealed class ManifestPart : PluginPart
    {
        private readonly PluginPart m_inner;
        private readonly string m_manifest;

        internal ManifestPart(PluginPart inner, string manifest)
        {
            m_inner = inner;
            m_manifest = manifest;
        }

        public override string PluginId => m_inner.PluginId;

        public override PluginPartKind Kind => m_inner.Kind;

        public override string ManifestXml => m_manifest;

        public override void Load(PluginContext context) => m_inner.Load(context);

        public override void Unload(PluginContext context) => m_inner.Unload(context);
    }

    /// The services a session runs on; the status lines land in Said, the hooks in Events.
    private sealed class Bench : IDisposable
    {
        private readonly List<string> m_dirs = [];

        internal Bench()
        {
            EditorAppSerializables.RegisterEditorProjectSettingsTypes();
            Projects = new ProjectManagerController(Registry);
            Context.OnStatus = Said.Add;
        }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal ThumbnailService Thumbnails { get; } = new ThumbnailService();

        /// The user's project registry, never written to the user data (no UserSettings).
        internal SettingsStore Registry { get; } = new SettingsStore();

        internal ProjectManagerController Projects { get; }

        internal List<string> Said { get; } = [];

        internal List<string> Events { get; } = [];

        /// Borrowed: the session under test, for the hooks to look at.
        internal EditorSession? Session { get; set; }

        /// What the views capture into the store as the project closes; none when empty.
        internal List<Guid> PagesToCapture { get; } = [];

        /// A dock the hooks drive as the application's do (the layout captured, taken on open);
        /// none when null.
        internal DockBed? DockBed { get; set; }

        /// The closing hook closes the console, as views going might change the dock.
        internal bool CloseConsoleOnClosing { get; set; }

        /// The open pages the views' capture writes while they are up, and that a closing view
        /// takes away, asking for a save as a scene page does as it closes.
        internal List<Guid> LivePages { get; } = [];

        internal bool RequestSaveOnClosing { get; set; }

        /// How often the views' state was captured, and whether the closing hook had run by then.
        internal int Captures { get; private set; }

        internal bool CapturedAfterClosing { get; private set; }

        /// The services' state each hook saw.
        internal bool OpenedSawServicesUp { get; private set; }

        internal bool ClosingSawServicesUp { get; private set; }

        internal int CachedAtCookFinished { get; private set; } = -1;

        internal string Last => (Said.Count == 0) ? string.Empty : Said[^1];

        /// An absolute scratch directory, emptied; removed with the bench.
        internal string Scratch(string leaf)
        {
            string dir = CorePath.Join(FileSystem.CurrentDirectory, leaf);
            _ = FileSystem.RemoveDirectoryRecursive(dir);
            m_dirs.Add(dir);
            return dir;
        }

        /// A scratch project made beforehand, as one on disk the session opens.
        internal string MadeProject(string leaf, string name)
        {
            string dir = Scratch(leaf);
            Assert.True(EditorProject.Create(dir, name).IsOk);
            return dir;
        }

        /// The services over this bench, every hook recording.
        internal EditorSessionServices Services() =>
            new EditorSessionServices
            {
                Context = Context,
                Cook = Cook,
                Builders = Builders,
                Thumbnails = Thumbnails,
                Projects = Projects,
                SeedNewProject = (context, project) =>
                {
                    Assert.Same(Context, context);
                    project.Settings.DefaultScene = "Seeded/Scene";
                    Events.Add("seed");
                },
                OnOpened = project =>
                {
                    DockBed?.Dock.TakeLayout(Session!.Store);
                    OpenedSawServicesUp = (Session!.Project == project)
                        && (Context.Project == project) && (Context.Resources != null)
                        && (Context.Resources == Session.Resources)
                        && (Context.ProjectEditorSettings != null)
                        && (Context.ProjectEditorSettings == Session.Store) && Cook.IsReady;
                    Events.Add("opened");
                },
                OnClosing = () =>
                {
                    ClosingSawServicesUp = (Session!.Project != null)
                        && (Context.Project == Session.Project) && (Context.Resources != null)
                        && (Context.ProjectEditorSettings == Session.Store) && Cook.IsReady;
                    if (PagesToCapture.Count != 0)
                    {
                        ProjectEditorSettings.CaptureOpenPages(Session.Store!,
                            [.. PagesToCapture], PagesToCapture[0]);
                    }

                    if (CloseConsoleOnClosing && (DockBed != null))
                    {
                        Assert.True(DockBed.Dock.Controller.Close(EditorDock.PanelConsole).Ok);
                    }

                    if (RequestSaveOnClosing)
                    {
                        // The page goes, saving its own state as it does.
                        LivePages.Clear();
                        Context.RequestProjectEditorSettingsSave();
                    }

                    Events.Add("closing");
                },
                CaptureState = store =>
                {
                    Assert.Same(Session!.Store, store);
                    Captures++;
                    CapturedAfterClosing = CapturedAfterClosing || HasEvent("closing");
                    DockBed?.Dock.CaptureLayout(store);
                    if (RequestSaveOnClosing)
                    {
                        ProjectEditorSettings.CaptureOpenPages(store, [.. LivePages],
                            (LivePages.Count == 0) ? Guid.Empty : LivePages[0]);
                    }
                },
                OnCookFinished = () =>
                {
                    CachedAtCookFinished = Thumbnails.CachedCount;
                    Events.Add("cookFinished");
                },
                OnSettingsChanged = () => Events.Add("settingsChanged"),
            };

        internal int Count(string text)
        {
            int count = 0;
            foreach (string line in Said)
            {
                if (line == text)
                {
                    count++;
                }
            }

            return count;
        }

        internal bool HasEvent(string name) => Events.Contains(name);

        internal bool EventsAre(params string[] expected)
        {
            if (Events.Count != expected.Length)
            {
                return false;
            }

            for (int i = 0; i < expected.Length; i++)
            {
                if (Events[i] != expected[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// Pumps the cook until a hook says it finished; bounded so a hang fails.
        internal void PumpUntilCookFinished()
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (!HasEvent("cookFinished") && (watch.ElapsedMilliseconds < 60000))
            {
                Cook.Update();
                Thread.Sleep(1);
            }

            Assert.True(HasEvent("cookFinished"));
        }

        public void Dispose()
        {
            Cook.Shutdown();
            foreach (string dir in m_dirs)
            {
                _ = FileSystem.RemoveDirectoryRecursive(dir);
            }
        }
    }
}
