using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Http;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;
using Thread = System.Threading.Thread;

namespace Diligent.Editor.App.Tests;

/// EditorMcpService, headless, over REAL loopback against a scratch project: the command line's
/// port before the preference's, the host's surface (the engine tools, host_info, the pages, the
/// windows, the profiler and the application's own) and its hooks reached by real calls, the
/// status lines and the log while it runs, the token minted once and saved, a start refused when
/// disabled or without a log capture, a second start and a second stop harmless, a port in use
/// reported, and Preferences' Save starting and stopping it. With no project (the project
/// manager's), the editor's own tools serve and the project's refuse. Ports come from the OS (a
/// listener on port 0, closed before the host takes it), so a running editor's 7405 is never
/// touched; the user data directory is a scratch folder, so the user's own token is never touched
/// either.
[Collection("GlobalLogger")]
public class EditorMcpServiceTests
{
    private const string Token = "sekrit";

    [Fact]
    public void StartsOnTheCommandLinesPortServesItsSurfaceAndStops()
    {
        using Bench bench = new Bench("mcp_service_serve");
        ushort preferencePort = FreePort();
        ushort commandLinePort = FreePort();
        while (commandLinePort == preferencePort)
        {
            commandLinePort = FreePort();
        }

        // --mcp alone turns it on.
        bench.Preference.Enabled = false;
        bench.Preference.Port = preferencePort;
        bench.Preference.Token = Token;

        EditorMcpServiceServices services = bench.Services();
        services.ForceEnabled = true;
        services.Port = commandLinePort;

        using EditorMcpService service = new EditorMcpService(services);
        Assert.False(service.IsRunning);
        Assert.Null(service.Host);

        // The project's plugins' export hooks, which project_export through this host runs.
        ExportPluginServices hooks = new ExportPluginServices();
        bench.Context.ExportHooks = hooks;
        try
        {
            Assert.True(service.Start(bench.Project));
            Assert.Same(hooks, service.Session.ExportHooks);
            Assert.True(service.IsRunning);
            Assert.NotNull(service.Host);
            Assert.True(service.Host.IsRunning);

            // The command line's port wins over the preference's.
            Assert.Equal(commandLinePort, service.Host.BoundPort);
            Assert.True(bench.HasEvent("addTools"));

            // The token was there: kept, written to the token file, the settings not saved.
            Assert.Equal(Token, bench.Preference.Token);
            Assert.Equal(Token, ReadText(CorePath.Join(bench.UserData,
                EditorMcpHost.TokenFileName)));
            Assert.False(FileSystem.FileExists(CorePath.Join(bench.UserData,
                EditorSettingsStore.FileName)));

            // What the user sees while it runs: the status line and the log name the port.
            Assert.True(bench.HasSaid(string.Create(CultureInfo.InvariantCulture,
                $"MCP host on 127.0.0.1:{commandLinePort}")));
            Assert.True(bench.Logged(LogLevel.Information,
                string.Create(CultureInfo.InvariantCulture,
                    $"listening on 127.0.0.1:{commandLinePort}")));

            Guid pageId = Guid.NewGuid();
            string pageArgument = string.Create(CultureInfo.InvariantCulture,
                $"{{\"guid\":\"{pageId}\"}}");
            ushort port = commandLinePort;

            JsonValue? info = null;
            JsonValue? projectInfo = null;
            JsonValue? tools = null;
            JsonValue? opened = null;
            JsonValue? closed = null;
            JsonValue? screenshot = null;
            bool done = false;
            Thread client = new Thread(() =>
            {
                info = Call(port, ToolCall(1, "host_info", "{}"));
                projectInfo = Call(port, ToolCall(2, "project_info", "{}"));
                tools = Call(port, "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/list\"}");
                opened = Call(port, ToolCall(4, "page_open", pageArgument));
                closed = Call(port, ToolCall(5, "page_close", pageArgument));
                screenshot = Call(port, ToolCall(6, "editor_screenshot", "{}"));
                done = true;
            });

            client.Start();
            for (int i = 0; (i < 5000) && !done; i++)
            {
                // The calls are answered here, on this thread.
                service.Pump();
                Thread.Sleep(1);
            }

            client.Join();

            // host_info: the editor's host over the project it was started on, with its build
            // stamp.
            Assert.NotNull(info);

            JsonValue infoPayload = Payload(info);
            Assert.Equal("engine-editor-mcp", infoPayload.Get("serverName")!.AsString());
            Assert.Equal(EditorMcpService.BuildStamp(),
                infoPayload.Get("buildStamp")!.AsString());
            Assert.Equal("Hosted",
                infoPayload.Get("host")!.Get("projectName")!.AsString());

            // project_info answers for the same project.
            Assert.NotNull(projectInfo);
            Assert.Equal("Hosted", Payload(projectInfo).Get("name")!.AsString());

            // The surface: the engine tools, host_info, the pages, the windows, the input tools,
            // the profiler and the application's own, each once.
            Assert.NotNull(tools);

            JsonValue listed = tools.Get("result")!.Get("tools")!;
            Assert.Equal(EngineTools.EngineToolCount + 1 + EditorPageTools.PageToolCount
                + EditorWindowTools.WindowToolCount + EditorInputTools.InputToolCount
                + EditorProfilerTools.ProfilerToolCount + 1, listed.Count);

            List<string> names = [];
            for (int i = 0; i < listed.Count; i++)
            {
                names.Add(listed.At(i)!.Get("name")!.AsString());
            }

            foreach (string expected in new[]
            {
                "host_info", "page_list", "page_close", "editor_screenshot", "editor_click",
                "profiler_capture", "app_tool",
            })
            {
                Assert.Contains(expected, names);
            }

            // The page tools reach the application's open and close.
            Assert.NotNull(opened);
            Assert.False(IsError(opened));
            Assert.True(bench.HasEvent(string.Create(CultureInfo.InvariantCulture,
                $"open {pageId}")));
            Assert.NotNull(closed);
            Assert.False(IsError(closed));
            Assert.True(bench.HasEvent(string.Create(CultureInfo.InvariantCulture,
                $"close {pageId}")));
            Assert.Empty(bench.Context.OpenPages);

            // The screenshot asked the application for its windows; with none it fails.
            Assert.NotNull(screenshot);
            Assert.True(IsError(screenshot));
            Assert.True(bench.HasEvent("windows"));

            // Every finished call is said on the status line.
            Assert.True(bench.HasSaid("MCP: host_info done"));
            Assert.True(bench.HasSaid("MCP: page_open done"));
            Assert.True(bench.HasSaid("MCP: editor_screenshot failed"));

            service.Stop();
            Assert.False(service.IsRunning);
            Assert.Null(service.Host);
            Assert.Null(service.Session.ExportHooks);
            Assert.True(PortIsFree(commandLinePort));

            // Without the command line's port, the preference's.
            services.Port = 0;
            Assert.True(service.Start(bench.Project));
            Assert.Equal(preferencePort, service.Host!.BoundPort);
            service.Stop();
            Assert.True(PortIsFree(preferencePort));
        }
        finally
        {
            bench.Context.ExportHooks = null;
        }
    }

