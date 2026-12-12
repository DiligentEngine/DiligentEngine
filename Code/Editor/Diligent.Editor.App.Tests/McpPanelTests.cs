using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using Button = Diligent.GUI.Button;

namespace Diligent.Editor.App.Tests;

/// The MCP panel over its markup (Data/Editor/Mcp.xml): the bar following the host (listening
/// with its client, stopped, a start that could not listen), Start, Stop and Copy Connect
/// Command, the preference's check box and the preferences; the calls newest first with the
/// host's events between, the filter chips with their counts, the search, Clear; the chosen
/// call's detail and Copy as JSON, an event chosen showing none; each row's time, mark and
/// duration; and the panel with no activity at all.
public class McpPanelTests
{
    [Fact]
    public void TheBarFollowsTheHostStartStopAndCopyConnectCommandAStartThatCouldNotListenSaysWhy()
    {
        Bed bed = new Bed();
        Assert.Equal("Stopped", bed.Text("mcp-state"));
        Assert.Equal("Agents cannot reach the editor", bed.Text("mcp-client"));
        Assert.False(bed.Find<UIWidget>("mcp-dot")!.HasClass("on"));
        Assert.True(bed.Find<Button>("mcp-start")!.Displayed);
        Assert.Equal("Start the MCP host on 127.0.0.1:7405",
            bed.Find<Button>("mcp-start")!.Tooltip);
        Assert.False(bed.Find<Button>("mcp-stop")!.Displayed);
        Assert.False(bed.Find<Button>("mcp-copy-connect")!.Displayed);

        // Stopped: no command to copy.
        bed.Panel.CopyConnectCommand();
        Assert.Equal(string.Empty, bed.Copied);

        bed.Click("mcp-start");
        Assert.True(bed.Listening);
        Assert.Equal("Listening on 127.0.0.1:7405", bed.Text("mcp-state"));
        Assert.Equal("no client yet", bed.Text("mcp-client"));
        Assert.True(bed.Find<UIWidget>("mcp-dot")!.HasClass("on"));
        Assert.False(bed.Find<Button>("mcp-start")!.Displayed);
        Assert.True(bed.Find<Button>("mcp-stop")!.Displayed);
        Assert.True(bed.Find<Button>("mcp-copy-connect")!.Displayed);

        bed.Client = "claude-code 2.1.0";
        bed.Panel.Update();
        Assert.Equal("claude-code 2.1.0", bed.Text("mcp-client"));
        bed.Click("mcp-copy-connect");
        Assert.Equal("claude mcp add engine-editor", bed.Copied);
        Assert.Equal("the connect command", bed.CopiedWhat);

        bed.Click("mcp-stop");
        Assert.False(bed.Listening);
        Assert.Equal("Stopped", bed.Text("mcp-state"));
        Assert.False(bed.Find<UIWidget>("mcp-dot")!.HasClass("on"));

        // Another editor holds the port.
        bed.CanListen = false;
        bed.Click("mcp-start");
        Assert.Equal("Could not start", bed.Text("mcp-state"));
        Assert.Contains("127.0.0.1:7405 is taken", bed.Text("mcp-client"),
            StringComparison.Ordinal);

        // The host listening after all (the preferences moved its port) clears the failure.
        bed.Listening = true;
        bed.Panel.Update();
        Assert.Equal("Listening on 127.0.0.1:7405", bed.Text("mcp-state"));
        bed.Listening = false;
        bed.Panel.Update();
        Assert.Equal("Stopped", bed.Text("mcp-state"));

        // The check box is the preference, and follows it; the gear opens the preferences.
        CheckBox withProject = bed.Find<CheckBox>("mcp-with-project")!;
        Assert.False(withProject.Checked);
        bed.Click("mcp-with-project");
        Assert.True(bed.WithProject);

        // Changed in the preferences.
        bed.WithProject = false;
        bed.Panel.Update();
        Assert.False(withProject.Checked);
        bed.Click("mcp-preferences");
        Assert.Equal(1, bed.Preferences);
    }

