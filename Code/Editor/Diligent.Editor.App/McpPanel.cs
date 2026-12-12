using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Json;

namespace Diligent.Editor.App;

/// What the MCP panel shows and does, from the application. One hook not given reads as nothing (no
/// activity, stopped, no client) and does nothing.
public sealed class McpPanelSeams
{
    /// The service's activity. BORROWED; null while there is no service.
    public Func<McpActivity?>? Activity;

    public Func<bool>? Listening;

    /// Where the host listens (0: stopped).
    public Func<ushort>? Port;

    /// Where it starts.
    public Func<uint>? ConfiguredPort;

    /// The client that connected ("claude-code 2.1.0"; empty: none yet).
    public Func<string>? Client;

    /// The user's Start; false when it could not listen.
    public Func<bool>? Start;

    /// The user's Stop.
    public System.Action? Stop;

    /// The command that wires an agent to the running host; empty while stopped.
    public Func<string>? ConnectCommand;

    public Func<bool>? StartsWithProject;

    public System.Action<bool>? SetStartsWithProject;

    /// Puts `text` on the clipboard; `what` names it for the user ("the connect command").
    public System.Action<string, string>? Copy;

    public System.Action? Preferences;
}

/// The MCP panel. Its frame is markup (Data/Editor/Mcp.xml). The bar shows the host's state (a dot
/// lit while it listens, where it listens, the client that connected), Start or Stop, Copy Connect
/// Command (the command that wires an agent to the host, with its token) and whether the host starts
/// with each project (the MCP preference); then a chip per filter (All; Edits, the calls whose tool
/// creates, overwrites or deletes authored data; Failed, holding the calls refused before any tool
/// ran too: an unknown tool, arguments the schema refuses), each with its count, a search over a
/// call's tool, summary and arguments, Clear and the preferences. Under it the activity
/// (McpActivity), newest first: each call's time, outcome, tool, summary, an Edit badge and how long
/// it took, with the host's own events between; beside it the chosen call's arguments and answer,
/// read only, and Copy as JSON. It is refreshed once a frame from the activity.
public sealed class McpPanel
{
    /// Its frame under the data root.
    public const string MarkupPath = "Editor/Mcp.xml";

    private static readonly string[] OutcomeClasses =
        ["running", "done", "failed", "abandoned", "refused"];

    private static readonly string[] RowClasses =
        ["running", "done", "failed", "abandoned", "refused", "event"];

    private readonly Node? m_content;

    private readonly McpPanelSeams m_seams;

    /// Borrowed; the content's.
    private readonly ListView? m_list;

    /// Borrowed; the content's.
    private readonly Button?[] m_chips = new Button?[3];

    /// The entries shown, newest first, by their place in the activity.
    private readonly List<int> m_shown = [];

    /// The calls each filter holds (events are none of them).
    private readonly int[] m_counts = new int[3];

    private readonly EntryModel m_model;

    private Filter m_filter = Filter.All;

    /// What a call must contain to show; empty shows every entry.
    private string m_search = string.Empty;

    private ulong m_revision;

    private bool m_listed;

    private bool m_startFailed;

    /// The call the detail shows, and its outcome then: rewritten only when either moves.
    private ulong m_detailId;

    private McpActivity.Outcome m_detailOutcome = McpActivity.Outcome.Done;