    [Fact]
    public void DisabledOrWithoutALogCaptureItDoesNotStart()
    {
        using Bench bench = new Bench("mcp_service_disabled");
        bench.Preference.Enabled = false;
        bench.Preference.Port = 0;

        EditorMcpServiceServices services = bench.Services();
        using EditorMcpService service = new EditorMcpService(services);

        // Neither the preference nor the command line: nothing starts, nothing is minted.
        Assert.False(service.Start(bench.Project));
        Assert.False(service.IsRunning);
        Assert.Equal(string.Empty, bench.Preference.Token);
        Assert.False(bench.HasEvent("addTools"));

        // Nor in the project manager.
        Assert.False(service.EnsureRunning());
        Assert.False(service.IsRunning);
        bench.Preference.Enabled = true;

        // No log capture: log_read would have nothing to serve, so the host does not start.
        services.Log = null;
        Assert.False(service.Start(bench.Project));
        Assert.False(service.IsRunning);
        Assert.True(bench.Logged(LogLevel.Warning, "no log capture was installed"));
        Assert.Equal(string.Empty, bench.Preference.Token);

        // With one, the preference alone starts it.
        services.Log = bench.Log;
        Assert.True(service.Start(bench.Project));
        Assert.True(service.IsRunning);
    }

    [Fact]
    public void TheFirstEnableMintsTheTokenOnceAndSavesIt()
    {
        using Bench bench = new Bench("mcp_service_mint");
        bench.Preference.Enabled = true;

        // The OS's choice.
        bench.Preference.Port = 0;

        using EditorMcpService service = new EditorMcpService(bench.Services());
        Assert.Equal(string.Empty, bench.Preference.Token);
        Assert.True(service.Start(bench.Project));

        string token = bench.Preference.Token;
        Assert.Equal(36, token.Length);

        // The token file and the saved settings carry it, under the services' user data folder.
        Assert.Equal(token, ReadText(CorePath.Join(bench.UserData,
            EditorMcpHost.TokenFileName)));

        SettingsStore saved = new SettingsStore();
        Assert.True(EditorSettingsStore.Load(new NativeFileSystem(bench.UserData), saved).IsOk);
        Assert.Equal(token, saved.Section<EditorMcpSettings>().Token);

        // Kept from then on: a second start serves the same secret.
        service.Stop();
        Assert.True(service.Start(bench.Project));
        Assert.Equal(token, bench.Preference.Token);
    }