    [Fact]
    public void TheCallsNewestFirstWithTheHostsEventsTheFiltersWithTheirCountsTheSearchClear()
    {
        Bed bed = new Bed();
        Assert.Equal(0, bed.Panel.ShownCount);
        Assert.True(bed.Find<Label>("mcp-empty")!.Displayed);
        Assert.Equal("No calls yet. Agents' calls show here as they arrive.",
            bed.Text("mcp-empty"));

        bed.Activity.RecordEvent("Listening on 127.0.0.1:7405", 100);
        bed.Call(1, "scene_read", "{\"path\":\"Content/Scenes/Level1.scene\"}",
            ToolAnnotations.ReadOnly, false, "{}", 101);
        bed.Call(2, "component_set", "{\"entity\":\"Lamp 3\",\"value\":4.5}",
            ToolAnnotations.Overwrites, false, "{\"after\":4.5}", 102);
        bed.Call(3, "script_validate", "{\"path\":\"Scripts/Player.as\"}",
            ToolAnnotations.ReadOnly, true, "'speed' is not a member", 103);
        bed.Call(4, "scene_write", "{}", ToolAnnotations.Overwrites, true,
            "scene_write: missing required field 'source'", 104, 0.0, ToolCallPhase.Refused);
        bed.Panel.Update();

        Assert.Equal(5, bed.Panel.ShownCount);

        // Newest first.
        Assert.Equal("scene_write", bed.Panel.ShownEntry(0)!.Tool);
        Assert.Equal("script_validate", bed.Panel.ShownEntry(1)!.Tool);
        Assert.Equal("Listening on 127.0.0.1:7405", bed.Panel.ShownEntry(4)!.Tool);
        Assert.Null(bed.Panel.ShownEntry(5));
        Assert.False(bed.Find<Label>("mcp-empty")!.Displayed);

        // Calls, not events; a refused write is no edit; a failure and a refusal.
        Assert.Equal("All  4", bed.Find<Button>("mcp-all")!.Text);
        Assert.Equal("Edits  1", bed.Find<Button>("mcp-edits")!.Text);
        Assert.Equal("Failed  2", bed.Find<Button>("mcp-failed")!.Text);
        Assert.True(bed.Find<Button>("mcp-all")!.HasClass("checked"));

        bed.Click("mcp-edits");
        Assert.Equal(McpPanel.Filter.Edits, bed.Panel.CurrentFilter);
        Assert.Equal(1, bed.Panel.ShownCount);
        Assert.Equal("component_set", bed.Panel.ShownEntry(0)!.Tool);
        Assert.True(bed.Find<Button>("mcp-edits")!.HasClass("checked"));
        Assert.False(bed.Find<Button>("mcp-all")!.HasClass("checked"));

        bed.Click("mcp-failed");
        Assert.Equal(McpPanel.Filter.Failed, bed.Panel.CurrentFilter);
        Assert.Equal(2, bed.Panel.ShownCount);
        Assert.Equal("scene_write", bed.Panel.ShownEntry(0)!.Tool);
        Assert.Equal("script_validate", bed.Panel.ShownEntry(1)!.Tool);

        // The refusal: its reason under Error, no duration.
        bed.Panel.Select(0);
        Assert.Equal("Refused", bed.Text("mcp-detail-outcome"));
        Assert.True(bed.Find<UIWidget>("mcp-detail-outcome")!.HasClass("refused"));
        Assert.Equal("00:01:44", bed.Text("mcp-detail-when"));
        Assert.Equal("Error", bed.Text("mcp-result-title"));
        Assert.Equal("scene_write: missing required field 'source'",
            bed.Find<TextArea>("mcp-result")!.Text);

        bed.Panel.CopySelectedCall();
        JsonValue copied = JsonValue.Parse(bed.Copied);
        Assert.Equal("refused", copied.Get("outcome")!.AsString());
        Assert.Equal("scene_write: missing required field 'source'",
            copied.Get("error")!.AsString());
        Assert.Null(copied.Get("result"));

        bed.Click("mcp-all");
        Assert.Equal(5, bed.Panel.ShownCount);

        // The search reads a call's tool, its summary and its arguments, ignoring case.
        bed.Panel.SetSearch("level1");
        Assert.Equal(1, bed.Panel.ShownCount);
        Assert.Equal("scene_read", bed.Panel.ShownEntry(0)!.Tool);
        Assert.True(bed.Find<Button>("mcp-clear-search")!.Visible);

        // The tool.
        bed.Panel.SetSearch("SCENE_READ");
        Assert.Equal(1, bed.Panel.ShownCount);

        // The summary's "entity: Lamp 3, value: 4.5", not the arguments' text.
        bed.Panel.SetSearch("lamp 3, value");
        Assert.Equal(1, bed.Panel.ShownCount);
        Assert.Equal("component_set", bed.Panel.ShownEntry(0)!.Tool);

        bed.Panel.SetSearch("nothing like it");
        Assert.Equal(0, bed.Panel.ShownCount);
        Assert.True(bed.Find<Label>("mcp-empty")!.Displayed);
        Assert.Equal("No call matches.", bed.Text("mcp-empty"));

        // Typed into the field, then cleared by its x.
        TextField? field = bed.Find<TextField>("mcp-search");
        Assert.NotNull(field);
        field.Text = "nothing like it";
        bed.Click("mcp-clear-search");
        Assert.Equal(string.Empty, field.Text);
        Assert.Equal(5, bed.Panel.ShownCount);
        Assert.False(bed.Find<Button>("mcp-clear-search")!.Visible);

        // A new call shows on the next update.
        bed.Call(5, "asset_list", "{}", ToolAnnotations.ReadOnly, false, "[]", 105);
        Assert.Equal(5, bed.Panel.ShownCount);
        bed.Panel.Update();
        Assert.Equal(6, bed.Panel.ShownCount);
        Assert.Equal("asset_list", bed.Panel.ShownEntry(0)!.Tool);

        bed.Click("mcp-clear");
        Assert.Equal(0, bed.Activity.Count);
        Assert.Equal(0, bed.Panel.ShownCount);
        Assert.Equal("All", bed.Find<Button>("mcp-all")!.Text);
        Assert.Equal("No calls yet. Agents' calls show here as they arrive.",
            bed.Text("mcp-empty"));
    }

