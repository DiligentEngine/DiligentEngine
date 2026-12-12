using System;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// The MCP activity: each tools/call the host reports becomes one entry (added at once, or when
/// it starts running and closed when it answers or is abandoned), the host's own events sit
/// between them, a stopped host abandons what was still running, and the entries are capped. A
/// row's summary is a failure's first line, else the arguments as name: value pairs.
public class McpActivityTests
{
    [Fact]
    public void AnAtOnceCallIsOneFinishedEntryARunningOneIsClosedByItsOwnSerial()
    {
        McpActivity activity = new McpActivity();
        JsonValue args = JsonValue.MakeObject();
        args.Set("entity", JsonValue.MakeString("Lamp 3"));
        args.Set("value", JsonValue.MakeNumber(4.5));

        ulong before = activity.Revision;
        activity.Record(
            Report(1, ToolCallPhase.Finished, "component_set", args, ToolAnnotations.Overwrites,
                false, "{\"after\":4.5}"),
            1000);
        Assert.NotEqual(before, activity.Revision);
        Assert.Equal(1, activity.Count);

        McpActivity.Entry component = activity[0];
        Assert.True(component.IsCall);
        Assert.Equal(McpActivity.Outcome.Done, component.Outcome);
        Assert.Equal("component_set", component.Tool);
        Assert.Equal("{\"entity\":\"Lamp 3\",\"value\":4.5}", component.Arguments);
        Assert.Equal("{\"after\":4.5}", component.Result);
        Assert.True(component.Changes);
        Assert.Equal(1000, component.At);
        Assert.Null(activity.RunningCall);

        // A cook runs across pumps: Started adds it running, a read lands meanwhile, then it
        // answers.
        JsonValue none = JsonValue.MakeObject();
        activity.Record(
            Report(2, ToolCallPhase.Started, "asset_cook", none, ToolAnnotations.Rebuilds), 1010);
        Assert.NotNull(activity.RunningCall);
        Assert.Equal("asset_cook", activity.RunningCall.Tool);
        Assert.Equal(McpActivity.Outcome.Running, activity.RunningCall.Outcome);

        // A rebuild of derived output.
        Assert.False(activity.RunningCall.Changes);

        activity.Record(
            Report(3, ToolCallPhase.Finished, "asset_list", none, ToolAnnotations.ReadOnly), 1011);
        activity.Record(
            Report(2, ToolCallPhase.Finished, "asset_cook", none, ToolAnnotations.Rebuilds, true,
                "cook failed\nat step 2", 4.0),
            1014);
        Assert.Equal(3, activity.Count);
        Assert.Equal("asset_cook", activity[1].Tool);
        Assert.Equal(McpActivity.Outcome.Failed, activity[1].Outcome);
        Assert.Equal(TimeSpan.FromSeconds(4.0), activity[1].Elapsed);

        // When it started, not when it answered.
        Assert.Equal(1010, activity[1].At);
        Assert.Equal("asset_list", activity[2].Tool);
        Assert.Null(activity.RunningCall);
        Assert.Same(activity[2], activity.LastCall);

        // Its caller left: abandoned. An Abandoned for a call never heard Started adds nothing.
        activity.Record(
            Report(4, ToolCallPhase.Started, "pie_run", none, ToolAnnotations.Adjusts), 1020);
        activity.Record(
            Report(4, ToolCallPhase.Abandoned, "pie_run", none, ToolAnnotations.Adjusts), 1030);
        Assert.Equal(McpActivity.Outcome.Abandoned, activity[3].Outcome);
        activity.Record(
            Report(9, ToolCallPhase.Abandoned, "pie_run", none, ToolAnnotations.Adjusts), 1031);
        Assert.Equal(4, activity.Count);

        // Refused before any tool ran: an entry of its own with the refusal, never an edit.
        ulong revision = activity.Revision;
        activity.Record(
            Report(10, ToolCallPhase.Refused, "scene_write", none, ToolAnnotations.Overwrites,
                true, "scene_write: missing required field 'source'"),
            1040);
        Assert.NotEqual(revision, activity.Revision);
        Assert.Equal(5, activity.Count);
        Assert.True(activity[4].IsCall);
        Assert.Equal(McpActivity.Outcome.Refused, activity[4].Outcome);
        Assert.False(activity[4].Changes);
        Assert.Equal("scene_write: missing required field 'source'", activity[4].Result);
        Assert.Equal(1040, activity[4].At);
        Assert.Equal("scene_write: missing required field 'source'",
            McpActivity.Summary(activity[4]));
        Assert.Null(activity.RunningCall);
        Assert.Same(activity[4], activity.LastCall);
    }

