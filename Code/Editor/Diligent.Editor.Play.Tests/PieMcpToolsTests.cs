using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Behavior;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Scene;
using Diligent.Input;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Editor.Play.Tests;

/// The PIE tools over a real EditorContext whose Game tabs are headless IPieInstancePage pages,
/// opened by stand-ins for the editor's game.play and game.playNewInstance actions: starting (the
/// wait for the cook and the first frame), addressing by id, a second instance beside the primary,
/// stopping one while the other runs, the list, a faulted run behavior in the state, and the
/// capture's frame-by-frame wait.
public class PieMcpToolsTests
{
    [Fact]
    public void StartStateStopAndASecondInstanceBesideThePrimary()
    {
        EditorContext context = new EditorContext();
        List<HeadlessPiePage> opened = [];
        ProjectOpen projectOpen = new ProjectOpen();
        RegisterPlayActions(context, opened, projectOpen);

        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        Assert.Equal(PieMcpTools.PieToolCount, server.ToolCount);
        Assert.Equal(8, PieMcpTools.PieToolCount);

        // Nothing open: the state names the fix; no project, and the play action refuses.
        Answer state = Call(server, "pie_state", "{}");
        Assert.False(state.Ok);
        Assert.StartsWith("no Game tab is open", state.Error, StringComparison.Ordinal);

        Answer start = Call(server, "pie_start", "{}");
        Assert.False(start.Ok);
        Assert.StartsWith("the editor refused 'game.play'", start.Error, StringComparison.Ordinal);
        Assert.Empty(opened);

        // The list answers, empty: what the project manager's host says with no project.
        Answer list = Call(server, "pie_list", "{}");
        Assert.True(list.Ok, list.Error);
        Assert.Equal(0.0, list.Payload!.Get("count")!.AsNumber());

        projectOpen.Open = true;

        // Start the primary: it waits on the cook, then on its first frame, then answers.
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_start", "{}", out Answer? answer));
        Assert.Single(opened);

        HeadlessPiePage primary = opened[0];
        Assert.True(primary.IsStarting);
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_start", "{}", out answer));
        primary.CookDone("Level1");
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_start", "{}", out answer));
        primary.Frame(0.016);
        Assert.Equal(LineState.Answered, Pump(server, "pie_start", "{}", out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("game-page", answer.Payload!.Get("pie")!.AsString());
        Assert.Equal("Level1", answer.Payload.Get("scene")!.AsString());
        Assert.True(answer.Payload.Get("running")!.AsBool());
        Assert.False(answer.Payload.Get("alreadyRunning")!.AsBool());
        Assert.Equal("running", answer.Payload.Get("runBehavior")!.Get("state")!.AsString());

        // A second start of the running primary answers it as it is.
        Answer again = Call(server, "pie_start", "{}");
        Assert.True(again.Ok, again.Error);
        Assert.True(again.Payload!.Get("alreadyRunning")!.AsBool());
        Assert.Single(opened);

        // A new instance gets its own tab and id.
        Assert.Equal(LineState.NotFinished,
            Pump(server, "pie_start", "{\"newInstance\":true}", out answer));
        Assert.Equal(2, opened.Count);

        HeadlessPiePage client = opened[1];
        Assert.Equal("game-page-1", client.PieId);
        client.CookDone("Lobby");
        client.Frame(0.016);
        Assert.Equal(LineState.Answered,
            Pump(server, "pie_start", "{\"newInstance\":true}", out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("game-page-1", answer.Payload!.Get("pie")!.AsString());
        Assert.Equal("Lobby", answer.Payload.Get("scene")!.AsString());

        // State by id; the list has both.
        primary.Frame(0.5);
        state = Call(server, "pie_state", "{\"pie\":\"game-page\"}");
        Assert.True(state.Ok, state.Error);
        Assert.Equal(2.0, state.Payload!.Get("frames")!.AsNumber());
        Assert.True(System.Math.Abs(state.Payload.Get("runTime")!.AsNumber() - 0.516) < 1e-9);

        list = Call(server, "pie_list", "{}");
        Assert.True(list.Ok, list.Error);
        Assert.Equal(2.0, list.Payload!.Get("count")!.AsNumber());
        Assert.Equal("game-page-1",
            list.Payload.Get("instances")!.At(1)!.Get("pie")!.AsString());

        Answer unknown = Call(server, "pie_state", "{\"pie\":\"game-page-9\"}");
        Assert.False(unknown.Ok);
        Assert.StartsWith("no PIE instance 'game-page-9'", unknown.Error,
            StringComparison.Ordinal);

        // A faulted run behavior shows in its instance's state, with the reason.
        client.Behavior = PieRunBehaviorState.Faulted;
        client.Fault = "faulted in OnUpdate: Lobby.cs:12 index out of range";
        state = Call(server, "pie_state", "{\"pie\":\"game-page-1\"}");
        Assert.Equal("faulted", state.Payload!.Get("runBehavior")!.Get("state")!.AsString());
        Assert.Equal("faulted in OnUpdate: Lobby.cs:12 index out of range",
            state.Payload.Get("runBehavior")!.Get("fault")!.AsString());

        // Stopping the client leaves the primary running; `all` stops the rest.
        Answer stop = Call(server, "pie_stop", "{\"pie\":\"game-page-1\"}");
        Assert.True(stop.Ok, stop.Error);
        Assert.Equal(1, stop.Payload!.Get("stopped")!.Count);
        Assert.False(client.IsRunning);
        Assert.True(primary.IsRunning);

        Answer all = Call(server, "pie_stop", "{\"all\":true}");
        Assert.Equal(1, all.Payload!.Get("stopped")!.Count);
        Assert.Equal("game-page", all.Payload.Get("stopped")!.At(0)!.AsString());
        Assert.False(primary.IsRunning);

        // A run that fails to start is an error, not a wait.
        primary.FailStart = true;
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_start", "{}", out answer));
        primary.CookDone("Level1");
        Assert.Equal(LineState.Answered, Pump(server, "pie_start", "{}", out answer));
        Assert.NotNull(answer);
        Assert.False(answer.Ok);
        Assert.StartsWith("PIE instance 'game-page' did not start", answer.Error,
            StringComparison.Ordinal);
    }

    /// A primary start and a new instance's run at once, re-entered in turn, and each answers with
    /// its own tab.
    [Fact]
    public void APrimaryStartAndANewInstancesInterleave()
    {
        EditorContext context = new EditorContext();
        List<HeadlessPiePage> opened = [];
        RegisterPlayActions(context, opened, new ProjectOpen { Open = true });

        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        Assert.Equal(LineState.NotFinished,
            Pump(server, "pie_start", "{}", out Answer? primaryAnswer));
        Assert.Equal(LineState.NotFinished,
            Pump(server, "pie_start", "{\"newInstance\":true}", out Answer? clientAnswer));
        Assert.Equal(2, opened.Count);

        foreach (HeadlessPiePage tab in opened)
        {
            tab.CookDone("Level1");
            tab.Frame(0.016);
        }

        Assert.Equal(LineState.Answered,
            Pump(server, "pie_start", "{\"newInstance\":true}", out clientAnswer));
        Assert.Equal(LineState.Answered, Pump(server, "pie_start", "{}", out primaryAnswer));
        Assert.Equal("game-page", primaryAnswer!.Payload!.Get("pie")!.AsString());
        Assert.Equal("game-page-1", clientAnswer!.Payload!.Get("pie")!.AsString());
    }

    /// Two agents make the same call at once: each call keeps its own wait, where its arguments
    /// alone would have made the second the first's re-entry.
    [Fact]
    public void IdenticalCallsInFlightEachKeepTheirOwnWait()
    {
        EditorContext context = new EditorContext();
        List<HeadlessPiePage> opened = [];
        RegisterPlayActions(context, opened, new ProjectOpen { Open = true });

        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // Two new instances asked for with the same arguments: two tabs, one each.
        const string Args = "{\"newInstance\":true}";
        Assert.Equal(LineState.NotFinished,
            Pump(server, 1, "pie_start", Args, out Answer? first));
        Assert.Equal(LineState.NotFinished,
            Pump(server, 2, "pie_start", Args, out Answer? second));
        Assert.Equal(2, opened.Count);

        foreach (HeadlessPiePage tab in opened)
        {
            tab.CookDone("Level1");
        }

        // Only the front tab renders: the one behind waits its turn, then comes to front.
        context.SetActivePage(opened[1]);
        Assert.Equal(LineState.NotFinished, Pump(server, 1, "pie_start", Args, out first));
        Assert.Equal(opened[1], context.ActivePage);
        opened[1].Frame(0.016);
        Assert.Equal(LineState.NotFinished, Pump(server, 1, "pie_start", Args, out first));
        Assert.Equal(opened[0], context.ActivePage);
        opened[0].Frame(0.016);
        Assert.Equal(LineState.Answered, Pump(server, 2, "pie_start", Args, out second));
        Assert.Equal(LineState.Answered, Pump(server, 1, "pie_start", Args, out first));
        Assert.Equal("game-page-0", first!.Payload!.Get("pie")!.AsString());
        Assert.Equal("game-page-1", second!.Payload!.Get("pie")!.AsString());

        // Two screenshots of one tab: the tab holds one request, so a call whose request was
        // replaced asks again once the replacing one is done, and each gets its own file.
        HeadlessPiePage tabOne = opened[0];

        // A path outside the folders the host allows: refused, nothing asked of the tab.
        Answer outside = Call(server, "pie_screenshot",
            "{\"pie\":\"game-page-0\",\"path\":\"/mcp_outside_folder/a.png\"}");
        Assert.Contains("outside the folders this host allows", outside.Error,
            StringComparison.Ordinal);
        Assert.Equal(0, tabOne.CaptureRequests);

        const string ArgsA = "{\"pie\":\"game-page-0\",\"path\":\"shots/a.png\"}";
        const string ArgsB = "{\"pie\":\"game-page-0\",\"path\":\"shots/b.png\"}";
        Assert.Equal(LineState.NotFinished,
            Pump(server, 3, "pie_screenshot", ArgsA, out Answer? a));
        Assert.Equal(LineState.NotFinished,
            Pump(server, 4, "pie_screenshot", ArgsB, out Answer? b));
        Assert.Equal("shots/b.png", tabOne.Capture.Path);
        Assert.Equal(LineState.NotFinished, Pump(server, 3, "pie_screenshot", ArgsA, out a));
        Assert.Equal(2, tabOne.CaptureRequests);

        tabOne.Capture.State = ViewportCaptureState.Written;
        Assert.Equal(LineState.NotFinished, Pump(server, 3, "pie_screenshot", ArgsA, out a));
        Assert.Equal("shots/a.png", tabOne.Capture.Path);
        Assert.Equal(ViewportCaptureState.Pending, tabOne.Capture.State);
        Assert.Equal(LineState.NotFinished, Pump(server, 4, "pie_screenshot", ArgsB, out b));

        tabOne.Capture.State = ViewportCaptureState.Written;
        Assert.Equal(LineState.Answered, Pump(server, 3, "pie_screenshot", ArgsA, out a));
        Assert.Equal("shots/a.png", a!.Payload!.Get("path")!.AsString());
        Assert.Equal(LineState.NotFinished, Pump(server, 4, "pie_screenshot", ArgsB, out b));
        Assert.Equal("shots/b.png", tabOne.Capture.Path);

        tabOne.Capture.State = ViewportCaptureState.Written;
        Assert.Equal(LineState.Answered, Pump(server, 4, "pie_screenshot", ArgsB, out b));
        Assert.Equal("shots/b.png", b!.Payload!.Get("path")!.AsString());
        Assert.Equal(0, server.CallsInFlight);
    }

    [Fact]
    public void TheScreenshotWaitsForTheInstancesFrame()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage primary =
            (HeadlessPiePage)context.AdoptPage(new HeadlessPiePage("game-page"))!;
        HeadlessPiePage client =
            (HeadlessPiePage)context.AdoptPage(new HeadlessPiePage("game-page-1"))!;

        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // A stopped instance renders nothing worth a picture.
        Answer got = Call(server, "pie_screenshot", "{}");
        Assert.False(got.Ok);
        Assert.StartsWith("PIE instance 'game-page' is not running", got.Error,
            StringComparison.Ordinal);

        primary.Running = true;
        client.Running = true;
        context.SetActivePage(primary);

        const string Args = "{\"pie\":\"game-page-1\",\"path\":\"shots/client.png\"}";
        Assert.Equal(LineState.NotFinished,
            Pump(server, "pie_screenshot", Args, out Answer? answer));
        Assert.Equal(client, context.ActivePage);
        Assert.Equal(1, client.CaptureRequests);
        Assert.Equal(0, primary.CaptureRequests);
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_screenshot", Args, out answer));
        Assert.Equal(1, client.CaptureRequests);

        client.Capture.State = ViewportCaptureState.Written;
        client.Capture.Width = 1280;
        client.Capture.Height = 800;
        Assert.Equal(LineState.Answered, Pump(server, "pie_screenshot", Args, out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("game-page-1", answer.Payload!.Get("pie")!.AsString());
        Assert.Equal("shots/client.png", answer.Payload.Get("path")!.AsString());
        Assert.Equal(1280.0, answer.Payload.Get("width")!.AsNumber());
        Assert.Null(answer.Payload.Get("scale"));

        // A tab smaller than the game's resolution drew it scaled: the PNG is what was drawn, and
        // the answer says the resolution and the scale (an agent's mouse positions divide by it).
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_screenshot", Args, out answer));
        client.Capture.State = ViewportCaptureState.Written;
        client.Capture.Width = 960;
        client.Capture.Height = 540;
        client.Capture.RenderWidth = 1920;
        client.Capture.RenderHeight = 1080;
        Assert.Equal(LineState.Answered, Pump(server, "pie_screenshot", Args, out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal(960.0, answer.Payload!.Get("width")!.AsNumber());
        Assert.Equal(1920.0, answer.Payload.Get("renderWidth")!.AsNumber());
        Assert.Equal(1080.0, answer.Payload.Get("renderHeight")!.AsNumber());
        Assert.Equal(0.5, answer.Payload.Get("scale")!.AsNumber());

        // An instance stopped mid-capture ends the wait with an error.
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_screenshot", Args, out answer));
        client.Running = false;
        Assert.Equal(LineState.Answered, Pump(server, "pie_screenshot", Args, out answer));
        Assert.NotNull(answer);
        Assert.False(answer.Ok);
        Assert.StartsWith("PIE instance 'game-page-1' stopped before", answer.Error,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ARunPlaysItsTimelineSamplesShootsAndEnds()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // Refusals change nothing: no script is installed.
        Answer noKey = Call(server, "pie_run",
            "{\"duration\":1,\"input\":[{\"at\":0,\"key\":\"Hyper\"}]}");
        Assert.False(noKey.Ok);
        Assert.StartsWith("input[0]: no key 'Hyper'", noKey.Error, StringComparison.Ordinal);

        Answer late = Call(server, "pie_run",
            "{\"duration\":1,\"input\":[{\"at\":2,\"key\":\"D\"}]}");
        Assert.StartsWith("input[0]: `at` 2 is after the run's end", late.Error,
            StringComparison.Ordinal);

        Answer noField = Call(server, "pie_run",
            "{\"duration\":1,\"probes\":[{\"entity\":\"Player\",\"fields\":[\"light.intensity\"]}]}");
        Assert.StartsWith("entity 'Player' has no field 'light.intensity'", noField.Error,
            StringComparison.Ordinal);

        Answer noEntity = Call(server, "pie_run",
            "{\"duration\":1,\"probes\":[{\"entity\":\"Ghost\"}]}");
        Assert.StartsWith("no entity 'Ghost' in PIE instance 'game-page''s scene 'Level1'",
            noEntity.Error, StringComparison.Ordinal);

        // The nested shapes are checked by name: `field` for `fields` read worldPosition.
        Answer probeField = Call(server, "pie_run",
            "{\"duration\":1,\"probes\":[{\"entity\":\"Player\",\"field\":\"position.x\"}]}");
        Assert.Equal("pie_run: no field 'probes[0].field' (it takes: entity, fields, runBehavior, "
            + "sceneBehavior)", probeField.Error);

        Answer inputTypo = Call(server, "pie_run",
            "{\"duration\":1,\"input\":[{\"at\":0,\"key\":\"D\",\"donw\":false}]}");
        Assert.StartsWith("pie_run: no field 'input[0].donw' (it takes: at, ", inputTypo.Error,
            StringComparison.Ordinal);

        Answer untilTypo = Call(server, "pie_run",
            "{\"duration\":1,\"until\":{\"runBehavior\":\"score\",\"op\":\">\",\"valeu\":1}}");
        Assert.Equal("pie_run: no field 'until.valeu' (it takes: entity, field, runBehavior, "
            + "sceneBehavior, op, value)", untilTypo.Error);

        Answer noDuration = Call(server, "pie_run", "{\"duration\":0}");
        Assert.StartsWith("`duration` takes run seconds", noDuration.Error,
            StringComparison.Ordinal);
        Assert.Equal(0, host.ScriptsBegun);

        Answer outside = Call(server, "pie_run",
            "{\"duration\":1,\"screenshots\":[0.5],\"screenshotDir\":\"/mcp_outside_folder\"}");
        Assert.Contains("outside the folders this host allows", outside.Error,
            StringComparison.Ordinal);
        Assert.Equal(0, host.ScriptsBegun);

        // Hold D for a second of a two second run, sampling the player and the score every half
        // second, with a screenshot at one second.
        const string Args = "{\"duration\":2,\"input\":[{\"at\":0,\"key\":\"D\"},{\"at\":1,"
            + "\"key\":\"D\",\"down\":false}],\"probes\":[{\"entity\":\"Player\",\"fields\":"
            + "[\"position.x\"]},{\"runBehavior\":\"score\"}],\"every\":0.5,\"screenshots\":[1],"
            + "\"screenshotDir\":\"shots\"}";
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_run", Args, out Answer? answer));
        Assert.True(host.IsScripted);
        Assert.Equal(1, host.ScriptsBegun);

        host.Score = 7;
        int pumps = 0;
        while (Pump(server, "pie_run", Args, out answer) == LineState.NotFinished)
        {
            PlayFrame(host, 0.05);
            Assert.True(++pumps < 200, "the run ends");
        }

        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        JsonValue result = answer.Payload!;
        Assert.Equal("duration", result.Get("endedBy")!.AsString());
        Assert.True(result.Get("runTime")!.AsNumber() >= 2.0);
        Assert.Equal(2.0, result.Get("inputs")!.AsNumber());

        // 0, 0.5, 1, 1.5, 2 each read on the frame that reached it, then no extra final row.
        JsonValue samples = result.Get("samples")!;
        Assert.Equal(5, samples.Count);

        double last = -1;
        for (int i = 0; i < samples.Count; i++)
        {
            double t = samples.At(i)!.Get("t")!.AsNumber();
            Assert.True(t > last);
            Assert.True(t >= ((i * 0.5) - 1e-9), "a row is read once its time is reached");
            last = t;
        }

        // Walked while D was held (a second, give or take a frame), then stood.
        double x = samples.At(samples.Count - 1)!.Get("values")!.Get("Player.position.x")!
            .AsNumber();
        Assert.True(System.Math.Abs(x - 1.0) <= 0.1,
            string.Create(CultureInfo.InvariantCulture, $"x {x}"));
        Assert.Equal(7.0, samples.At(4)!.Get("values")!.Get("runBehavior.score")!.AsNumber());

        JsonValue shots = result.Get("screenshots")!;
        Assert.Equal(1, shots.Count);
        Assert.Equal(1.0, shots.At(0)!.Get("at")!.AsNumber());
        Assert.StartsWith("shots", shots.At(0)!.Get("path")!.AsString(), StringComparison.Ordinal);
        Assert.Equal(640.0, shots.At(0)!.Get("width")!.AsNumber());
        Assert.True(result.Get("until")!.IsNull);
        Assert.True(result.Get("state")!.Get("running")!.AsBool());

        // The script ends: its release, then the viewport's input back.
        Assert.True(host.ScriptEnding);
        PlayFrame(host, 0.05);
        Assert.False(host.IsScripted);
    }

    [Fact]
    public void UntilEndsARunAndAStopEndsItToo()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        const string Args = "{\"duration\":10,\"input\":[{\"at\":0,\"key\":\"d\"}],\"until\":"
            + "{\"entity\":\"Player\",\"field\":\"position.x\",\"op\":\">=\",\"value\":1.5}}";
        Answer? answer;
        while (Pump(server, "pie_run", Args, out answer) == LineState.NotFinished)
        {
            PlayFrame(host, 0.1);
        }

        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("until", answer.Payload!.Get("endedBy")!.AsString());

        JsonValue hit = answer.Payload.Get("until")!;
        Assert.Equal("Player.position.x", hit.Get("probe")!.AsString());
        Assert.True(hit.Get("value")!.AsNumber() >= 1.5);
        Assert.True(answer.Payload.Get("runTime")!.AsNumber() < 2.0);
        Assert.Equal(0, answer.Payload.Get("samples")!.Count);

        Answer badOp = Call(server, "pie_run",
            "{\"duration\":1,\"until\":{\"runBehavior\":\"score\",\"op\":\"~\",\"value\":1}}");
        Assert.StartsWith("`until.op` takes", badOp.Error, StringComparison.Ordinal);

        // A stop mid-run answers what it had, and says so. The ended script goes first.
        PlayFrame(host, 0.1);
        const string Long = "{\"duration\":30,\"input\":[{\"at\":0,\"key\":\"D\"}],\"probes\":"
            + "[{\"entity\":\"Player\",\"fields\":[\"position.x\"]}]}";
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_run", Long, out answer));
        PlayFrame(host, 0.1);
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_run", Long, out answer));
        host.StopRun();
        Assert.Equal(LineState.Answered, Pump(server, "pie_run", Long, out answer));
        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("stopped", answer.Payload!.Get("endedBy")!.AsString());
        Assert.Equal(1, answer.Payload.Get("samples")!.Count);
        Assert.False(answer.Payload.Get("state")!.Get("running")!.AsBool());
    }

    /// A run reads the scene's behavior as `sceneBehavior.&lt;name&gt;`, and ends on it; a tunable
    /// it does not have is refused before the run starts.
    [Fact]
    public void ARunReadsTheScenesBehaviorAndEndsOnIt()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        Answer missing = Call(server, "pie_run",
            "{\"duration\":1,\"probes\":[{\"sceneBehavior\":\"lives\"}]}");
        Assert.False(missing.Ok);
        Assert.StartsWith("the scene behavior of PIE instance 'game-page' has no tunable 'lives'",
            missing.Error, StringComparison.Ordinal);
        Assert.Equal(0, host.ScriptsBegun);

        host.Wave = 2;
        const string Sample =
            "{\"duration\":1,\"probes\":[{\"sceneBehavior\":\"wave\"}],\"every\":0.5}";
        Answer? answer;
        while (Pump(server, "pie_run", Sample, out answer) == LineState.NotFinished)
        {
            PlayFrame(host, 0.05);
        }

        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);

        JsonValue samples = answer.Payload!.Get("samples")!;
        Assert.True(samples.Count > 0);
        Assert.Equal(2.0, samples.At(samples.Count - 1)!.Get("values")!.Get("sceneBehavior.wave")!
            .AsNumber());

        // The ended script goes.
        PlayFrame(host, 0.1);

        const string Until =
            "{\"duration\":10,\"until\":{\"sceneBehavior\":\"wave\",\"op\":\">=\",\"value\":3}}";
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_run", Until, out answer));
        PlayFrame(host, 0.1);
        Assert.Equal(LineState.NotFinished, Pump(server, "pie_run", Until, out answer));
        host.Wave = 3;
        while (Pump(server, "pie_run", Until, out answer) == LineState.NotFinished)
        {
            PlayFrame(host, 0.05);
        }

        Assert.NotNull(answer);
        Assert.True(answer.Ok, answer.Error);
        Assert.Equal("until", answer.Payload!.Get("endedBy")!.AsString());
        Assert.Equal("sceneBehavior.wave", answer.Payload.Get("until")!.Get("probe")!.AsString());
    }

    /// A second run on a busy instance is refused, not taken for the first's re-entry; a run whose
    /// caller went away ends, and the tab's input goes back to the user.
    [Fact]
    public void ASecondRunIsRefusedAndAnAbandonedRunHandsInputBack()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        const string Args = "{\"duration\":5,\"input\":[{\"at\":0,\"key\":\"D\"}]}";
        Assert.Equal(LineState.NotFinished, Pump(server, 1, "pie_run", Args, out Answer? answer));
        PlayFrame(host, 0.1);
        Assert.Equal(LineState.Answered, Pump(server, 2, "pie_run", Args, out answer));
        Assert.NotNull(answer);
        Assert.False(answer.Ok);
        Assert.StartsWith("PIE instance 'game-page' is already in a pie_run", answer.Error,
            StringComparison.Ordinal);

        Assert.Equal(LineState.NotFinished, Pump(server, 1, "pie_run", Args, out answer));
        Assert.True(host.IsScripted);
        Assert.False(host.ScriptEnding);

        server.AbandonCall(1);
        Assert.Equal(0, server.CallsInFlight);
        Assert.True(host.ScriptEnding, "the abandoned run let the tab's input go");
        PlayFrame(host, 0.1);
        Assert.False(host.IsScripted);

        // The instance is free for the next run.
        Assert.Equal(LineState.NotFinished, Pump(server, 3, "pie_run", Args, out answer));
        Assert.Equal(2, host.ScriptsBegun);
        server.AbandonCall(3);
    }

    [Fact]
    public void TwoInstancesRunSideBySideAndOnlyTheScriptedOneMoves()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        HeadlessPiePage client = RunningPie(context, "game-page-1");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);
        SceneMcpTools.Register(server, context);

        // The host walks; the client runs a timeline with nothing in it, over the same seconds.
        const string HostArgs = "{\"pie\":\"game-page\",\"duration\":1,\"input\":[{\"at\":0,"
            + "\"key\":\"D\"}],\"probes\":[{\"entity\":\"Player\",\"fields\":[\"position.x\"]}]}";
        const string ClientArgs = "{\"pie\":\"game-page-1\",\"duration\":1,\"probes\":"
            + "[{\"entity\":\"Player\",\"fields\":[\"position.x\"]}]}";

        LineState hostState = LineState.NotFinished;
        LineState clientState = LineState.NotFinished;
        Answer? hostAnswer = null;
        Answer? clientAnswer = null;
        while ((hostState == LineState.NotFinished) || (clientState == LineState.NotFinished))
        {
            if (hostState == LineState.NotFinished)
            {
                hostState = Pump(server, 1, "pie_run", HostArgs, out hostAnswer);
            }

            if (clientState == LineState.NotFinished)
            {
                clientState = Pump(server, 2, "pie_run", ClientArgs, out clientAnswer);
            }

            PlayFrame(host, 0.1);
            PlayFrame(client, 0.1);
        }

        Assert.NotNull(hostAnswer);
        Assert.NotNull(clientAnswer);
        Assert.True(hostAnswer.Ok, hostAnswer.Error);
        Assert.True(clientAnswer.Ok, clientAnswer.Error);
        Assert.Equal("game-page", hostAnswer.Payload!.Get("pie")!.AsString());
        Assert.Equal("game-page-1", clientAnswer.Payload!.Get("pie")!.AsString());

        JsonValue hostSamples = hostAnswer.Payload.Get("samples")!;
        JsonValue clientSamples = clientAnswer.Payload.Get("samples")!;
        Assert.True(hostSamples.At(hostSamples.Count - 1)!.Get("values")!
            .Get("Player.position.x")!.AsNumber() > 0.8);
        Assert.Equal(0.0, clientSamples.At(clientSamples.Count - 1)!.Get("values")!
            .Get("Player.position.x")!.AsNumber());

        // entity_inspect reads a running game's scene by `pie`.
        Answer got = Call(server, "entity_inspect", "{\"pie\":\"game-page\",\"entity\":\"Player\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("game-page", got.Payload!.Get("pie")!.AsString());
        Assert.Equal("Level1", got.Payload.Get("scene")!.AsString());
        Assert.Equal("Player", got.Payload.Get("entity")!.Get("name")!.AsString());

        Answer missing = Call(server, "entity_inspect",
            "{\"pie\":\"game-page-1\",\"entity\":\"Ghost\"}");
        Assert.False(missing.Ok);
        Assert.StartsWith("no entity 'Ghost'", missing.Error, StringComparison.Ordinal);

        client.StopRun();
        Answer stopped = Call(server, "entity_inspect",
            "{\"pie\":\"game-page-1\",\"entity\":\"Player\"}");
        Assert.StartsWith("PIE instance 'game-page-1' is not running a scene", stopped.Error,
            StringComparison.Ordinal);
    }

    /// pie_quality reads a tab's quality level and chooses one by its key or its label in any case,
    /// on the tab asked for only; one matching nothing is an error naming what there is, and the
    /// choice stands.
    [Fact]
    public void PieQualityReadsTheTabsLevelAndChoosesByKeyOrLabel()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        HeadlessPiePage client = RunningPie(context, "game-page-1");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // Read: the preset's level first, then the project's levels.
        Answer got = Call(server, "pie_quality", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(GameResolution.PresetQualityKey,
            got.Payload!.Get("level")!.Get("key")!.AsString());
        Assert.Equal(3, got.Payload.Get("choices")!.Count);

        // By label, in any case, on the tab asked for only.
        got = Call(server, "pie_quality", "{\"pie\":\"game-page-1\",\"level\":\"quality/low\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("11111111-0000-0000-0000-000000000001", client.QualityKey);
        Assert.Equal(GameResolution.PresetQualityKey, host.QualityKey);
        Assert.Equal("Quality/Low", got.Payload!.Get("level")!.Get("label")!.AsString());

        // By key, back to the preset's.
        got = Call(server, "pie_quality", "{\"pie\":\"game-page-1\",\"level\":\"preset\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal(GameResolution.PresetQualityKey, client.QualityKey);

        // Nothing of that name: an error naming what there is; the choice stands.
        got = Call(server, "pie_quality", "{\"pie\":\"game-page-1\",\"level\":\"Ultra\"}");
        Assert.False(got.Ok);
        Assert.Contains("Quality/High", got.Error, StringComparison.Ordinal);
        Assert.Equal(GameResolution.PresetQualityKey, client.QualityKey);
    }

    /// pie_resolution reads a tab's dropdown and Phone toggle, and chooses an entry by its key, its
    /// label in any case, or a size, on the tab asked for only; one matching nothing is an error
    /// naming what there is, and the choice stands.
    [Fact]
    public void PieResolutionReadsTheTabsChoiceAndChoosesByKeyLabelOrSize()
    {
        EditorContext context = new EditorContext();
        HeadlessPiePage host = RunningPie(context, "game-page");
        HeadlessPiePage client = RunningPie(context, "game-page-1");
        McpServer server = new McpServer();
        PieMcpTools.Register(server, context);
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // Read: the chosen entry, the toggle, and every entry the dropdown offers.
        Answer got = Call(server, "pie_resolution", "{}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("game-page", got.Payload!.Get("pie")!.AsString());
        Assert.Equal("project", got.Payload.Get("resolution")!.Get("key")!.AsString());
        Assert.Equal(1920.0, got.Payload.Get("resolution")!.Get("width")!.AsNumber());
        Assert.False(got.Payload.Get("phone")!.AsBool());
        Assert.Equal(4, got.Payload.Get("choices")!.Count);

        // By size: the first entry of that size, on the tab asked for only.
        got = Call(server, "pie_resolution",
            "{\"pie\":\"game-page-1\",\"resolution\":\"1280x720\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("preset:HD", client.ResolutionKey);
        Assert.Equal("project", host.ResolutionKey);
        Assert.Equal("HD 1280x720", got.Payload!.Get("resolution")!.Get("label")!.AsString());

        // By label, in any case, with the phone toggle.
        got = Call(server, "pie_resolution",
            "{\"pie\":\"game-page-1\",\"resolution\":\"steam deck 1280x800\",\"phone\":true}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("preset:Steam Deck", client.ResolutionKey);
        Assert.True(client.PhonePreview);
        Assert.True(got.Payload!.Get("phone")!.AsBool());

        // By key; the toggle stays as it was when not asked.
        got = Call(server, "pie_resolution", "{\"pie\":\"game-page-1\",\"resolution\":\"panel\"}");
        Assert.True(got.Ok, got.Error);
        Assert.Equal("panel", client.ResolutionKey);
        Assert.True(client.PhonePreview);
        Assert.Equal(0.0, got.Payload!.Get("resolution")!.Get("width")!.AsNumber());

        // Nothing of that name: an error naming what there is; the choice stands.
        got = Call(server, "pie_resolution", "{\"pie\":\"game-page-1\",\"resolution\":\"640x480\"}");
        Assert.False(got.Ok);
        Assert.Contains("preset:HD", got.Error, StringComparison.Ordinal);
        Assert.Equal("panel", client.ResolutionKey);
    }

    /// A stand-in game frame: the page's frame (its clock and its script), then the "game": the
    /// player walks +x at one unit a second while D is held, and a requested capture lands.
    private static void PlayFrame(HeadlessPiePage page, double dt)
    {
        page.Frame(dt);
        if (!page.Running)
        {
            return;
        }

        EntityHandle player = page.Level.FindEntityByName("Player");
        if ((page.Scripted?.Keyboard != null)
            && page.Scripted.Keyboard.IsKeyDown(Diligent.Shell.KeyCode.D)
            && page.Level.IsValid(player))
        {
            Transform t = page.Level.GetLocalTransform(player);
            t.Position = new Float3(t.Position.X + (float)dt, t.Position.Y, t.Position.Z);
            page.Level.SetLocalTransform(player, t);
        }

        if (page.Capture.State == ViewportCaptureState.Pending)
        {
            page.Capture.State = ViewportCaptureState.Written;
            page.Capture.Width = 640;
            page.Capture.Height = 360;
        }
    }

    private static HeadlessPiePage RunningPie(EditorContext context, string id)
    {
        HeadlessPiePage page = (HeadlessPiePage)context.AdoptPage(new HeadlessPiePage(id))!;
        page.Running = true;
        page.Scene = "Level1";
        _ = page.Level.CreateEntity("Player");
        return page;
    }

    /// The editor's two play actions, as EditorApplication declares them: Play opens (or reveals)
    /// the primary tab, Play New Instance always opens another, and both need a project open.
    private static void RegisterPlayActions(EditorContext context, List<HeadlessPiePage> opened,
        ProjectOpen projectOpen)
    {
        EditorActionDeclaration play = new EditorActionDeclaration("game.play", "Play")
        {
            Enabled = page => projectOpen.Open,
            Execute = page =>
            {
                if (PieMcpTools.FindPie(context, "game-page") != null)
                {
                    return;
                }

                HeadlessPiePage tab = new HeadlessPiePage("game-page");
                _ = context.AdoptPage(tab);
                opened.Add(tab);
            },
        };

        context.Actions.Register(play);

        EditorActionDeclaration another =
            new EditorActionDeclaration("game.playNewInstance", "Play New Instance")
            {
                Enabled = page => projectOpen.Open,
                Execute = page =>
                {
                    HeadlessPiePage tab = new HeadlessPiePage(
                        string.Create(CultureInfo.InvariantCulture, $"game-page-{opened.Count}"));
                    _ = context.AdoptPage(tab);
                    opened.Add(tab);
                },
            };

        context.Actions.Register(another);
    }

    private static Answer Call(McpServer server, string tool, string argumentsJson)
    {
        Assert.Equal(LineState.Answered, Pump(server, tool, argumentsJson, out Answer? answer));
        Assert.NotNull(answer);
        return answer;
    }

    private static LineState Pump(McpServer server, string tool, string argumentsJson,
        out Answer? outAnswer) => Pump(server, 0, tool, argumentsJson, out outAnswer);

    /// One entry of the call the transport knows as `callId` (nought: known by its line).
    private static LineState Pump(McpServer server, ulong callId, string tool,
        string argumentsJson, out Answer? outAnswer)
    {
        outAnswer = null;

        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", JsonValue.Parse(argumentsJson));

        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        LineState state = server.HandleLine(request.ToString(), out string reply, callId);
        if (state != LineState.Answered)
        {
            return state;
        }

        JsonValue response = JsonValue.Parse(reply);

        // A schema refusal is a protocol error rather than a result.
        JsonValue? error = response.Get("error");
        if (error != null)
        {
            outAnswer = new Answer
            {
                Ok = false,
                Error = error.Get("message")?.AsString() ?? string.Empty,
            };

            return state;
        }

        JsonValue result = response.Get("result")!;
        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")?.At(0)?.Get("text")?.AsString() ?? string.Empty;
        outAnswer = new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };

        return state;
    }

    /// A tools/call's answer: the payload when it succeeded, else the error text.
    private sealed class Answer
    {
        internal bool Ok { get; set; }

        internal JsonValue? Payload { get; set; }

        internal string Error { get; set; } = string.Empty;
    }

    /// Whether a project is open, which the play actions read. THE BEEF TOOK A POINTER to the
    /// case's own bool; a small object says the same thing without one.
    private sealed class ProjectOpen
    {
        public bool Open;
    }

    /// A Game tab to the rest of the editor: the run as flags a test advances.
    private sealed class HeadlessPiePage : EditorPage, IPieInstancePage
    {
        private readonly List<GameResolutionChoice> m_resolutions = [];
        private readonly List<GameQualityChoice> m_qualities = [];

        public bool Running;
        public bool Starting;
        public string Scene = string.Empty;
        public double Time;
        public ulong Frames;
        public PieRunBehaviorState Behavior = PieRunBehaviorState.None;
        public string Fault = string.Empty;
        public int CaptureRequests;

        /// Play fails the start at the cook's end instead of running.
        public bool FailStart;

        /// The run's scene, and a run behavior with one tunable, `score`.
        public double Score;

        /// The scene's behavior, with one tunable, `wave`.
        public double Wave;

        public double ScriptStart;
        public bool ScriptEnding;
        public int ScriptsBegun;

        internal HeadlessPiePage(string id) => PieId = id;

        public override string Title => "Game";

        public string PieId { get; }

        public bool IsRunning => Running;

        public bool IsStarting => Starting;

        public string SceneName => Scene;

        public double RunTime => Time;

        public ulong FrameCount => Frames;

        public PieRunBehaviorState RunBehaviorState => Behavior;

        public string RunBehaviorFault => Fault;

        public ViewportCapture Capture { get; } = new ViewportCapture();

        public ViewportCapture LastViewportCapture => Capture;

        public Diligent.Scenes.Scene Level { get; } = new Diligent.Scenes.Scene("Level1");

        public Diligent.Scenes.Scene? RunningScene => Running ? Level : null;

        /// The scripted input a run installed, advanced by Frame as the page's OnUpdate does.
        public ScriptedInputSource? Scripted { get; private set; }

        public bool IsScripted => Scripted != null;

        public string ResolutionKey { get; private set; } = "project";

        public bool PhonePreview { get; private set; }

        public string QualityKey { get; private set; } = GameResolution.PresetQualityKey;

        public override Result Save() => Result.Ok;

        public void Play()
        {
            if (!Running)
            {
                Starting = true;
            }
        }

        public void StopRun()
        {
            Running = false;
            Starting = false;
            Scripted = null;
        }

        public void RequestViewportCapture(string path)
        {
            Capture.State = ViewportCaptureState.Pending;
            Capture.Path = path;
            CaptureRequests++;
        }

        public bool TryGetRunBehaviorProperty(string name, out BehaviorValue value)
        {
            value = BehaviorValue.None;
            if (!Running || (name != "score"))
            {
                return false;
            }

            value = BehaviorValue.FromFloat((float)Score);
            return true;
        }

        public bool TryGetLevelProperty(string name, out BehaviorValue value)
        {
            value = BehaviorValue.None;
            if (!Running || (name != "wave"))
            {
                return false;
            }

            value = BehaviorValue.FromFloat((float)Wave);
            return true;
        }

        public void BeginScriptedInput(ScriptedInputSource source)
        {
            Scripted = source;
            ScriptStart = Time;
            ScriptEnding = false;
            ScriptsBegun++;
        }

        public void EndScriptedInput()
        {
            if (Scripted != null)
            {
                ScriptEnding = true;
            }
        }

        /// The dropdown: the project's, two preview resolutions and the panel's, the project's
        /// chosen.
        public List<GameResolutionChoice> ResolutionChoices()
        {
            if (m_resolutions.Count == 0)
            {
                AddResolution("project", "Project 1920x1080", 1920, 1080);
                AddResolution("preset:HD", "HD 1280x720", 1280, 720);
                AddResolution("preset:Steam Deck", "Steam Deck 1280x800", 1280, 800);
                AddResolution("panel", "Fit to panel", 0, 0);
            }

            return m_resolutions;
        }

        public bool SelectResolution(string key)
        {
            foreach (GameResolutionChoice choice in ResolutionChoices())
            {
                if (choice.Key == key)
                {
                    ResolutionKey = key;
                    return true;
                }
            }

            return false;
        }

        public void SelectPhonePreview(bool shown) => PhonePreview = shown;

        /// The quality dropdown: the preset's level, then two of the project's, the preset's
        /// chosen.
        public List<GameQualityChoice> QualityChoices()
        {
            if (m_qualities.Count == 0)
            {
                AddQuality(GameResolution.PresetQualityKey, "Quality: the preset's");
                AddQuality("11111111-0000-0000-0000-000000000001", "Quality/Low");
                AddQuality("11111111-0000-0000-0000-000000000002", "Quality/High");
            }

            return m_qualities;
        }

        public bool SelectQuality(string key)
        {
            foreach (GameQualityChoice choice in QualityChoices())
            {
                if (choice.Key == key)
                {
                    QualityKey = key;
                    return true;
                }
            }

            return false;
        }

        /// The cook went idle: the run starts (or fails to) in the scene.
        public void CookDone(string scene)
        {
            if (!Starting)
            {
                return;
            }

            Starting = false;
            if (FailStart)
            {
                return;
            }

            Running = true;
            Scene = scene;
            Behavior = PieRunBehaviorState.Running;
        }

        /// One rendered frame of the run: the clock, then the page's advance of the script (an
        /// ended script goes, as the page's release frame then restore do).
        public void Frame(double dt)
        {
            if (!Running)
            {
                return;
            }

            Frames++;
            Time += dt;
            if (Scripted == null)
            {
                return;
            }

            if (ScriptEnding)
            {
                Scripted = null;
            }
            else
            {
                Scripted.Advance(Time - ScriptStart);
            }
        }

        private void AddResolution(string key, string label, uint width, uint height) =>
            m_resolutions.Add(new GameResolutionChoice
            {
                Key = key,
                Label = label,
                Width = width,
                Height = height,
            });

        private void AddQuality(string key, string label) =>
            m_qualities.Add(new GameQualityChoice
            {
                Key = key,
                Label = label,
            });
    }
}