    [Fact]
    public void TheChosenCallsArgumentsAndAnswerAnErrorUnderErrorCopyAsJsonNothingChosenShowsThePlaceholder()
    {
        Bed bed = new Bed();
        bed.Call(1, "component_set", "{\"entity\":\"Lamp 3\",\"value\":4.5}",
            ToolAnnotations.Overwrites, false, "{\"after\":4.5}",
            (3600 * 12) + (4 * 60) + 27, 0.002);
        bed.Call(2, "script_validate", "{}", ToolAnnotations.ReadOnly, true,
            "'speed' is not a member", (3600 * 12) + (5 * 60), 1.25);
        bed.Panel.Update();

        Assert.False(bed.Find<UIWidget>("mcp-detail")!.Displayed);
        Assert.True(bed.Find<UIWidget>("mcp-no-detail")!.Displayed);
        Assert.Null(bed.Panel.Selected);
        Assert.Equal(string.Empty, bed.Panel.SelectedCallJson());

        // Nothing chosen copies nothing.
        bed.Panel.CopySelectedCall();
        Assert.Equal(string.Empty, bed.Copied);

        // The older: component_set.
        bed.Panel.Select(1);
        Assert.NotNull(bed.Panel.Selected);
        Assert.True(bed.Find<UIWidget>("mcp-detail")!.Displayed);
        Assert.False(bed.Find<UIWidget>("mcp-no-detail")!.Displayed);
        Assert.Equal("component_set", bed.Text("mcp-detail-tool"));
        Assert.Equal("Done", bed.Text("mcp-detail-outcome"));
        Assert.True(bed.Find<UIWidget>("mcp-detail-outcome")!.HasClass("done"));
        Assert.Equal("12:04:27, 2 ms", bed.Text("mcp-detail-when"));
        Assert.Equal("Result", bed.Text("mcp-result-title"));

        TextArea arguments = bed.Find<TextArea>("mcp-arguments")!;
        string pretty = JsonValue.Parse("{\"entity\":\"Lamp 3\",\"value\":4.5}").ToJson(true);
        Assert.Equal(pretty, arguments.Text);

        // Laid out over lines.
        Assert.Contains('\n', arguments.Text);
        Assert.True(arguments.IsReadOnly);
        Assert.True(bed.Find<TextArea>("mcp-result")!.IsReadOnly);

        // Read from the top.
        Assert.Equal(0, bed.Find<TextArea>("mcp-result")!.Caret);

        bed.Click("mcp-detail-copy");
        Assert.Equal("the call", bed.CopiedWhat);
        JsonValue copied = JsonValue.Parse(bed.Copied);
        Assert.Equal("component_set", copied.Get("tool")!.AsString());
        Assert.Equal("Lamp 3", copied.Get("arguments")!.Get("entity")!.AsString());
        Assert.Equal("done", copied.Get("outcome")!.AsString());
        Assert.True(System.Math.Abs(copied.Get("result")!.Get("after")!.AsNumber() - 4.5) < 1e-9);
        Assert.True(System.Math.Abs(copied.Get("milliseconds")!.AsNumber() - 2.0) < 1e-9);
        Assert.Null(copied.Get("error"));

        // The failure: its error, as text.
        bed.Panel.Select(0);
        Assert.Equal("Failed", bed.Text("mcp-detail-outcome"));
        Assert.True(bed.Find<UIWidget>("mcp-detail-outcome")!.HasClass("failed"));
        Assert.False(bed.Find<UIWidget>("mcp-detail-outcome")!.HasClass("done"));

        // It answered at 12:05:00 after 1.25 s.
        Assert.Equal("12:04:59, 1.3 s", bed.Text("mcp-detail-when"));
        Assert.Equal("Error", bed.Text("mcp-result-title"));
        Assert.Equal("'speed' is not a member", bed.Find<TextArea>("mcp-result")!.Text);

        bed.Panel.CopySelectedCall();
        JsonValue failed = JsonValue.Parse(bed.Copied);
        Assert.Equal("'speed' is not a member", failed.Get("error")!.AsString());
        Assert.Null(failed.Get("result"));
        Assert.Equal("failed", failed.Get("outcome")!.AsString());

        // A running call says so; an event chosen shows the placeholder.
        ToolCallReport started = new ToolCallReport
        {
            Serial = 3,
            Phase = ToolCallPhase.Started,
            Tool = "asset_cook",
            Arguments = JsonValue.MakeObject(),
            Annotations = ToolAnnotations.Rebuilds,
            Result = string.Empty,
        };

        bed.Activity.Record(started, (3600 * 12) + (6 * 60));
        bed.Activity.RecordEvent("Stopped", (3600 * 12) + (7 * 60));
        bed.Panel.Update();
        Assert.Equal("asset_cook", bed.Panel.ShownEntry(1)!.Tool);
        bed.Panel.Select(1);
        Assert.Equal("Running", bed.Text("mcp-detail-outcome"));

        // No duration while it runs.
        Assert.Equal("12:06:00", bed.Text("mcp-detail-when"));
        Assert.Equal("(still running)", bed.Find<TextArea>("mcp-result")!.Text);

        bed.Panel.CopySelectedCall();
        JsonValue running = JsonValue.Parse(bed.Copied);
        Assert.Equal("running", running.Get("outcome")!.AsString());
        Assert.Null(running.Get("result"));
        Assert.Null(running.Get("error"));

        // The event.
        bed.Panel.Select(0);
        Assert.Null(bed.Panel.Selected);
        Assert.False(bed.Find<UIWidget>("mcp-detail")!.Displayed);
        Assert.True(bed.Find<UIWidget>("mcp-no-detail")!.Displayed);
    }