    /// The host's tools read and write by a given path only in the project, the user data and temp
    /// folders, the data root and the folders the settings allow; the allowed folders are kept
    /// with the settings.
    [Fact]
    public void TheHostAllowsTheProjectAndTheSettingsFoldersOnly()
    {
        using Bench bench = new Bench("mcp_service_paths");
        bench.Preference.Enabled = true;
        bench.Preference.Port = 0;
        bench.Preference.AllowedFolders.Add("/mcp_allowed_downloads");

        using EditorMcpService service = new EditorMcpService(bench.Services());

        // Mints the token, so the settings are saved.
        Assert.True(service.Start(bench.Project));

        McpPathPolicy policy = service.Host!.Server.Paths;
        Assert.True(policy.Check(CorePath.Join(bench.ProjectDir, "Sources/rock.png"),
            out _, out string refusal), refusal);
        Assert.True(policy.Check(CorePath.Join(bench.UserData, "screenshots/a.png"), out _,
            out refusal), refusal);
        Assert.True(policy.Check("/mcp_allowed_downloads/rock.glb", out _, out refusal),
            refusal);
        Assert.False(policy.Check("/mcp_not_allowed/rock.glb", out _, out refusal));
        Assert.Contains("allowedFolders", refusal, StringComparison.Ordinal);

        SettingsStore saved = new SettingsStore();
        Assert.True(EditorSettingsStore.Load(new NativeFileSystem(bench.UserData), saved).IsOk);

        List<string> folders = saved.Section<EditorMcpSettings>().AllowedFolders;
        Assert.Single(folders);
        Assert.Equal("/mcp_allowed_downloads", folders[0]);
    }

