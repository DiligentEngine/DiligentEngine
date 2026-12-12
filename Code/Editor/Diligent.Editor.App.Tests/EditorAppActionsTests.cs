using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Resource;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The editor-wide actions: each menu registers what the application can run, with its id, label,
/// menu path, order and keys; one it gives nothing for is left out; one that needs a project is
/// off without one. Each action runs its hook (or the context's cook request, or the resource
/// report), over the subject page where it takes one, and its enabled and checked states follow
/// what they read.
[Collection("GlobalLogger")]
public class EditorAppActionsTests
{
    [Fact]
    public void AMenuRegistersWhatCanRunWithItsKeysAndWhatNeedsAProjectIsOffWithoutOne()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;
        EditorAppActions.RegisterFileActions(actions, new FileActions
        {
            Exit = bench.Record("exit"),
        });

        Assert.NotNull(actions.Find("file.exit"));
        Assert.Null(actions.Find("file.save"));
        Assert.Null(actions.Find("file.saveLayout"));
        Assert.True(actions.Execute("file.exit", null).IsOk);
        Assert.True(bench.Said("exit"));

        EditorAppActions.RegisterEditActions(actions, new EditActions());
        Assert.Equal(EditorShortcut.Of("ctrl-z"), actions.Shortcut("edit.undo"));
        Assert.Equal(EditorShortcut.Of("ctrl-y"), actions.AlternateShortcut("edit.redo"));
        Assert.Null(actions.Find("edit.preferences"));
        Assert.False(actions.IsEnabled("edit.undo", null), "no page");

        EditorAppActions.RegisterProjectActions(actions, new ProjectActions
        {
            Context = bench.Context,
            Settings = bench.Record("settings"),
            AddNativeCode = bench.Record("add-native-code"),
            OpenCodeFolder = bench.Record("open-code-folder"),
            BuildProject = bench.Record("build"),
            OpenWithThisBuild = bench.Record("open-with-build"),
        });

        Assert.False(actions.IsEnabled("project.settings", null), "no project open");
        Assert.False(actions.IsEnabled("project.build", null));
        Assert.False(actions.IsEnabled("project.openWithBuild", null));
        Assert.Equal("Project/Build Project", actions.Find("project.build")!.MenuPath);
        Assert.False(actions.IsEnabled("project.addNativeCode", null));
        Assert.True(actions.Find("project.addNativeCode")!.MenuOrder
            < actions.Find("project.build")!.MenuOrder);

        // Open Code Folder sits between the settings and the native code, changes nothing, and
        // needs a project.
        EditorActionDeclaration? openCode = actions.Find("project.openCodeFolder");
        Assert.NotNull(openCode);
        Assert.Equal("Project/Open Code Folder", openCode.MenuPath);
        Assert.True(openCode.ReadOnly);
        Assert.True(openCode.MenuOrder > actions.Find("project.settings")!.MenuOrder);
        Assert.True(openCode.MenuOrder < actions.Find("project.addNativeCode")!.MenuOrder);
        Assert.False(actions.IsEnabled("project.openCodeFolder", null));
        Assert.True(actions.Find("project.openWithBuild")!.MenuOrder
            > actions.Find("project.build")!.MenuOrder);