    /// Over its frame `content` (the markup's: its parts by id); null shows nothing.
    public McpPanel(McpPanelSeams seams, Node? content)
    {
        ArgumentNullException.ThrowIfNull(seams);
        m_seams = seams;
        m_content = content;
        m_model = new EntryModel(this);
        if (m_content == null)
        {
            return;
        }

        m_list = Find<ListView>("mcp-list");
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                Create = type => MakeRow(),
                Bind = BindRow,
            };
            m_list.SetRowFactory(rows);
            m_list.Model = m_model;
            m_list.SetOnSelectionChanged(index => ShowDetail());
        }

        string[] chips = ["mcp-all", "mcp-edits", "mcp-failed"];
        for (int i = 0; i < 3; i++)
        {
            m_chips[i] = Find<Button>(chips[i]);
            if (m_chips[i] != null)
            {
                Filter filter = (Filter)i;
                m_chips[i]!.SetOnClick(() => SetFilter(filter));
            }
        }

        Find<TextField>("mcp-search")?.SetOnTextChanging(text => SetSearch(new string(text)));
        Find<Button>("mcp-clear-search")?.SetOnClick(() =>
        {
            TextField? field = Find<TextField>("mcp-search");
            if (field != null)
            {
                field.Text = string.Empty;
            }

            SetSearch(string.Empty);
        });
        Find<Button>("mcp-clear")?.SetOnClick(Clear);
        Find<Button>("mcp-start")?.SetOnClick(Start);
        Find<Button>("mcp-stop")?.SetOnClick(Stop);
        Find<Button>("mcp-copy-connect")?.SetOnClick(CopyConnectCommand);
        Find<Button>("mcp-preferences")?.SetOnClick(() => m_seams.Preferences?.Invoke());
        Find<CheckBox>("mcp-with-project")?.SetOnToggled(on =>
            m_seams.SetStartsWithProject?.Invoke(on));
        Find<Button>("mcp-detail-copy")?.SetOnClick(CopySelectedCall);
        foreach (string id in (string[])["mcp-arguments", "mcp-result"])
        {
            TextArea? area = Find<TextArea>(id);
            if (area != null)
            {
                area.IsReadOnly = true;
            }
        }

        Update();
    }

    public enum Filter : byte
    {
        All,
        Edits,
        Failed,
    }

    /// Its frame.
    public Node? Content => m_content;

    public Filter CurrentFilter => m_filter;

    /// The rows shown, newest first.
    public int ShownCount => m_shown.Count;

    /// The list (its selection, for a test).
    public ListView? List => m_list;

    /// The chosen call (null: none, or an event). BORROWED, the activity's.
    public McpActivity.Entry? Selected
    {
        get
        {
            if (m_list == null)
            {
                return null;
            }

            McpActivity.Entry? entry = ShownEntry(m_list.SelectedItem);
            return ((entry != null) && entry.IsCall) ? entry : null;
        }
    }

    /// A time of day as hh:mm:ss, from local seconds since 1970.
    public static string TimeText(long at)
    {
        CivilTime time = WallClock.CivilTimeOf(at);
        return string.Create(CultureInfo.InvariantCulture,
            $"{time.Hour:D2}:{time.Minute:D2}:{time.Second:D2}");
    }

    /// How long a call took: whole milliseconds under a second, tenths of a second above.
    public static string TookText(TimeSpan elapsed)
    {
        double seconds = elapsed.TotalSeconds;
        if (seconds < 1.0)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{(long)((seconds * 1000.0) + 0.5)} ms");
        }

        long tenths = (long)((seconds * 10.0) + 0.5);
        return string.Create(CultureInfo.InvariantCulture,
            $"{tenths / 10}.{tenths % 10} s");
    }

    /// Called each frame: the bar follows the host, the list and the detail the activity.
    public void Update()
    {
        ShowState();
        McpActivity? activity = Activity();
        ulong revision = (activity != null) ? activity.Revision : 0;
        if ((revision != m_revision) || !m_listed)
        {
            m_revision = revision;
            m_listed = true;
            Refilter();
            ShowChrome();
            ShowDetail();
        }
    }

    public void Start()
    {
        m_startFailed = (m_seams.Start != null) && !m_seams.Start();
        ShowState();
    }

    public void Stop()
    {
        m_startFailed = false;
        m_seams.Stop?.Invoke();
        ShowState();
    }

    public void CopyConnectCommand()
    {
        string command = m_seams.ConnectCommand?.Invoke() ?? string.Empty;
        if (command.Length > 0)
        {
            m_seams.Copy?.Invoke(command, "the connect command");
        }
    }

    public void Clear()
    {
        Activity()?.Clear();
        Update();
    }

    public void SetFilter(Filter filter)
    {
        if (m_filter == filter)
        {
            return;
        }

        m_filter = filter;
        Refilter();
        ShowChrome();
        ShowDetail();
    }

    /// Shows only the calls whose tool, summary or arguments hold `text`, ignoring case; empty shows
    /// them all. The search field calls it as the user types.
    public void SetSearch(string text)
    {
        if (m_search == text)
        {
            return;
        }

        m_search = text;
        Refilter();
        ShowChrome();
        ShowDetail();
    }

    /// A shown row's entry; null past the end. BORROWED, the activity's.
    public McpActivity.Entry? ShownEntry(int row)
    {
        McpActivity? activity = Activity();
        return ((activity == null) || (row < 0) || (row >= m_shown.Count))
            ? null
            : activity[m_shown[row]];
    }

    /// Chooses a shown row, so the detail shows it.
    public void Select(int row)
    {
        if ((m_list != null) && (row >= 0) && (row < m_shown.Count))
        {
            m_list.SelectedItem = row;
        }

        ShowDetail();
    }

    /// The chosen call as JSON: its tool, arguments, outcome, how long it took and its answer (an
    /// error's under "error"). Empty when none is chosen.
    public string SelectedCallJson()
    {
        McpActivity.Entry? entry = Selected;
        if (entry == null)
        {
            return string.Empty;
        }

        JsonValue call = JsonValue.MakeObject();
        call.Set("tool", JsonValue.MakeString(entry.Tool));
        call.Set("arguments", ParsedOrText(entry.Arguments));
        call.Set("outcome", JsonValue.MakeString(OutcomeName(entry.Outcome)));
        call.Set("milliseconds",
            JsonValue.MakeNumber((long)((entry.Elapsed.TotalSeconds * 1000.0) + 0.5)));
        if ((entry.Outcome == McpActivity.Outcome.Done) || WentWrong(entry))
        {
            call.Set(WentWrong(entry) ? "error" : "result", ParsedOrText(entry.Result));
        }

        return call.ToJson(true);
    }

    public void CopySelectedCall()
    {
        string json = SelectedCallJson();
        if (json.Length > 0)
        {
            m_seams.Copy?.Invoke(json, "the call");
        }
    }

    /// What the Beef's destructor did: the panel may hold the content past this view, so what of the
    /// list calls back here goes first.
    public void Detach()
    {
        if (m_list != null)
        {
            m_list.SetOnSelectionChanged(null);
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }
    }

    private static void SetText(Label? label, string text)
    {
        if ((label != null) && (label.Text != text))
        {
            label.Text = text;
        }
    }

    private static void SetClass(UIWidget? widget, string name, bool on)
    {
        if ((widget == null) || (widget.HasClass(name) == on))
        {
            return;
        }

        if (on)
        {
            widget.AddClass(name);
        }
        else
        {
            widget.RemoveClass(name);
        }
    }

    /// Failed, or refused before any tool ran: what the Failed filter shows.
    private static bool WentWrong(McpActivity.Entry entry) =>
        entry.IsCall && ((entry.Outcome == McpActivity.Outcome.Failed)
            || (entry.Outcome == McpActivity.Outcome.Refused));

    private static string OutcomeName(McpActivity.Outcome outcome) => outcome switch
    {
        McpActivity.Outcome.Running => "running",
        McpActivity.Outcome.Failed => "failed",
        McpActivity.Outcome.Abandoned => "abandoned",
        McpActivity.Outcome.Refused => "refused",
        _ => "done",
    };

    /// JSON text as a value, or the text itself as a string when it is not JSON (an error message).
    private static JsonValue ParsedOrText(string text)
    {
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(text, parsed);
        return parsed.Ok ? parsed.TakeValue() : JsonValue.MakeString(text);
    }

    /// JSON text laid out over lines; text that is not JSON as it is.
    private static string Pretty(string text)
    {
        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(text, parsed);
        return parsed.Ok ? parsed.Value.ToJson(true) : text;
    }

    private static void AddLabel(Node row, string className, bool mono)
    {
        Label label = new Label();
        label.AddClass(className);
        if (mono)
        {
            label.AddClass("mono");
        }

        row.AddChild(label);
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    private McpActivity? Activity() => m_seams.Activity?.Invoke();

    /// Whether an entry passes the filter and the search.
    private bool Passes(McpActivity.Entry entry)
    {
        if ((m_filter == Filter.Edits) && !(entry.IsCall && entry.Changes))
        {
            return false;
        }

        if ((m_filter == Filter.Failed) && !WentWrong(entry))
        {
            return false;
        }

        if (m_search.Length == 0)
        {
            return true;
        }

        if (entry.Tool.Contains(m_search, StringComparison.OrdinalIgnoreCase)
            || entry.Arguments.Contains(m_search, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return McpActivity.Summary(entry).Contains(m_search,
            StringComparison.OrdinalIgnoreCase);
    }

    private void Refilter()
    {
        m_shown.Clear();
        Array.Clear(m_counts);
        McpActivity? activity = Activity();
        if (activity != null)
        {
            for (int i = activity.Count - 1; i >= 0; i--)
            {
                McpActivity.Entry entry = activity[i];
                if (entry.IsCall)
                {
                    m_counts[(int)Filter.All]++;
                    if (entry.Changes)
                    {
                        m_counts[(int)Filter.Edits]++;
                    }

                    if (WentWrong(entry))
                    {
                        m_counts[(int)Filter.Failed]++;
                    }
                }

                if (Passes(entry))
                {
                    m_shown.Add(i);
                }
            }
        }

        m_model.Reset();
    }

    /// The bar: the host's state, the controls that apply to it, the preference.
    private void ShowState()
    {
        bool listening = (m_seams.Listening != null) && m_seams.Listening();
        if (listening)
        {
            m_startFailed = false;
        }

        ushort port = (m_seams.Port != null) ? m_seams.Port() : (ushort)0;
        uint configured = (m_seams.ConfiguredPort != null) ? m_seams.ConfiguredPort() : 0;
        SetClass(Find<UIWidget>("mcp-dot"), "on", listening);
        SetText(Find<Label>("mcp-state"), listening
            ? string.Create(CultureInfo.InvariantCulture, $"Listening on 127.0.0.1:{port}")
            : (m_startFailed ? "Could not start" : "Stopped"));
        string client;
        if (listening)
        {
            client = m_seams.Client?.Invoke() ?? string.Empty;
            if (client.Length == 0)
            {
                client = "no client yet";
            }
        }
        else if (m_startFailed)
        {
            client = string.Create(CultureInfo.InvariantCulture,
                $"127.0.0.1:{configured} is taken, by another editor most likely; change the port in the preferences");
        }
        else
        {
            client = "Agents cannot reach the editor";
        }

        SetText(Find<Label>("mcp-client"), client);
        Button? start = Find<Button>("mcp-start");
        if (start != null)
        {
            start.Displayed = !listening;
            string tooltip = string.Create(CultureInfo.InvariantCulture,
                $"Start the MCP host on 127.0.0.1:{configured}");
            if (start.Tooltip != tooltip)
            {
                start.Tooltip = tooltip;
            }
        }

        Button? stop = Find<Button>("mcp-stop");
        if (stop != null)
        {
            stop.Displayed = listening;
        }

        Button? copy = Find<Button>("mcp-copy-connect");
        if (copy != null)
        {
            copy.Displayed = listening;
        }

        CheckBox? withProject = Find<CheckBox>("mcp-with-project");
        if (withProject != null)
        {
            bool on = (m_seams.StartsWithProject != null) && m_seams.StartsWithProject();
            if (withProject.Checked != on)
            {
                withProject.Checked = on;
            }
        }
    }

    /// The chips' counts and states, the search's x, the empty line.
    private void ShowChrome()
    {
        string[] names = ["All", "Edits", "Failed"];
        for (int i = 0; i < 3; i++)
        {
            Button? chip = m_chips[i];
            if (chip == null)
            {
                continue;
            }

            string text = (m_counts[i] != 0)
                ? string.Create(CultureInfo.InvariantCulture, $"{names[i]}  {m_counts[i]}")
                : names[i];
            if (chip.Text != text)
            {
                chip.Text = text;
            }

            SetClass(chip, "checked", (int)m_filter == i);
        }

        Button? clearSearch = Find<Button>("mcp-clear-search");
        if (clearSearch != null)
        {
            // Keeps its place: the field does not jump.
            clearSearch.Visible = m_search.Length > 0;
        }

        Label? empty = Find<Label>("mcp-empty");
        if (empty != null)
        {
            empty.Displayed = m_shown.Count == 0;
            McpActivity? activity = Activity();
            bool none = (activity == null) || (activity.Count == 0);
            SetText(empty, none
                ? "No calls yet. Agents' calls show here as they arrive."
                : "No call matches.");
        }
    }

    /// The chosen call's head, arguments and answer; the placeholder when none is chosen.
    private void ShowDetail()
    {
        McpActivity.Entry? entry = Selected;
        UIWidget? detail = Find<UIWidget>("mcp-detail");
        if (detail != null)
        {
            detail.Displayed = entry != null;
        }

        UIWidget? noDetail = Find<UIWidget>("mcp-no-detail");
        if (noDetail != null)
        {
            noDetail.Displayed = entry == null;
        }

        if (entry == null)
        {
            m_detailId = 0;
            return;
        }

        // Rewritten only when the call or its outcome changed, so a selection in the text stays.
        if ((m_detailId == entry.Id) && (m_detailOutcome == entry.Outcome))
        {
            return;
        }

        m_detailId = entry.Id;
        m_detailOutcome = entry.Outcome;
        SetText(Find<Label>("mcp-detail-tool"), entry.Tool);
        Label? outcome = Find<Label>("mcp-detail-outcome");
        if (outcome != null)
        {
            string[] texts = ["Running", "Done", "Failed", "Abandoned", "Refused"];
            SetText(outcome, texts[(int)entry.Outcome]);
            foreach (string name in OutcomeClasses)
            {
                SetClass(outcome, name, name == OutcomeName(entry.Outcome));
            }
        }

        string stamp = TimeText(entry.At);
        if ((entry.Outcome != McpActivity.Outcome.Running)
            && (entry.Outcome != McpActivity.Outcome.Refused))
        {
            // A refusal took no time.
            stamp += ", " + TookText(entry.Elapsed);
        }

        SetText(Find<Label>("mcp-detail-when"), stamp);
        TextArea? arguments = Find<TextArea>("mcp-arguments");
        if (arguments != null)
        {
            arguments.Text = Pretty(entry.Arguments);

            // Read from the top.
            arguments.Caret = 0;
        }

        SetText(Find<Label>("mcp-result-title"), WentWrong(entry) ? "Error" : "Result");
        TextArea? result = Find<TextArea>("mcp-result");
        if (result != null)
        {
            result.Text = (entry.Outcome == McpActivity.Outcome.Running)
                ? "(still running)"
                : ((entry.Outcome == McpActivity.Outcome.Abandoned)
                    ? "(no answer: the caller left or the host stopped)"
                    : Pretty(entry.Result));
            result.Caret = 0;
        }
    }

    /// A row: its time, its outcome's mark, its tool, its summary, the Edit badge and how long it
    /// took.
    private static Panel MakeRow()
    {
        Panel row = new Panel();
        row.AddClass("mcp-row");
        AddLabel(row, "mcp-time", true);
        Panel mark = new Panel();
        mark.AddClass("mcp-mark");
        row.AddChild(mark);
        AddLabel(row, "mcp-tool", true);
        AddLabel(row, "mcp-summary", false);
        AddLabel(row, "mcp-badge", false);
        AddLabel(row, "mcp-took", true);
        return row;
    }

    private void BindRow(Node node, ModelIndex index)
    {
        McpActivity.Entry? entry = ShownEntry(index.Row);
        if ((node is not UIWidget row) || (entry == null) || (row.ChildCount < 6))
        {
            return;
        }

        bool call = entry.IsCall;
        string outcome = call ? OutcomeName(entry.Outcome) : "event";
        foreach (string name in RowClasses)
        {
            SetClass(row, name, name == outcome);
            SetClass(row.GetChildAt(1) as UIWidget, name, name == outcome);
        }

        SetText(row.GetChildAt(0) as Label, TimeText(entry.At));
        if (row.GetChildAt(2) is Label tool)
        {
            SetText(tool, call ? entry.Tool : string.Empty);
            tool.Displayed = call;
        }

        SetText(row.GetChildAt(3) as Label, McpActivity.Summary(entry));
        if (row.GetChildAt(4) is Label badge)
        {
            badge.Displayed = call && entry.Changes;
            SetText(badge, "Edit");
            SetClass(badge, "edit", true);
        }

        string took = string.Empty;
        if (call)
        {
            took = (entry.Outcome == McpActivity.Outcome.Running)
                ? "running"
                : ((entry.Outcome == McpActivity.Outcome.Refused)
                    ? "refused"
                    : TookText(entry.Elapsed));
        }

        SetText(row.GetChildAt(5) as Label, took);
    }

    /// The shown entries as the list's model: a row's id its entry's, so a selection follows it.
    private sealed class EntryModel : IModel
    {
        private readonly McpPanel m_panel;

        public EntryModel(McpPanel panel) => m_panel = panel;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_panel.m_shown.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
        {
            McpActivity.Entry? entry = m_panel.ShownEntry(index.Row);
            return ((role != ModelRole.Display) || (entry == null))
                ? default
                : new Variant(entry.Tool);
        }

        public override ulong IdOf(ModelIndex index)
        {
            McpActivity.Entry? entry = m_panel.ShownEntry(index.Row);
            return (entry != null) ? entry.Id : NoItem;
        }

        public override ModelIndex IndexOfId(ulong id)
        {
            for (int row = 0; row < m_panel.m_shown.Count; row++)
            {
                if (m_panel.ShownEntry(row)!.Id == id)
                {
                    return Index(row);
                }
            }

            return new ModelIndex();
        }

        public void Reset() => NotifyReset();
    }
}