    [Fact]
    public void TheHostsEventsSitBetweenTheCallsAndAStopAbandonsWhatStillRuns()
    {
        McpActivity activity = new McpActivity();
        JsonValue none = JsonValue.MakeObject();

        activity.RecordEvent("Listening on 127.0.0.1:7405", 100);
        activity.Record(
            Report(1, ToolCallPhase.Started, "asset_cook", none, ToolAnnotations.Rebuilds), 101);
        activity.HostStopped(102);
        Assert.Equal(3, activity.Count);
        Assert.False(activity[0].IsCall);
        Assert.Equal("Listening on 127.0.0.1:7405", activity[0].Tool);
        Assert.Equal(McpActivity.Outcome.Abandoned, activity[1].Outcome);
        Assert.Equal("Stopped", activity[2].Tool);
        Assert.Null(activity.RunningCall);

        // The next host numbers its calls from 1 again: a new call, not the old one finishing.
        activity.Record(
            Report(1, ToolCallPhase.Finished, "host_info", none, ToolAnnotations.ReadOnly), 103);
        Assert.Equal(4, activity.Count);
        Assert.Equal(McpActivity.Outcome.Abandoned, activity[1].Outcome);

        activity.Clear();
        Assert.Equal(0, activity.Count);
        Assert.Null(activity.LastCall);
    }

    [Fact]
    public void TheEntriesAreCappedTheOldestTrimmed()
    {
        McpActivity activity = new McpActivity();
        JsonValue none = JsonValue.MakeObject();
        for (ulong i = 1; i <= McpActivity.MaxEntries + 5; i++)
        {
            activity.Record(
                Report(i, ToolCallPhase.Finished, "host_info", none, ToolAnnotations.ReadOnly),
                (long)i);
        }

        Assert.Equal(McpActivity.MaxEntries, activity.Count);
        Assert.Equal(6, activity[0].At);
        Assert.Same(activity[0], activity.FindById(activity[0].Id));
    }

    [Fact]
    public void ARowsSummaryIsAFailuresFirstLineElseTheArgumentsByNameCutShort()
    {
        McpActivity.Entry call = new McpActivity.Entry
        {
            Arguments = "{\"path\":\"Content/Scenes/Level1.scene\",\"force\":true,\"ids\":[1,2]}",
        };

        Assert.Equal("path: Content/Scenes/Level1.scene, force: true, ids: [1,2]",
            McpActivity.Summary(call));
        Assert.Equal("path: Cont...", McpActivity.Summary(call, 10));

        call.Arguments = "{}";
        Assert.Equal(string.Empty, McpActivity.Summary(call));

        call.Outcome = McpActivity.Outcome.Failed;
        call.Result = "Scripts/Player.as: 'speed' is not a member\nline 4";
        Assert.Equal("Scripts/Player.as: 'speed' is not a member", McpActivity.Summary(call));

        McpActivity.Entry hostEvent = new McpActivity.Entry
        {
            Kind = McpActivity.Kind.Event,
            Tool = "claude-code 2.1.0 connected",
        };

        Assert.Equal("claude-code 2.1.0 connected", McpActivity.Summary(hostEvent));
    }

    private static ToolCallReport Report(ulong serial, ToolCallPhase phase, string tool,
        JsonValue arguments, ToolAnnotations annotations, bool isError = false,
        string result = "", double seconds = 0.0) =>
        new ToolCallReport
        {
            Serial = serial,
            Phase = phase,
            Tool = tool,
            Arguments = arguments,
            Annotations = annotations,
            IsError = isError,
            Result = result,
            Elapsed = TimeSpan.FromSeconds(seconds),
        };
}
