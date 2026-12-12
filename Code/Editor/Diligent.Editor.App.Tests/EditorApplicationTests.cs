using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Graphics;
using Diligent.GUI;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// EditorApplication's lifecycle, headless. With no window OnStartup starts nothing and
/// OnShutdown has nothing to stop, however often. The parts that need no window start in order
/// (export, the MCP host, the editor-wide actions), once however often asked: the actions
/// registered are the ones this lifecycle can run, Exit reaching the host, Reset Layout the dock
/// and the cooks, the Game tab and Save off with no project; they stop in the order shutdown
/// needs, leaving no project and no MCP host. Close Project is offered only when the project
/// manager launched the editor, and with no window the manager never shows. A thumbnail the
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
        "edit.preferences", "edit.exportTemplates", "project.settings", "project.export",
        "project.reportResourceMemory", "build.cookAll", "build.rebuildAll", "build.cookPage",
        "build.rebuildPage", "build.reimportPage", "game.play", "game.playNewInstance",
        "game.openSaves", "game.clearSaves", "view.resetLayout", "view.profiler",
        "profiler.record", "view.screenshot", "view.commandPalette", "help.about",
    ];

    /// The ones a later layer brings: no hook yet, so not registered. Close Project is here
    /// because a project given on the command line keeps its one project.
    private static readonly string[] LeftOut = ["file.saveLayout", "file.closeProject"];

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
        // palette, Preferences and Export Templates do nothing with no interface and no window.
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
        Assert.True(actions.Execute("edit.exportTemplates").IsOk);

        // Reset Layout reaches the dock: unopened, its controller takes the default layout all
        // the same (a panel the layout names unregistered keeps its place).
        DockLayout layout = app.Dock.Controller.Layout;
        Assert.Equal(Docking.NoDock, layout.StackOf(EditorDock.PanelProject));
        Assert.True(actions.Execute("view.resetLayout").IsOk);
        Assert.Equal(layout.CentralStack, layout.StackOf(EditorDock.PanelProject));
        Assert.NotEqual(Docking.NoDock, layout.StackOf(EditorDock.PanelConsole));

        app.OnShutdown(host);
    }

    [Fact]
    public void CloseProjectIsOfferedOnlyWhenTheManagerLaunchedTheEditor()
    {
        HeadlessHost host = new HeadlessHost();
        EditorApplication app = new EditorApplication(new EditorAppConfig
        {
            StartInProjectManager = true,
        });

        // No window: the manager never shows.
        app.OnStartup(host);
        app.StartParts();
        Assert.NotNull(app.ManagerMode);
        Assert.Null(app.ManagerMode.View);

        EditorActionRegistry actions = app.Context.Actions;
        Assert.NotNull(actions.Find("file.closeProject"));

        // With no project it closes nothing and asks nothing.
        Assert.True(actions.Execute("file.closeProject").IsOk);
        Assert.Null(app.Project);
        Assert.Null(app.ManagerMode.View);

        app.OnShutdown(host);

        // Shut down: nothing to reach. The Beef's manager part went with the window and its
        // property answered null; here the part stays and has nothing open.
        Assert.Null(app.ManagerMode.View);
        Assert.True(actions.Execute("file.closeProject").IsOk);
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
