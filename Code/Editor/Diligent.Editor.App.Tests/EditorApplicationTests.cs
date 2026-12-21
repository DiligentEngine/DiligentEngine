using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// EditorApplication's lifecycle, headless. With no window OnStartup starts nothing and
/// OnShutdown has nothing to stop, however often. The parts that need no window start in order
/// (export, the MCP host, the editor-wide actions), once however often asked: the actions
/// registered are the ones this lifecycle can run, Exit reaching the host, Reset Layout the dock
/// and the cooks, the Game tab and Save off with no project; they stop in the order shutdown
/// needs, leaving no project and no MCP host. Close Project hands back to the launcher and exits,
/// and with no launcher to go to stays and says so. A thumbnail the
/// thumbnail service says is ready is told to the context's thumbnail listeners (the assets
/// browser's).
///
/// Not here: a project opened through the application, since the session then saves the user's
/// editor.settings.xml (EditorSessionTests drive the session over services of their own); the
/// MCP host started, which mints and saves the user's token; and everything with a window or a
/// device: the GUI, the embedded runtime, the frames, the captures, About's message box.
public class EditorApplicationTests
{
    /// The editor-wide actions the lifecycle gives a hook to.
    private static readonly string[] Registered =
    [
        "file.save", "file.saveAs", "file.exit", "edit.undo", "edit.redo", "page.discardChanges",
        "edit.preferences", "project.settings", "project.export",
        "project.reportResourceMemory", "build.cookAll", "build.rebuildAll", "build.cookPage",
        "build.rebuildPage", "build.reimportPage", "game.play", "game.playNewInstance",
        "game.openSaves", "game.clearSaves", "view.resetLayout", "view.profiler",
        "profiler.record", "view.screenshot", "view.commandPalette", "help.about",
        "file.closeProject",
    ];

    /// The ones a later layer brings: no hook yet, so not registered.
    private static readonly string[] LeftOut = ["file.saveLayout"];

    /// Open With This Build starts the project's own editor as this run is: its data root, and
    /// MCP served as this run serves it, so an agent's port answers again in the new editor.
    [Fact]
    public void TheProjectsOwnEditorStartsServingMcpAsThisRunDoes()
    {
        EditorAppConfig config = new EditorAppConfig { DataRoot = "Data" };
        List<string> args = [];
        config.RelaunchArgs("Data/SampleProjects/NativeSample", args);
        Assert.Equal("--project Data/SampleProjects/NativeSample --data-root Data",
            string.Join(" ", args));

        args.Clear();
        config.McpEnabled = true;
        config.McpPort = 7420;
        config.McpAllowedFolders.Add("/tmp/shots");
        config.RelaunchArgs("Data/SampleProjects/NativeSample", args);
        Assert.Equal(
            "--project Data/SampleProjects/NativeSample --data-root Data --mcp --mcp-port 7420 "
                + "--mcp-allow-path /tmp/shots",
            string.Join(" ", args));
    }

    [Fact]
    public void WithNoWindowStartupStartsNothingAndShutdownHasNothingToStop()
    {
        HeadlessHost host = new HeadlessHost();
        bool registered = false;
        bool finished = false;
        EditorAppConfig config = new EditorAppConfig
        {
            RegisterEditors = (application, embeddedHost) => registered = true,
            StartupFinished = () => finished = true,
        };

        EditorApplication app = new EditorApplication(config);
        app.OnStartup(host);
        Assert.False(app.Window.IsOpen);
        Assert.Null(app.Export);
        Assert.Null(app.McpService);
        Assert.Equal(0, app.Context.Actions.Count);

        // No editors registered, no splash closed: nothing started.
        Assert.False(registered);
        Assert.False(finished);

        app.OnShutdown(host);

        // Again: nothing left to stop.
        app.OnShutdown(host);
        Assert.Null(app.Project);
        Assert.Equal(0, host.Exits);
    }