    [Fact]
    public void EachRowItsTimeItsMarkItsToolItsSummaryTheEditBadgeAndHowLongItTook()
    {
        Bed bed = new Bed();
        bed.Activity.RecordEvent("Listening on 127.0.0.1:7405", 3600 * 9);
        bed.Call(1, "component_set", "{\"entity\":\"Lamp 3\"}", ToolAnnotations.Overwrites, false,
            "{}", (3600 * 9) + (3 * 60) + 7, 0.038);
        bed.Call(2, "script_validate", "{}", ToolAnnotations.ReadOnly, true,
            "'speed' is not a member\nat line 3", (3600 * 9) + (4 * 60), 2.34);
        bed.Call(3, "scene_write", "{}", ToolAnnotations.Overwrites, true,
            "scene_write: missing required field 'source'", (3600 * 9) + (5 * 60), 0.0,
            ToolCallPhase.Refused);
        bed.Panel.Update();

        ListView? list = bed.Panel.List;
        Assert.NotNull(list);

        // The list a fixed size, so it realises its rows.
        list.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(1000.0f);
            s.Height = LayoutLength.Px(300.0f);
        });

        bed.Root.UpdateLayout();
        bed.Root.UpdateLayout();

        List<UIWidget> rows = [];
        for (int item = 0; item < 4; item++)
        {
            ItemRow? row = list.RowForItem(item);
            Assert.True(row != null, $"row {item} realised");
            UIWidget? content = row.Content as UIWidget;
            Assert.NotNull(content);
            Assert.True(content.HasClass("mcp-row"));
            rows.Add(content);
        }

        // The refusal, newest: its reason, no Edit badge though its tool writes, no duration.
        UIWidget refusal = rows[0];
        Assert.True(refusal.HasClass("refused"));
        Assert.False(refusal.HasClass("failed"));
        Assert.True(((UIWidget)refusal.GetChildAt(1)!).HasClass("refused"));
        Assert.Equal("scene_write", Part(refusal, 2).Text);
        Assert.Equal("scene_write: missing required field 'source'", Part(refusal, 3).Text);
        Assert.False(Part(refusal, 4).Displayed);
        Assert.Equal("refused", Part(refusal, 5).Text);

        // The failure: its first line of error.
        UIWidget failure = rows[1];
        Assert.True(failure.HasClass("failed"));
        Assert.True(((UIWidget)failure.GetChildAt(1)!).HasClass("failed"));

        // It answered at 09:04:00 after 2.34 s.
        Assert.Equal("09:03:58", Part(failure, 0).Text);
        Assert.Equal("script_validate", Part(failure, 2).Text);
        Assert.Equal("'speed' is not a member", Part(failure, 3).Text);

        // A read: no Edit badge.
        Assert.False(Part(failure, 4).Displayed);
        Assert.Equal("2.3 s", Part(failure, 5).Text);

        // The edit: its badge, its arguments as the summary.
        UIWidget edit = rows[2];
        Assert.True(edit.HasClass("done"));
        Assert.False(edit.HasClass("failed"));
        Assert.Equal("09:03:07", Part(edit, 0).Text);
        Assert.Equal("entity: Lamp 3", Part(edit, 3).Text);
        Assert.True(Part(edit, 4).Displayed);
        Assert.Equal("Edit", Part(edit, 4).Text);
        Assert.True(Part(edit, 4).HasClass("edit"));
        Assert.Equal("38 ms", Part(edit, 5).Text);

        // The event: no tool, its text, no duration.
        UIWidget listening = rows[3];
        Assert.True(listening.HasClass("event"));
        Assert.True(((UIWidget)listening.GetChildAt(1)!).HasClass("event"));
        Assert.False(Part(listening, 2).Displayed);
        Assert.Equal("Listening on 127.0.0.1:7405", Part(listening, 3).Text);
        Assert.False(Part(listening, 4).Displayed);
        Assert.Equal(string.Empty, Part(listening, 5).Text);
    }

    [Fact]
    public void ARowsTimeAndDuration()
    {
        Assert.Equal("09:03:07", McpPanel.TimeText((3600 * 9) + (60 * 3) + 7));
        Assert.Equal("23:59:59",
            McpPanel.TimeText((86400 * 3) + (3600 * 23) + (60 * 59) + 59));
        Assert.Equal("0 ms", McpPanel.TookText(TimeSpan.FromMilliseconds(0.4)));
        Assert.Equal("38 ms", McpPanel.TookText(TimeSpan.FromMilliseconds(38.0)));
        Assert.Equal("999 ms", McpPanel.TookText(TimeSpan.FromMilliseconds(999.0)));
        Assert.Equal("2.3 s", McpPanel.TookText(TimeSpan.FromSeconds(2.34)));
        Assert.Equal("1.0 s", McpPanel.TookText(TimeSpan.FromSeconds(1.0)));
    }

    /// With no service (no activity), the panel shows the bar and an empty list, and Clear and
    /// the filters do nothing that faults.
    [Fact]
    public void NoActivityAnEmptyListAndNothingFaults()
    {
        Bed bed = new Bed
        {
            HasActivity = false,
        };

        bed.Panel.Update();
        bed.Click("mcp-clear");
        bed.Click("mcp-failed");
        Assert.Equal(0, bed.Panel.ShownCount);
        Assert.Null(bed.Panel.ShownEntry(0));
        Assert.Equal("No calls yet. Agents' calls show here as they arrive.",
            bed.Text("mcp-empty"));
        bed.Panel.Select(0);
        Assert.Null(bed.Panel.Selected);
    }

    private static Label Part(UIWidget row, int at) => (Label)row.GetChildAt(at)!;

    /// A host the panel drives: whether it listens, its port and client, what was copied.
    private sealed class Bed
    {
        internal Bed()
        {
            Panel = new McpPanel(new McpPanelSeams
            {
                Activity = () => HasActivity ? Activity : null,
                Listening = () => Listening,
                Port = () => Listening ? (ushort)7405 : (ushort)0,
                ConfiguredPort = () => 7405u,
                Client = () => Client,
                Start = () =>
                {
                    Listening = CanListen;
                    return Listening;
                },
                Stop = () => Listening = false,
                ConnectCommand = () =>
                    Listening ? "claude mcp add engine-editor" : string.Empty,
                StartsWithProject = () => WithProject,
                SetStartsWithProject = on => WithProject = on,
                Copy = (text, what) =>
                {
                    Copied = text;
                    CopiedWhat = what;
                },
                Preferences = () => Preferences++,
            },
                MarkupFixtures.LoadMarkup(McpPanel.MarkupPath));

            Assert.NotNull(Panel.Content);
            Root = GuiFixtures.NewScene(1800.0f, 500.0f);
            Panel.Content.EditLayoutStyle(s =>
            {
                s.Width = LayoutLength.Px(1800.0f);
                s.Height = LayoutLength.Px(500.0f);
            });

            Root.AddChild(Panel.Content);
            Root.UpdateLayout();
        }

        internal McpActivity Activity { get; } = new McpActivity();

        internal bool Listening { get; set; }

        internal bool CanListen { get; set; } = true;

        internal bool WithProject { get; set; }

        internal bool HasActivity { get; set; } = true;

        internal string Client { get; set; } = string.Empty;

        internal string Copied { get; private set; } = string.Empty;

        internal string CopiedWhat { get; private set; } = string.Empty;

        internal int Preferences { get; private set; }

        internal SceneRoot Root { get; }

        internal McpPanel Panel { get; }

        internal T? Find<T>(string id)
            where T : Node => Panel.Content!.FindElement(id) as T;

        /// Activates a button or check box, as a click does.
        internal void Click(string id)
        {
            Node? node = Find<Node>(id);
            Assert.True(node != null, $"no '{id}'");
            Assert.True(node.HandleActivate(), $"'{id}' did not activate");
        }

        internal string Text(string id) => Find<Label>(id)!.Text;

        internal void Call(ulong serial, string tool, string arguments,
            ToolAnnotations annotations, bool isError, string result, long at,
            double seconds = 0.002, ToolCallPhase phase = ToolCallPhase.Finished) =>
            Activity.Record(
                new ToolCallReport
                {
                    Serial = serial,
                    Phase = phase,
                    Tool = tool,
                    Arguments = JsonValue.Parse(arguments),
                    Annotations = annotations,
                    IsError = isError,
                    Result = result,
                    Elapsed = TimeSpan.FromSeconds(seconds),
                },
                at);
    }
}