        Result refused = actions.Execute("project.settings", null);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotSupported, refused.Error);
        Assert.Empty(bench.Events);
        Assert.True(actions.Find("project.reportResourceMemory")!.ReadOnly);

        EditorAppActions.RegisterViewActions(actions, new ViewActions
        {
            Screenshot = bench.Record("screenshot"),
            Assets = bench.Record("assets"),
            Console = bench.Record("console"),
            Mcp = bench.Record("mcp"),
        });

        Assert.Equal(EditorShortcut.Of("f12"), actions.Shortcut("view.screenshot"));

        // Assets and Console come back from the View menu, with no project as with one.
        Assert.NotNull(actions.Find("view.assets"));
        Assert.Equal("View/Assets", actions.Find("view.assets")!.MenuPath);
        Assert.Equal("View/Console", actions.Find("view.console")!.MenuPath);
        Assert.True(actions.Execute("view.assets", null).IsOk);
        Assert.True(actions.Execute("view.console", null).IsOk);
        Assert.Equal("View/MCP", actions.Find("view.mcp")!.MenuPath);
        Assert.True(actions.Find("view.mcp")!.ReadOnly);
        Assert.True(actions.Execute("view.mcp", null).IsOk);
        Assert.Equal(["assets", "console", "mcp"], bench.Events);
        Assert.Null(actions.Find("view.commandPalette"));
    }

    [Fact]
    public void EveryHookGivenRegistersTheWholeSetInMenuOrderWithItsPathsAndKeys()
    {
        using Bench bench = new Bench();
        RegisterAll(bench);

        Row[] expected =
        [
            new Row("file.save", "Save", "File/Save", 100, "ctrl-s"),
            new Row("file.saveAs", "Save As...", "File/Save As...", 101),
            new Row("file.saveLayout", "Save Layout", "File/Save Layout", 200),
            new Row("file.closeProject", "Close Project", "File/Close Project", 300),
            new Row("file.exit", "Exit", "File/Exit", 301),
            new Row("edit.undo", "Undo", "Edit/Undo", 100, "ctrl-z"),
            new Row("edit.redo", "Redo", "Edit/Redo", 101, "ctrl-shift-z", "ctrl-y"),
            new Row("page.discardChanges", "Discard Changes", "", 0),
            new Row("playback.play", "Play", "", 0, "", "", false, true),
            new Row("playback.stop", "Stop", "", 0),
            new Row("playback.restart", "Restart", "", 0),
            new Row("edit.preferences", "Preferences...", "Edit/Preferences...", 200),
            new Row("edit.exportTemplates", "Export Templates...", "Edit/Export Templates...",
                201),
            new Row("project.settings", "Project Settings...", "Project/Project Settings...",
                100),
            new Row("project.export", "Export...", "Project/Export...", 300),
            new Row("project.reportResourceMemory", "Report Resource Memory",
                "Project/Report Resource Memory", 400, "", "", true),
            new Row("build.cookAll", "Cook All", "Build/Cook All", 100),
            new Row("build.rebuildAll", "Rebuild All", "Build/Rebuild All", 101),
            new Row("game.play", "Play", "Game/Play", 100),
            new Row("game.playNewInstance", "Play New Instance", "Game/Play New Instance", 101),
            new Row("game.openSaves", "Open Saves Folder", "Game/Open Saves Folder", 200),
            new Row("game.clearSaves", "Clear Saves...", "Game/Clear Saves...", 201),
            new Row("view.resetLayout", "Reset Layout", "View/Reset Layout", 100),
            new Row("view.assets", "Assets", "View/Assets", 150, "", "", true),
            new Row("view.console", "Console", "View/Console", 160, "", "", true),
            new Row("view.mcp", "MCP", "View/MCP", 170, "", "", true),
            new Row("view.profiler", "Profiler", "View/Profiler", 210, "", "", true),
            new Row("profiler.record", "Profiler Record", "View/Profiler Record", 211, "", "",
                true, true),
            new Row("view.screenshot", "Screenshot Editor", "View/Screenshot Editor", 300,
                "f12", "", true),
            new Row("view.commandPalette", "Command Palette...", "View/Command Palette...", 200,
                "ctrl-shift-p", "", true),
            new Row("help.about", "About", "Help/About", 100, "", "", true),
        ];

        IReadOnlyList<EditorActionDeclaration> registered = bench.Actions.Actions;
        Assert.Equal(expected.Length, registered.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Row row = expected[i];
            EditorActionDeclaration action = registered[i];
            Assert.Equal(row.Id, action.Id);
            Assert.Equal(row.Label, action.Label);
            Assert.Equal(row.MenuPath, action.MenuPath);
            Assert.Equal(row.MenuOrder, action.MenuOrder);
            Assert.Equal(row.Keys, bench.Actions.Shortcut(row.Id).Keys());
            Assert.Equal(row.AlternateKeys, bench.Actions.AlternateShortcut(row.Id).Keys());
            Assert.Equal(row.ReadOnly, action.ReadOnly);
            Assert.Equal(row.Toggle, action.Kind == EditorActionKind.Toggle);
            Assert.NotEqual(string.Empty, action.Description);
        }
    }

    [Fact]
    public void FileSavesTheSubjectPageWhileItCanAndSaysWhenTheLayoutIsSaved()
    {
        using Bench bench = new Bench();
        RegisterAll(bench);

        EditorActionRegistry actions = bench.Actions;
        TestPage page = new TestPage("Level");

        // Save: off with no page and with a clean one, on once the page is dirty.
        Assert.False(actions.IsEnabled("file.save", null));
        Assert.False(actions.IsEnabled("file.save", page));

        Result refused = actions.Execute("file.save", page);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotSupported, refused.Error);
        Assert.Empty(bench.Events);

        page.MarkDirty();
        Assert.True(actions.IsEnabled("file.save", page));
        Assert.True(actions.Execute("file.save", page).IsOk);
        Assert.True(bench.Said("save:Level"));

        // Save As: any page, clean or not.
        page.ClearDirty();
        Assert.False(actions.IsEnabled("file.saveAs", null));
        Assert.True(actions.IsEnabled("file.saveAs", page));
        Assert.True(actions.Execute("file.saveAs", page).IsOk);
        Assert.True(bench.Said("saveAs:Level"));

        // Save Layout runs, then says so.
        Assert.True(actions.IsEnabled("file.saveLayout", null));
        Assert.True(actions.Execute("file.saveLayout", null).IsOk);
        Assert.True(bench.Said("saveLayout,status:Layout saved."));

        Assert.True(actions.Execute("file.closeProject", null).IsOk);
        Assert.True(bench.Said("closeProject"));
        Assert.True(actions.Execute("file.exit", null).IsOk);
        Assert.True(bench.Said("exit"));
    }

    [Fact]
    public void FileLeavesOutWhatItIsNotGivenAndTheLayoutSavesQuietlyWithNoContext()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;
        EditorAppActions.RegisterFileActions(actions, new FileActions());
        Assert.Equal(0, actions.Count);

        EditorAppActions.RegisterFileActions(actions, new FileActions
        {
            SaveLayout = bench.Record("saveLayout"),
        });

        Assert.Equal(1, actions.Count);
        Assert.Null(actions.Find("file.closeProject"));
        Assert.True(actions.Execute("file.saveLayout", null).IsOk);
        Assert.True(bench.Said("saveLayout"));
    }

    [Fact]
    public void EditUndoesRedoesAndDiscardsOnTheSubjectPageAsItsStackAllows()
    {
        using Bench bench = new Bench();
        RegisterAll(bench);

        EditorActionRegistry actions = bench.Actions;
        TestPage page = new TestPage("Level");
        Assert.False(actions.IsEnabled("edit.undo", page), "nothing to undo");
        Assert.False(actions.IsEnabled("edit.redo", page), "nothing to redo");
        Assert.False(actions.IsEnabled("page.discardChanges", page), "nothing unsaved");
        Assert.False(actions.IsEnabled("edit.redo", null));
        Assert.False(actions.IsEnabled("page.discardChanges", null));

        Assert.True(page.Commands.Execute(new AddOne(page)));
        Assert.Equal(1, page.Value);
        Assert.True(actions.IsEnabled("edit.undo", page));
        Assert.False(actions.IsEnabled("edit.redo", page));
        Assert.True(actions.Execute("edit.undo", page).IsOk);
        Assert.Equal(0, page.Value);
        Assert.False(actions.IsEnabled("edit.undo", page));
        Assert.True(actions.IsEnabled("edit.redo", page));
        Assert.True(actions.Execute("edit.redo", page).IsOk);
        Assert.Equal(1, page.Value);

        Assert.True(page.IsDirty);
        Assert.True(actions.IsEnabled("page.discardChanges", page));
        Assert.True(actions.Execute("page.discardChanges", page).IsOk);
        Assert.Equal(0, page.Value);
        Assert.False(page.IsDirty);
        Assert.False(actions.IsEnabled("edit.undo", page), "the stack cleared");

        // The playback actions come with Edit.
        Assert.NotNull(actions.Find("playback.play"));
        Assert.NotNull(actions.Find("playback.stop"));
        Assert.NotNull(actions.Find("playback.restart"));

        Assert.True(actions.Execute("edit.preferences", null).IsOk);
        Assert.True(bench.Said("preferences"));
        Assert.True(actions.Execute("edit.exportTemplates", null).IsOk);
        Assert.True(bench.Said("exportTemplates"));
        Assert.Empty(bench.Events);
    }

    [Fact]
    public void ProjectBuildAndGameNeedAProjectAndRunWhatTheyAreGivenOnceOneIsOpen()
    {
        using Bench bench = new Bench();
        RegisterAll(bench);

        EditorActionRegistry actions = bench.Actions;
        string[] gated =
        [
            "project.settings", "project.export", "build.cookAll", "build.rebuildAll",
            "game.play", "game.playNewInstance", "game.openSaves", "game.clearSaves",
        ];

        foreach (string id in gated)
        {
            Assert.False(actions.IsEnabled(id, null), id);

            Result refused = actions.Execute(id, null);
            Assert.True(refused.IsError);
            Assert.Equal(ErrorCode.NotSupported, refused.Error);
        }

        Assert.Empty(bench.Events);
        Assert.Empty(bench.Cooks);

        bench.OpenProject("appactions_gated");
        foreach (string id in gated)
        {
            Assert.True(actions.IsEnabled(id, null), id);
        }

        Assert.True(actions.Execute("project.settings", null).IsOk);
        Assert.True(bench.Said("settings"));
        Assert.True(actions.Execute("project.export", null).IsOk);
        Assert.True(bench.Said("export"));
        Assert.True(actions.Execute("game.play", null).IsOk);
        Assert.True(bench.Said("play"));
        Assert.True(actions.Execute("game.playNewInstance", null).IsOk);
        Assert.True(bench.Said("playNewInstance"));
        Assert.True(actions.Execute("game.openSaves", null).IsOk);
        Assert.True(bench.Said("openSaves"));
        Assert.True(actions.Execute("game.clearSaves", null).IsOk);
        Assert.True(bench.Said("clearSaves"));

        // Build asks the context for its cooks: incremental, then everything again.
        Assert.True(actions.Execute("build.cookAll", null).IsOk);
        Assert.True(actions.Execute("build.rebuildAll", null).IsOk);
        Assert.Equal(2, bench.Cooks.Count);
        Assert.False(bench.Cooks[0], "Cook All is incremental");
        Assert.True(bench.Cooks[1], "Rebuild All rebuilds");
        Assert.Empty(bench.Events);
    }

    [Fact]
    public void ProjectBuildAndGameLeaveOutWhatTheyAreNotGivenAndAreOffWithNoContext()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;
        EditorAppActions.RegisterProjectActions(actions, new ProjectActions());
        EditorAppActions.RegisterBuildActions(actions, null);
        EditorAppActions.RegisterGameActions(actions, new GameActions());
        Assert.Equal(1, actions.Count);
        Assert.NotNull(actions.Find("project.reportResourceMemory"));

        // Given hooks but no context: never a project, though one is open.
        EditorActionRegistry other = new EditorActionRegistry();
        EditorAppActions.RegisterProjectActions(other, new ProjectActions
        {
            Settings = bench.Record("settings"),
        });

        EditorAppActions.RegisterGameActions(other, new GameActions
        {
            Play = bench.Record("play"),
        });

        bench.OpenProject("appactions_nocontext");
        Assert.False(other.IsEnabled("project.settings", null));
        Assert.False(other.IsEnabled("game.play", null));

        Result refused = other.Execute("game.play", null);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotSupported, refused.Error);
        Assert.Empty(bench.Events);
    }

    [Fact]
    public void ReportResourceMemoryLogsTheContextsResourcesOrSaysThereAreNone()
    {
        using LogCapture capture = new LogCapture();
        ulong since = 0;

        using Bench bench = new Bench();
        RegisterAll(bench);

        EditorActionRegistry actions = bench.Actions;
        Assert.True(actions.IsEnabled("project.reportResourceMemory", null), "it needs no project");
        Assert.True(actions.Execute("project.reportResourceMemory", null).IsOk);
        Assert.True(capture.Logged("no resource manager", ref since));

        bench.OpenProject("appactions_report");
        using ResourceManager resources = new ResourceManager(bench.Project!.CookedDb);
        bench.Context.Resources = resources;
        Assert.True(actions.Execute("project.reportResourceMemory", null).IsOk);
        bench.Context.Resources = null;
        Assert.True(capture.Logged("0 live products total", ref since));

        // With no context to read, the same line as no project.
        EditorActionRegistry other = new EditorActionRegistry();
        EditorAppActions.RegisterProjectActions(other, new ProjectActions());
        Assert.True(other.Execute("project.reportResourceMemory", null).IsOk);
        Assert.True(capture.Logged("no resource manager", ref since));
    }

    [Fact]
    public void ViewRunsItsHooksAndProfilerRecordIsCheckedWhileRecording()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;
        bool recording = false;
        EditorAppActions.RegisterViewActions(actions, new ViewActions
        {
            Context = bench.Context,
            ResetLayout = bench.Record("resetLayout"),
            Profiler = bench.Record("profiler"),
            ProfilerRecord = bench.Record("profilerRecord"),
            ProfilerRecording = () => recording,
            Screenshot = bench.Record("screenshot"),
            CommandPalette = bench.Record("commandPalette"),
        });

        Assert.True(actions.Execute("view.resetLayout", null).IsOk);
        Assert.True(bench.Said("resetLayout,status:Layout reset to default."));
        Assert.True(actions.Execute("view.profiler", null).IsOk);
        Assert.True(bench.Said("profiler"));
        Assert.True(actions.Execute("view.screenshot", null).IsOk);
        Assert.True(bench.Said("screenshot"));
        Assert.True(actions.Execute("view.commandPalette", null).IsOk);
        Assert.True(bench.Said("commandPalette"));

        Assert.False(actions.IsChecked("profiler.record", null));
        recording = true;
        Assert.True(actions.IsChecked("profiler.record", null));
        Assert.True(actions.Execute("profiler.record", null).IsOk);
        Assert.True(bench.Said("profilerRecord"));
        recording = false;
        Assert.False(actions.IsChecked("profiler.record", null));
        Assert.False(actions.IsChecked("view.profiler", null),
            "the panel action has no checked state");
    }

    [Fact]
    public void ViewAndHelpLeaveOutWhatTheyAreNotGiven()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;

        // A recording state with nothing to record is dropped with its holder.
        EditorAppActions.RegisterViewActions(actions, new ViewActions
        {
            ProfilerRecording = () => true,
        });

        EditorAppActions.RegisterHelpActions(actions, new HelpActions());
        Assert.Equal(0, actions.Count);

        // Record given without its state: never checked; Reset Layout with no context says
        // nothing.
        EditorAppActions.RegisterViewActions(actions, new ViewActions
        {
            ResetLayout = bench.Record("resetLayout"),
            ProfilerRecord = bench.Record("profilerRecord"),
        });

        Assert.Equal(2, actions.Count);
        Assert.False(actions.IsChecked("profiler.record", null));
        Assert.True(actions.Execute("view.resetLayout", null).IsOk);
        Assert.True(bench.Said("resetLayout"));

        EditorAppActions.RegisterHelpActions(actions, new HelpActions
        {
            About = bench.Record("about"),
        });

        Assert.True(actions.Execute("help.about", null).IsOk);
        Assert.True(bench.Said("about"));
    }

    /// An asset page's Cook and Rebuild: off with no project, or over a page with no asset (a Game
    /// tab), saying why; each runs over the page it is given.
    [Fact]
    public void AnAssetPagesCookAndRebuildAreOffWithNoProjectOrNoAssetAndRunOverTheirPage()
    {
        using Bench bench = new Bench();
        EditorActionRegistry actions = bench.Actions;
        List<string> ran = [];
        EditorAppActions.RegisterBuildActions(actions, bench.Context,
            page => ran.Add(string.Create(CultureInfo.InvariantCulture,
                $"cook {page.Title}")),
            page => ran.Add(string.Create(CultureInfo.InvariantCulture,
                $"rebuild {page.Title}")),
            page => ran.Add(string.Create(CultureInfo.InvariantCulture,
                $"reimport {page.Title}")));

        Assert.NotNull(actions.Find("build.cookPage"));
        Assert.NotNull(actions.Find("build.rebuildPage"));
        Assert.Equal("Build/Reimport...", actions.Find("build.reimportPage")!.MenuPath);
        Assert.Equal("Build/Cook This Asset", actions.Find("build.cookPage")!.MenuPath);

        TestPage page = new TestPage("Crate");
        Assert.False(actions.IsEnabled("build.cookPage", page));
        Assert.Equal("Open a project first", Reason(actions, "build.cookPage", page));

        bench.OpenProject("app_actions_cook");
        Assert.False(actions.IsEnabled("build.cookPage", page), "a page with no asset");
        Assert.Equal("This page shows no asset", Reason(actions, "build.cookPage", page));
        Assert.Equal("No page is active", Reason(actions, "build.cookPage", null));

        page.InstanceId = Guid.NewGuid();
        Assert.True(actions.IsEnabled("build.cookPage", page));
        Assert.True(actions.Execute("build.cookPage", page).IsOk);
        Assert.True(actions.Execute("build.rebuildPage", page).IsOk);
        Assert.True(actions.Execute("build.reimportPage", page).IsOk);
        Assert.Equal(["cook Crate", "rebuild Crate", "reimport Crate"], ran);
        Assert.Empty(bench.Cooks);
    }

    /// No context: the page cooks are left out, their hooks let go.
    [Fact]
    public void ThePageCooksAreLeftOutWithNoContext()
    {
        EditorActionRegistry actions = new EditorActionRegistry();
        EditorAppActions.RegisterBuildActions(actions, null, page => { }, page => { },
            page => { });
        Assert.Equal(0, actions.Count);
    }

    private static string Reason(EditorActionRegistry actions, string id, EditorPage? subject)
    {
        StringBuilder why = new StringBuilder();
        actions.DisabledReason(id, subject, why);
        return why.ToString();
    }

    /// Each menu with every hook given, in menu order.
    private static void RegisterAll(Bench bench)
    {
        EditorAppActions.RegisterFileActions(bench.Actions, new FileActions
        {
            Context = bench.Context,
            Save = bench.RecordPage("save"),
            SaveAs = bench.RecordPage("saveAs"),
            SaveLayout = bench.Record("saveLayout"),
            CloseProject = bench.Record("closeProject"),
            Exit = bench.Record("exit"),
        });

        EditorAppActions.RegisterEditActions(bench.Actions, new EditActions
        {
            Preferences = bench.Record("preferences"),
            ExportTemplates = bench.Record("exportTemplates"),
        });

        EditorAppActions.RegisterProjectActions(bench.Actions, new ProjectActions
        {
            Context = bench.Context,
            Settings = bench.Record("settings"),
            ExportPresets = bench.Record("export"),
        });

        EditorAppActions.RegisterBuildActions(bench.Actions, bench.Context);

        EditorAppActions.RegisterGameActions(bench.Actions, new GameActions
        {
            Context = bench.Context,
            Play = bench.Record("play"),
            PlayNewInstance = bench.Record("playNewInstance"),
            OpenSaves = bench.Record("openSaves"),
            ClearSaves = bench.Record("clearSaves"),
        });

        EditorAppActions.RegisterViewActions(bench.Actions, new ViewActions
        {
            Context = bench.Context,
            ResetLayout = bench.Record("resetLayout"),
            Assets = bench.Record("assets"),
            Console = bench.Record("console"),
            Mcp = bench.Record("mcp"),
            Profiler = bench.Record("profiler"),
            ProfilerRecord = bench.Record("profilerRecord"),
            Screenshot = bench.Record("screenshot"),
            CommandPalette = bench.Record("commandPalette"),
        });

        EditorAppActions.RegisterHelpActions(bench.Actions, new HelpActions
        {
            About = bench.Record("about"),
        });
    }

    /// One registered action as the surfaces read it.
    private readonly struct Row
    {
        internal Row(string id, string label, string menuPath, int menuOrder, string keys = "",
            string alternateKeys = "", bool readOnly = false, bool toggle = false)
        {
            Id = id;
            Label = label;
            MenuPath = menuPath;
            MenuOrder = menuOrder;
            Keys = keys;
            AlternateKeys = alternateKeys;
            ReadOnly = readOnly;
            Toggle = toggle;
        }

        internal string Id { get; }

        internal string Label { get; }

        internal string MenuPath { get; }

        internal int MenuOrder { get; }

        internal string Keys { get; }

        internal string AlternateKeys { get; }

        internal bool ReadOnly { get; }

        internal bool Toggle { get; }
    }

    /// A page with a title the hooks record; its edits are AddOne commands on Value.
    private sealed class TestPage : EditorPage
    {
        private readonly string m_title;

        internal TestPage(string title) => m_title = title;

        internal int Value { get; set; }

        public override string Title => m_title;

        public override Result Save() => Result.Ok;
    }

    /// One reversible edit: Value up by one.
    private sealed class AddOne : EditorCommand
    {
        private readonly TestPage m_page;

        internal AddOne(TestPage page) => m_page = page;

        public override string TypeId => "add_one";

        public override bool Execute()
        {
            m_page.Value++;
            return true;
        }

        public override void Undo() => m_page.Value--;
    }

    /// A registry, a context whose status lines land in Events beside the hooks' runs, and a
    /// scratch project to open in it.
    private sealed class Bench : IDisposable
    {
        private string m_dir = string.Empty;

        internal Bench()
        {
            Context.OnStatus = text => Events.Add("status:" + text);
            Context.OnCookRequested = Cooks.Add;
        }

        internal EditorActionRegistry Actions { get; } = new EditorActionRegistry();

        internal EditorContext Context { get; } = new EditorContext();

        internal List<string> Events { get; } = [];

        /// The rebuild flag of each cook the context was asked for.
        internal List<bool> Cooks { get; } = [];

        internal EditorProject? Project { get; private set; }

        /// A scratch project, open in the context.
        internal void OpenProject(string leaf)
        {
            m_dir = CorePath.Join(FileSystem.CurrentDirectory,
                string.Create(CultureInfo.InvariantCulture, $"scratch_{leaf}_project"));
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "Actions").IsOk);

            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);
        }

        /// A hook that records `name` when it runs.
        internal System.Action Record(string name) => () => Events.Add(name);

        /// A page hook that records `name:` and the page title when it runs.
        internal System.Action<EditorPage> RecordPage(string name) =>
            page => Events.Add(name + ":" + page.Title);

        /// The events so far, joined by ',', then forgotten.
        internal string Take()
        {
            string joined = string.Join(',', Events);
            Events.Clear();
            return joined;
        }

        internal bool Said(string expected) => Take() == expected;

        public void Dispose()
        {
            if (Project != null)
            {
                Context.SetProject(null);
                Project.Dispose();
                Project = null;
                _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            }
        }
    }

    /// The global log, kept in Log while it lives.
    private sealed class LogCapture : IDisposable
    {
        private readonly ILogger? m_previous;

        internal LogCapture()
        {
            m_previous = GlobalLogger.Detach();
            GlobalLogger.Init(Log);
        }

        internal EditorLogBuffer Log { get; } = new EditorLogBuffer();

        /// Whether a line logged since the last call contains `text`.
        internal bool Logged(string text, ref ulong since)
        {
            List<EditorLogEntry> entries = [];
            since = Log.CollectSince(since, entries);

            bool found = false;
            foreach (EditorLogEntry entry in entries)
            {
                if (entry.Message.Contains(text, StringComparison.Ordinal))
                {
                    found = true;
                }
            }

            return found;
        }

        public void Dispose()
        {
            _ = GlobalLogger.Detach();
            if (m_previous != null)
            {
                GlobalLogger.Init(m_previous);
            }
        }
    }
}