    [Fact]
    public void ThePartsStartOnceWithTheActionsTheLifecycleCanRun()
    {
        HeadlessHost host = new HeadlessHost();
        EditorApplication app = new EditorApplication(new EditorAppConfig());

        // The host kept; no window, so nothing more.
        app.OnStartup(host);
        app.StartParts();
        Assert.NotNull(app.Export);
        Assert.NotNull(app.McpService);

        // Not enabled, and no project.
        Assert.False(app.McpService.IsRunning);

        EditorActionRegistry actions = app.Context.Actions;
        foreach (string id in Registered)
        {
            Assert.True(actions.Find(id) != null, $"{id} registered");
        }

        foreach (string id in LeftOut)
        {
            Assert.True(actions.Find(id) == null, $"{id} left out until its layer");
        }

        // Again: the same parts, no action twice.
        EditorExport exportBefore = app.Export;
        EditorMcpService mcpBefore = app.McpService;
        int count = actions.Count;
        app.StartParts();
        Assert.Same(exportBefore, app.Export);
        Assert.Same(mcpBefore, app.McpService);
        Assert.Equal(count, actions.Count);

        // Exit asks the host at once with no page unsaved; the cooks, Project Settings, Export
        // and the Game tab need a project, Save and Save As a page; About, the screenshot, the
        // palette and Preferences do nothing with no interface and no window, and there is no
        // Export Templates.
        Assert.True(actions.Execute("file.exit").IsOk);
        Assert.Equal(1, host.Exits);
        Assert.True(Refused(actions, "file.saveAs"));
        Assert.True(Refused(actions, "build.cookAll"));
        Assert.True(Refused(actions, "build.rebuildAll"));
        Assert.True(Refused(actions, "build.cookPage"));
        Assert.True(Refused(actions, "build.rebuildPage"));
        Assert.True(Refused(actions, "build.reimportPage"));
        Assert.True(Refused(actions, "project.settings"));
        Assert.True(Refused(actions, "project.export"));
        Assert.True(Refused(actions, "game.play"));
        Assert.True(Refused(actions, "game.playNewInstance"));
        Assert.True(Refused(actions, "game.openSaves"));
        Assert.True(Refused(actions, "game.clearSaves"));
        Assert.True(Refused(actions, "file.save"));
        Assert.Equal(0, app.Pages.Count);
        Assert.True(actions.Execute("help.about").IsOk);
        Assert.True(actions.Execute("view.screenshot").IsOk);
        Assert.True(actions.Execute("view.commandPalette").IsOk);
        Assert.True(actions.Execute("edit.preferences").IsOk);
        Assert.Null(actions.Find("edit.exportTemplates"));

        // Reset Layout reaches the dock: unopened, its controller takes the default layout all
        // the same (a panel the layout names unregistered keeps its place).
        DockLayout layout = app.Dock.Controller.Layout;
        Assert.Equal(Docking.NoDock, layout.StackOf(EditorDock.PanelProject));
        Assert.True(actions.Execute("view.resetLayout").IsOk);
        Assert.Equal(layout.CentralStack, layout.StackOf(EditorDock.PanelProject));
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));

        app.OnShutdown(host);
    }

    /// Close Project starts the launcher (the one --launcher named, else the one the registry
    /// records as having run last) and the editor exits: it never runs without a project. With no
    /// launcher anywhere, the editor stays and says why; a launcher that does not start, the same.
    [Fact]
    public void CloseProjectHandsBackToTheLauncherAndExits()
    {
        string scratch = CorePath.Join(FileSystem.CurrentDirectory, "scratch_app_hand_back");
        _ = FileSystem.RemoveDirectoryRecursive(scratch);
        Assert.True(FileSystem.CreateDirectory(scratch));
        string named = CorePath.Join(scratch, "named-launcher");
        string last = CorePath.Join(scratch, "last-launcher");
        Assert.True(FileSystem.WriteFile(named, "#!/bin/sh\n"u8).IsOk);
        Assert.True(FileSystem.WriteFile(last, "#!/bin/sh\n"u8).IsOk);
        string editors = CorePath.Join(scratch, EditorRegistry.FileName);

        List<string> started = [];
        bool starts = true;
        EditorAppConfig config = new EditorAppConfig
        {
            LauncherPath = named,
            EditorsPath = editors,
            Launch = (executable, arguments) =>
            {
                started.Add(executable);
                return starts;
            },
        };
        List<string> notices = [];
        HeadlessHost host = new HeadlessHost();
        EditorApplication app = new EditorApplication(config);
        app.Context.OnNotice = (kind, message) => notices.Add(message);
        app.OnStartup(host);
        app.StartParts();
        EditorActionRegistry actions = app.Context.Actions;

        // The one that started it.
        Assert.True(actions.Execute("file.closeProject").IsOk);
        Assert.Equal([named], started);
        Assert.Equal(1, host.Exits);

        // Gone: the one that ran last.
        Assert.True(FileSystem.DeleteFile(named));
        Assert.True(new EditorRegistry(editors).RecordLauncher(last).IsOk);
        Assert.True(actions.Execute("file.closeProject").IsOk);
        Assert.Equal([named, last], started);
        Assert.Equal(2, host.Exits);

        // It does not start: the editor stays and says so.
        starts = false;
        Assert.True(actions.Execute("file.closeProject").IsOk);
        Assert.Equal(2, host.Exits);
        Assert.Contains("did not start", notices[^1], StringComparison.Ordinal);

        // None anywhere: nothing is started, and the editor stays.
        Assert.True(FileSystem.DeleteFile(last));
        Assert.True(actions.Execute("file.closeProject").IsOk);
        Assert.Equal(3, started.Count);
        Assert.Equal(2, host.Exits);
        Assert.Equal("No launcher was found to go back to; File > Exit closes the editor.",
            notices[^1]);

        app.OnShutdown(host);
        _ = FileSystem.RemoveDirectoryRecursive(scratch);
    }

    [Fact]
    public void ThePartsStopLeavingNoProjectAndNoMcpHost()
    {
        List<string> notices = [];
        HeadlessHost host = new HeadlessHost();
        EditorApplication app = new EditorApplication(new EditorAppConfig());
        app.Context.OnNotice = (kind, message) => notices.Add(message);
        app.OnStartup(host);
        app.StartParts();

        // Export is wired to the context, and with no project it says so.
        app.Export!.Run("Default", false);
        Assert.Single(notices);
        Assert.Equal("Open a project first.", notices[0]);
        Assert.False(app.Export.IsPending);

        app.StopParts();
        Assert.Null(app.Project);
        Assert.Null(app.Context.Project);

        // Released with the parts; the export stays until the application goes.
        Assert.Null(app.McpService);
        Assert.NotNull(app.Export);

        // Again: nothing left to stop.
        app.StopParts();
        app.OnShutdown(host);
        Assert.Null(app.McpService);
    }

    /// The thumbnail service's ready signal reaches the context's thumbnail listeners, the
    /// assets browser's among them: nothing else tells them.
    [Fact]
    public void AThumbnailReadyIsToldToTheContextsListeners()
    {
        EditorApplication app = new EditorApplication(new EditorAppConfig());
        ThumbnailService? thumbnails = app.Context.Thumbnails;
        Assert.NotNull(thumbnails);
        Assert.NotNull(thumbnails.OnThumbnailReady);

        List<Guid> heard = [];
        ulong listener = app.Context.AddThumbnailListener(heard.Add);

        // As the service fires it when a thumbnail lands.
        Guid id = new Guid(7, 7, 0, [0, 0, 0, 0, 0, 0, 0, 0]);
        thumbnails.OnThumbnailReady(id);
        Assert.Single(heard);
        Assert.Equal(id, heard[0]);

        app.Context.RemoveThumbnailListener(listener);
    }

    /// The registry refused `id` as not enabled (over no subject).
    private static bool Refused(EditorActionRegistry actions, string id)
    {
        Result result = actions.Execute(id);
        return result.IsError && (result.Error == ErrorCode.NotSupported);
    }

    /// No shell, no graphics, no windows; it counts the exits asked of it.
    private sealed class HeadlessHost : IApplicationHost
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public int Exits { get; private set; }

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0) => Exits++;
    }
}