    /// A folder this run was started with (--mcp-allow-path) is in the tools' reach for the run;
    /// one it was not is not, and the preference is untouched. The allowed folders were a saved
    /// preference alone, so a game's tools beside its project could not reach them for one
    /// session.
    [Fact]
    public void AFolderThisRunWasStartedWithIsInReachAndThePreferenceIsUntouched()
    {
        using Bench bench = new Bench("mcp_service_run_paths");
        bench.Preference.Enabled = true;
        bench.Preference.Port = 0;

        EditorMcpServiceServices services = bench.Services();
        services.AllowedFolders.Add("/mcp_run_outside");

        using EditorMcpService service = new EditorMcpService(services);
        Assert.True(service.Start(bench.Project));

        McpPathPolicy policy = service.Host!.Server.Paths;
        Assert.True(policy.Check("/mcp_run_outside/generated/Hud.xml", out _,
            out string refusal), refusal);
        Assert.False(policy.Check("/mcp_run_other/Hud.xml", out _, out refusal));
        Assert.Empty(bench.Preference.AllowedFolders);
    }

    /// The open project's folders outside it reach the tools once the user approved them for it; a
    /// folder it lists that the user has not answered does not, and is asked once: a yes reaches
    /// it at once and is kept, so the next start asks nothing.
    [Fact]
    public void TheProjectsApprovedFoldersAreInReachAndAnUnansweredOneIsAskedOnce()
    {
        using Bench bench = new Bench("mcp_service_project_folders");
        bench.Preference.Enabled = true;
        bench.Preference.Port = 0;
        bench.Project.Settings.McpFolders.Add("../mcp_folders_game");
        bench.Project.Settings.McpFolders.Add("../mcp_folders_art");

        List<string> listed = [];
        McpFolders.Resolve(bench.Project.Directory, bench.Project.Settings, listed);

        SettingsStore store = new SettingsStore();
        store.Section<McpFolderAnswers>().Record(
            McpFolders.ProjectKey(bench.Project.Directory), listed[0], true);
        Assert.True(McpFolders.Save(new NativeFileSystem(bench.UserData), store).IsOk);

        EditorMcpServiceServices services = bench.Services();
        List<string> asked = [];
        int asks = 0;
        services.AskProjectFolders = (project, folders) =>
        {
            asks++;
            asked.Clear();
            asked.AddRange(folders);
        };

        using EditorMcpService service = new EditorMcpService(services);
        Assert.True(service.Start(bench.Project));
        Assert.True(service.Host!.Server.Paths.Check(
            CorePath.Join(listed[0], "generated/Hud.xml"), out _, out string refusal), refusal);
        Assert.False(service.Host.Server.Paths.Check(CorePath.Join(listed[1], "Rock.glb"),
            out _, out refusal));

        // The user is asked about the one not yet answered; yes reaches it at once and is kept.
        Assert.Equal(1, asks);
        Assert.Single(asked);
        Assert.Equal(listed[1], asked[0]);
        Assert.True(service.RecordProjectFolders(bench.Project, asked, true));
        Assert.True(service.Host.Server.Paths.Check(CorePath.Join(listed[1], "Rock.glb"),
            out _, out refusal), refusal);
        service.Stop();

        // Answered: not asked again, and both reached.
        Assert.True(service.Start(bench.Project));
        Assert.Equal(1, asks);
        Assert.True(service.Host!.Server.Paths.Check(CorePath.Join(listed[1], "Rock.glb"),
            out _, out refusal), refusal);
    }

    [Fact]
    public void StartingWhileRunningAndStoppingWhenStoppedAreHarmless()
    {
        using Bench bench = new Bench("mcp_service_twice");
        bench.Preference.Enabled = true;
        bench.Preference.Token = Token;

        ushort port = FreePort();
        EditorMcpServiceServices services = bench.Services();
        services.Port = port;
        using (EditorMcpService service = new EditorMcpService(services))
        {
            // None runs: nothing.
            service.Stop();
            Assert.False(service.IsRunning);
            Assert.True(service.Start(bench.Project));

            // Again while running: the first host goes before the second binds the same port.
            Assert.True(service.Start(bench.Project));
            Assert.True(service.IsRunning);
            Assert.Equal(port, service.Host!.BoundPort);
            Assert.True(service.Host.IsRunning);
            service.Stop();
            service.Stop();
            Assert.False(service.IsRunning);
            Assert.True(PortIsFree(port));

            // Nothing to pump: nothing happens.
            service.Pump();

            // Running when it goes: its disposal stops the host.
            Assert.True(service.Start(bench.Project));
            Assert.False(PortIsFree(port));
        }

        Assert.True(PortIsFree(port));
    }

    [Fact]
    public void APortInUseIsReported()
    {
        using Bench bench = new Bench("mcp_service_taken");
        bench.Preference.Enabled = true;
        bench.Preference.Token = Token;

        // Another editor, as far as this one knows.
        Net.TcpListener? holder = new Net.TcpListener(0, true);
        Assert.True(holder.IsOpen);

        ushort port = holder.BoundPort;
        EditorMcpServiceServices services = bench.Services();
        services.Port = port;

        using EditorMcpService service = new EditorMcpService(services);
        Assert.False(service.Start(bench.Project));
        Assert.False(service.IsRunning);
        Assert.Null(service.Host);

        // Said in the log, with the way out; the status line does not claim a host.
        Assert.True(bench.Logged(LogLevel.Warning, string.Create(CultureInfo.InvariantCulture,
            $"could not listen on 127.0.0.1:{port}")));
        Assert.False(bench.HasSaid(string.Create(CultureInfo.InvariantCulture,
            $"MCP host on 127.0.0.1:{port}")));

        // The port freed, the same service starts on it.
        holder.Dispose();
        holder = null;
        Assert.True(service.Start(bench.Project));
        Assert.Equal(port, service.Host!.BoundPort);
    }

    /// Preferences' Save over a real host, as the application wires it (the open project's host
    /// started again over the saved section): enabled, the host starts; turned off, it stops and
    /// lets the port go.
    [Fact]
    public void PreferencesSaveStartsOrStopsTheHostOverTheOpenProject()
    {
        using Bench bench = new Bench("mcp_service_preferences");
        bench.Preference.Token = Token;

        ushort port = FreePort();
        EditorMcpServiceServices services = bench.Services();

        // The command line's: the preference's port stays the dialog's.
        services.Port = port;

        using EditorMcpService service = new EditorMcpService(services);
        SceneRoot root = GuiFixtures.NewScene();
        EditorProject project = bench.Project;
        EditorPreferencesDialog dialog = new EditorPreferencesDialog(
            new EditorPreferencesServices
            {
                User = bench.UserSettings,
                McpChanged = () => service.Start(project),
            },
            MarkupFixtures.LoadMarkup(EditorPreferencesDialog.MarkupPath));

        CheckBox? enabled = dialog.Window!.FindElement("pref-mcp-enabled") as CheckBox;
        Assert.NotNull(enabled);

        Assert.True(dialog.Open(root));
        Assert.False(enabled.Checked);
        Assert.True(enabled.HandleActivate());
        Assert.True(dialog.Save());
        Assert.True(service.IsRunning);
        Assert.Equal(port, service.Host!.BoundPort);
        Assert.Equal(Token, bench.Preference.Token);

        Assert.True(dialog.Open(root));
        Assert.True(enabled.Checked);
        Assert.True(enabled.HandleActivate());
        Assert.True(dialog.Save());
        Assert.False(service.IsRunning);
        Assert.True(PortIsFree(port));
        dialog.Detach();
    }

    /// The project manager's host: enabled, it serves with no project, once however often the
    /// manager shows; host_info says so, the project's tools refuse, the editor's answer, and the
    /// manager's GUI is reached as a user would.
    [Fact]
    public void WithNoProjectItServesTheManagerAndTheProjectsToolsRefuse()
    {
        using Bench bench = new Bench("mcp_service_manager");
        bench.Preference.Enabled = false;
        bench.Preference.Token = Token;

        ushort port = FreePort();

        // The manager over the window: a button to find.
        SceneRoot root = GuiFixtures.NewScene(400.0f, 300.0f);
        Button samples = new Button
        {
            Id = "manager-tab-samples",
            Text = "Samples",
            Position = new Float2(10.0f, 10.0f),
            Size = new Float2(80.0f, 30.0f),
        };

        root.AddChild(samples);
        root.UpdateLayout();

        EditorMcpServiceServices services = bench.Services();
        services.Port = port;
        services.GuiRoot = () => root;

        using EditorMcpService service = new EditorMcpService(services);

        // Not enabled, no host: the user never asked for one.
        Assert.False(service.EnsureRunning());
        Assert.False(service.IsRunning);

        // The user's Start (the MCP panel's) runs it whatever the preference says; their Stop
        // holds, over the manager and every project, until they start it again or the preferences
        // change.
        Assert.True(service.StartByUser(null));
        Assert.Equal(port, service.Port);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"http://127.0.0.1:{port}/mcp"), service.ConnectCommand(),
            StringComparison.Ordinal);
        service.StopByUser();
        Assert.False(service.IsRunning);
        Assert.True(service.IsStopHeld);
        Assert.Equal(0, service.Port);
        Assert.Equal(string.Empty, service.ConnectCommand());
        Assert.False(service.EnsureRunning());

        // The preferences changed, and they say off.
        service.Restart(null);
        Assert.False(service.IsStopHeld);
        Assert.False(service.IsRunning);

        // The activity kept the host's own events.
        Assert.Equal(2, service.Activity.Count);
        Assert.StartsWith("Listening on 127.0.0.1:", service.Activity[0].Tool,
            StringComparison.Ordinal);
        Assert.Equal("Stopped", service.Activity[1].Tool);
        service.Activity.Clear();

        services.ForceEnabled = true;
        Assert.True(service.EnsureRunning());
        Assert.Equal(port, service.Host!.BoundPort);

        EditorMcpHost host = service.Host;
        Assert.True(service.EnsureRunning());
        Assert.Same(host, service.Host);

        string guidArgument = string.Create(CultureInfo.InvariantCulture,
            $"{{\"guid\":\"{Guid.NewGuid()}\"}}");
        JsonValue? info = null;
        JsonValue? assets = null;
        JsonValue? opened = null;
        JsonValue? scene = null;
        JsonValue? pages = null;
        JsonValue? log = null;
        JsonValue? found = null;
        bool done = false;
        Thread client = new Thread(() =>
        {
            _ = Call(port,
                "{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"initialize\",\"params\":"
                + "{\"protocolVersion\":\"2025-06-18\",\"clientInfo\":"
                + "{\"name\":\"test-agent\",\"version\":\"1.0\"}}}");
            info = Call(port, ToolCall(1, "host_info", "{}"));
            assets = Call(port, ToolCall(2, "asset_list", "{}"));
            opened = Call(port, ToolCall(3, "page_open", guidArgument));
            scene = Call(port, ToolCall(4, "scene_validate", guidArgument));
            pages = Call(port, ToolCall(5, "page_list", "{}"));
            log = Call(port, ToolCall(6, "log_read", "{\"limit\":5}"));
            found = Call(port,
                ToolCall(7, "editor_find", "{\"target\":\"#manager-tab-samples\"}"));
            done = true;
        });

        client.Start();
        for (int i = 0; (i < 5000) && !done; i++)
        {
            service.Pump();
            Thread.Sleep(1);
        }

        client.Join();

        // host_info: the manager, no project.
        Assert.NotNull(info);
        Assert.False(IsError(info));

        JsonValue infoPayload = Payload(info);
        Assert.False(infoPayload.Get("host")!.Get("projectOpen")!.AsBool());
        Assert.Equal("projectManager", infoPayload.Get("host")!.Get("screen")!.AsString());
        Assert.Null(infoPayload.Get("host")!.Get("projectName"));

        // The project's tools refuse, naming the fix; nothing was asked to open.
        foreach (JsonValue? refused in new[] { assets, opened, scene })
        {
            Assert.NotNull(refused);
            Assert.True(IsError(refused));
            Assert.Contains(McpTools.NoProject,
                refused.Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString(),
                StringComparison.Ordinal);
        }

        foreach (string recorded in bench.Events)
        {
            Assert.False(recorded.StartsWith("open ", StringComparison.Ordinal));
        }

        // The editor's own answer: no pages, the log, and the manager's GUI.
        Assert.NotNull(pages);
        Assert.False(IsError(pages));
        Assert.Equal(0, Payload(pages).Get("pages")!.Count);
        Assert.NotNull(log);
        Assert.False(IsError(log));
        Assert.NotNull(found);
        Assert.False(IsError(found));

        JsonValue foundPayload = Payload(found);
        Assert.Equal(1, foundPayload.Get("count")!.AsInt());
        Assert.Equal("Samples", foundPayload.Get("nodes")!.At(0)!.Get("text")!.AsString());

        // The activity: the host listening, the client, then each call in order with its outcome.
        McpActivity activity = service.Activity;
        Assert.Equal("test-agent", service.ClientName);

        List<string> seen = [];
        for (int i = 0; i < activity.Count; i++)
        {
            McpActivity.Entry entry = activity[i];
            seen.Add(entry.IsCall
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Tool}:{((entry.Outcome == McpActivity.Outcome.Failed) ? "failed" : "done")}")
                : entry.Tool);
        }

        Assert.Equal(9, seen.Count);
        Assert.StartsWith("Listening on 127.0.0.1:", seen[0], StringComparison.Ordinal);
        Assert.Equal("test-agent 1.0 connected", seen[1]);
        Assert.Equal("host_info:done", seen[2]);
        Assert.Equal("asset_list:failed", seen[3]);
        Assert.Equal("editor_find:done", seen[8]);
        Assert.Equal(guidArgument, activity[4].Arguments);

        // The user's Stop holds even over --mcp.
        service.StopByUser();
        Assert.False(service.EnsureRunning());
        Assert.True(PortIsFree(port));
    }

    /// A port nothing listens on now: the OS's choice, its listener closed again.
    private static ushort FreePort()
    {
        using Net.TcpListener probe = new Net.TcpListener(0, true);
        Assert.True(probe.IsOpen);
        return probe.BoundPort;
    }

    /// Whether `port` can be listened on now, i.e. nothing holds it.
    private static bool PortIsFree(ushort port)
    {
        using Net.TcpListener probe = new Net.TcpListener(port, true);
        return probe.IsOpen;
    }

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk);
        return System.Text.Encoding.UTF8.GetString([.. bytes]);
    }

    /// One tools/call from the client thread: the parsed response, or null on a transport
    /// failure.
    private static JsonValue? Call(ushort port, string body)
    {
        HttpRequest request = new HttpRequest("POST", "/mcp");
        request.AddHeader("Authorization", "Bearer " + Token);
        request.AddHeader("Content-Type", "application/json");
        request.SetBodyText(body);
        if (!HttpClient.Fetch("127.0.0.1", port, request, out HttpResponse? response, out _)
            || (response == null) || (response.Status != 200))
        {
            return null;
        }

        return JsonValue.Parse(response.BodyText);
    }

    private static string ToolCall(int id, string tool, string arguments) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{{\"jsonrpc\":\"2.0\",\"id\":{id},\"method\":\"tools/call\",\"params\":"
            + $"{{\"name\":\"{tool}\",\"arguments\":{arguments}}}}}");

    /// A finished tool's JSON payload out of the tools/call envelope.
    private static JsonValue Payload(JsonValue response) =>
        JsonValue.Parse(
            response.Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString())!;

    private static bool IsError(JsonValue response) =>
        response.Get("result")?.Get("isError")?.AsBool() ?? false;

    private sealed class TestPage : EditorPage
    {
        internal TestPage(Guid asset) => InstanceId = asset;

        public override string Title => "test";

        public override Result Save() => Result.Ok;
    }

    /// The services a service runs on; the status lines land in Said, the hooks in Events, and the
    /// global log in Log for the run of the bench.
    private sealed class Bench : IDisposable
    {
        private readonly ILogger? m_previousLogger;

        internal Bench(string leaf)
        {
            EditorSerializables.RegisterAll();

            string cwd = FileSystem.CurrentDirectory;
            ProjectDir = CorePath.Join(cwd,
                string.Create(CultureInfo.InvariantCulture, $"scratch_{leaf}_project"));
            UserData = CorePath.Join(cwd,
                string.Create(CultureInfo.InvariantCulture, $"scratch_{leaf}_userdata"));
            _ = FileSystem.RemoveDirectoryRecursive(ProjectDir);
            _ = FileSystem.RemoveDirectoryRecursive(UserData);
            Assert.True(EditorProject.Create(ProjectDir, "Hosted").IsOk);

            EditorProject? project = EditorProject.Open(ProjectDir);
            Assert.NotNull(project);
            Project = project;
            Context.OnStatus = Said.Add;

            // The bench's.
            m_previousLogger = GlobalLogger.Detach();
            GlobalLogger.Init(Log);
        }

        internal EditorContext Context { get; } = new EditorContext();

        internal BuilderRegistry Builders { get; } = new BuilderRegistry();

        internal EditorCookService Cook { get; } = new EditorCookService();

        internal SettingsStore UserSettings { get; } = new SettingsStore();

        internal EditorLogBuffer Log { get; } = new EditorLogBuffer();

        internal EditorProject Project { get; }

        internal List<string> Said { get; } = [];

        internal List<string> Events { get; } = [];

        internal string ProjectDir { get; }

        internal string UserData { get; }

        internal EditorMcpSettings Preference => UserSettings.Section<EditorMcpSettings>();

        /// The services over this bench, every hook recording.
        internal EditorMcpServiceServices Services()
        {
            EditorMcpServiceServices services = new EditorMcpServiceServices
            {
                Context = Context,
                Cook = Cook,
                Builders = Builders,
                UserSettings = UserSettings,
                Log = Log,
                UserDataDirectory = UserData,
                OpenPage = id =>
                {
                    Events.Add(string.Create(CultureInfo.InvariantCulture, $"open {id}"));
                    return Context.AdoptPage(new TestPage(id));
                },
                ClosePage = page =>
                {
                    Events.Add(string.Create(CultureInfo.InvariantCulture,
                        $"close {page.InstanceId}"));
                    Context.ClosePage(page);
                },
                Windows = outWindows => Events.Add("windows"),
                AddTools = server =>
                {
                    Events.Add("addTools");
                    server.RegisterTool("app_tool", "the application's own",
                        new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
                        (JsonValue arguments, JsonValue outResult, out string outError) =>
                        {
                            outError = string.Empty;
                            return ToolOutcome.Answered;
                        });
                },
            };

            return services;
        }

        internal bool HasSaid(string text) => Said.Contains(text);

        internal bool HasEvent(string name) => Events.Contains(name);

        /// A line at `level` in the captured log, its category "MCP" (the buffer splits the
        /// "MCP: " prefix off), its message containing `text`.
        internal bool Logged(LogLevel level, string text)
        {
            List<EditorLogEntry> entries = [];
            _ = Log.CollectSince(0, entries);
            foreach (EditorLogEntry entry in entries)
            {
                if ((entry.Level == level) && (entry.Category == "MCP")
                    && entry.Message.Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public void Dispose()
        {
            _ = GlobalLogger.Detach();
            if (m_previousLogger != null)
            {
                GlobalLogger.Init(m_previousLogger);
            }

            Cook.Shutdown();

            // Closed before its folder goes.
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(ProjectDir);
            _ = FileSystem.RemoveDirectoryRecursive(UserData);
        }
    }
}
