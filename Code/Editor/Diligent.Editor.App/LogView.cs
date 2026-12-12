using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// The Console panel. Its frame is markup (Data/Editor/Console.xml): a chip per level (Debug, holding
/// the trace lines too, Info, Warnings, Errors, holding the critical ones) with how many lines it
/// holds, on showing them; a search matching anywhere in a line ignoring case, cleared by its x;
/// Clear; then the lines on a virtualised list, each its time since the editor started and
/// `[Category] message` in its level's colour. The newest line is followed until the user scrolls up,
/// and again once they are back at the bottom. Rows select as any list's do (click, Ctrl, Shift,
/// Ctrl+A); Ctrl+C or the menu's Copy puts the selected lines on the clipboard, oldest first, one per
/// line. The entries are capped (the oldest trimmed); a selection is by entry, so it survives a trim.
/// Fed once a frame from the editor's log buffer (EditorApplication.DrainLog). A line's references (a
/// file at a line, an asset) that something can follow show as underlined links: a click on one
/// follows it, and a double click on the line follows its first reference, opening what a click only
/// selects.
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class LogView
{
    /// Its frame under the data root.
    public const string MarkupPath = "Editor/Console.xml";

    /// The cap on the lines kept; the oldest are trimmed.
    public const int MaxEntries = 1000;

    /// This near the bottom counts as at it: a new line is followed.
    private const float FollowSlack = 4.0f;

    private readonly Node? m_content;

    private readonly LineModel m_model;

    private readonly List<Entry> m_entries = [];

    /// The entries shown, by their place in m_entries.
    private readonly List<int> m_shown = [];

    /// The lines each level holds now.
    private readonly int[] m_counts = new int[LogBuckets.Count];

    private readonly bool[] m_visible = [true, true, true, true];

    /// Borrowed; the content's.
    private readonly Button?[] m_chips = new Button?[LogBuckets.Count];

    /// Each row's text label (the list keeps them while the view lives) and the entry it shows now.
    private readonly List<(Label Label, ulong Entry)> m_bound = [];

    /// Borrowed; the content's.
    private readonly ListView? m_list;

    private readonly uint m_keyListener;
    private readonly uint m_menuListener;

    private Menu? m_menu;

    /// What a line must contain to show; empty shows every line.
    private string m_search = string.Empty;

    private ulong m_nextId = 1;

    private System.Action<int>? m_onCopied;

    private Func<LogReference, bool>? m_canFollow;

    private System.Action<LogReference, bool>? m_follow;

    /// Over its frame `content` (the markup's: its parts by id); null shows nothing.
    public LogView(Node? content)
    {
        m_content = content;
        m_model = new LineModel(this);
        if (m_content == null)
        {
            return;
        }

        m_list = Find<ListView>("console-list");
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                Create = type => MakeRow(),
                Bind = BindRow,
            };
            m_list.SetRowFactory(rows);
            m_list.Model = m_model;

            // A double click (or Enter) on a line follows its first reference.
            m_list.SetOnActivated(index =>
            {
                if (index.Row >= 0)
                {
                    _ = FollowFirst(index.Row);
                }
            });

            // Ctrl+C before the list's own keys; the menu's Copy, Select All and Clear.
            m_keyListener = m_list.AddEventListener(EventType.KeyDown, e =>
            {
                KeyEvent key = (KeyEvent)e;
                if (((KeyCode)key.KeyCode == KeyCode.C)
                    && (key.Modifiers == Events.KeyModCtrl))
                {
                    CopySelection();
                    e.Handled = true;
                }
            }, true);

            m_menuListener = m_list.AddEventListener(EventType.ContextMenu, e =>
            {
                ShowMenu(((MouseEvent)e).Position);
                e.Handled = true;
            });
        }

        string[] chips = ["console-debug", "console-info", "console-warnings",
            "console-errors"];
        for (int i = 0; i < LogBuckets.Count; i++)
        {
            m_chips[i] = Find<Button>(chips[i]);
            if (m_chips[i] != null)
            {
                LogBucket bucket = (LogBucket)i;
                m_chips[i]!.SetOnClick(() =>
                    SetBucketVisible(bucket, !IsBucketVisible(bucket)));
            }
        }

        Find<TextField>("console-search")?.SetOnTextChanging(text => SetSearch(new string(text)));
        Find<Button>("console-clear-search")?.SetOnClick(() =>
        {
            TextField? field = Find<TextField>("console-search");
            if (field != null)
            {
                field.Text = string.Empty;
            }

            SetSearch(string.Empty);
        });
        Find<Button>("console-clear")?.SetOnClick(Clear);
        ShowChrome();
    }

    /// Its frame.
    public Node? Content => m_content;

    public int EntryCount => m_entries.Count;

    public int ShownCount => m_shown.Count;

    public string Search => m_search;

    /// The list (its selection, for a test).
    public ListView? List => m_list;

    /// The menu the list's context menu opened while it is open, else null.
    public Menu? OpenMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Told how many lines a copy put on the clipboard (the application's notice).
    public void SetOnCopied(System.Action<int>? copied) => m_onCopied = copied;

    /// What follows a reference (the context's handlers): whether one can, and following it
    /// (`open`: a double click). Unset: references show as text.
    public void SetFollow(Func<LogReference, bool>? canFollow,
        System.Action<LogReference, bool>? follow)
    {
        m_canFollow = canFollow;
        m_follow = follow;
    }

    /// One line, at the end; the oldest go past the cap. `time` is when it was written, since the
    /// editor started. `references` are the line's (borrowed), their parts in `message`.
    public void AddEntry(LogLevel level, string category, string message,
        TimeSpan time = default, IReadOnlyList<LogReference>? references = null)
    {
        bool follow = IsAtBottom();
        Entry entry = new Entry
        {
            Level = level,
            Text = (category.Length == 0)
                ? message
                : string.Create(CultureInfo.InvariantCulture, $"[{category}] {message}"),
            Time = time,
            Id = m_nextId++,
        };

        // The category before the message.
        int shift = entry.Text.Length - message.Length;
        if (references != null)
        {
            foreach (LogReference reference in references)
            {
                if ((m_canFollow == null) || !m_canFollow(reference))
                {
                    continue;
                }

                LogReference shown = reference.Clone();
                if (shown.Length > 0)
                {
                    shown.Start += shift;
                }

                entry.References.Add(shown);
            }
        }

        entry.Markup = LinkMarkup(entry.Text, entry.References);
        m_counts[(int)LogBuckets.Of(level)]++;
        m_entries.Add(entry);
        bool reset = false;
        while (m_entries.Count > MaxEntries)
        {
            Entry oldest = m_entries[0];
            m_counts[(int)LogBuckets.Of(oldest.Level)]--;
            m_entries.RemoveAt(0);
            reset = true;
        }

        if (reset)
        {
            // The places in m_entries moved.
            Refilter();
        }
        else if (Shows(entry))
        {
            m_shown.Add(m_entries.Count - 1);
            m_model.Inserted(m_shown.Count - 1);
        }

        ShowChrome();
        if (follow && (m_list != null) && (m_shown.Count > 0))
        {
            m_list.ScrollToItem(m_shown.Count - 1);
        }
    }

    public void Clear()
    {
        m_entries.Clear();
        Array.Clear(m_counts);
        Refilter();
        ShowChrome();
    }

    /// A shown line's rich text with its references as links; empty when it shows plain.
    public string ShownMarkup(int row) =>
        ((row >= 0) && (row < m_shown.Count))
            ? m_entries[m_shown[row]].Markup
            : string.Empty;

    /// A shown line's references that can be followed, their parts in its text.
    public IReadOnlyList<LogReference> ShownReferences(int row) =>
        ((row >= 0) && (row < m_shown.Count))
            ? m_entries[m_shown[row]].References
            : [];

    /// Follows a shown line's reference `index` (its link's click, or with `open` a double click).
    public bool FollowReference(int row, int index, bool open)
    {
        if ((row < 0) || (row >= m_shown.Count) || (m_follow == null))
        {
            return false;
        }

        Entry entry = m_entries[m_shown[row]];
        if ((index < 0) || (index >= entry.References.Count))
        {
            return false;
        }

        m_follow(entry.References[index], open);
        return true;
    }

    /// Follows a shown line's first reference, opening it (the line's double click).
    public bool FollowFirst(int row) => FollowReference(row, 0, true);

    /// The lines a level holds now (shown or not).
    public int CountOf(LogBucket bucket) => m_counts[(int)bucket];

    /// A shown line's text ("[Category] message"); empty past the end.
    public string ShownText(int row) =>
        ((row >= 0) && (row < m_shown.Count))
            ? m_entries[m_shown[row]].Text
            : string.Empty;

    /// A shown line's time as its row shows it (hh:mm:ss); empty past the end.
    public string ShownTime(int row) =>
        ((row >= 0) && (row < m_shown.Count))
            ? TimeText(m_entries[m_shown[row]].Time)
            : string.Empty;

    public bool IsBucketVisible(LogBucket bucket) => m_visible[(int)bucket];

    public void SetBucketVisible(LogBucket bucket, bool visible)
    {
        if (m_visible[(int)bucket] == visible)
        {
            return;
        }

        m_visible[(int)bucket] = visible;
        Refilter();
        ShowChrome();
    }

    /// Shows only the lines holding `text`, ignoring case (the category is part of a line); empty
    /// shows them all. The search field calls it as the user types.
    public void SetSearch(string text)
    {
        if (m_search == text)
        {
            return;
        }

        m_search = text;
        Refilter();
        ShowChrome();
    }

    /// The selected lines, oldest first, one per line.
    public string SelectedText()
    {
        if (m_list == null)
        {
            return string.Empty;
        }

        StringBuilder text = new StringBuilder();
        for (int row = 0; row < m_shown.Count; row++)
        {
            if (!m_list.IsItemSelected(row))
            {
                continue;
            }

            if (text.Length > 0)
            {
                _ = text.Append('\n');
            }

            _ = text.Append(m_entries[m_shown[row]].Text);
        }

        return text.ToString();
    }

    /// The selected lines on the system clipboard; nothing selected copies nothing.
    public void CopySelection()
    {
        string text = SelectedText();
        EventDispatcher? dispatcher = m_content?.EventDispatcher;
        if ((text.Length == 0) || (dispatcher?.Clipboard == null))
        {
            return;
        }

        dispatcher.Clipboard.SetText(text);
        m_onCopied?.Invoke(m_list!.SelectionCount);
    }

    /// What the Beef's destructor did: what of the list calls back here goes first.
    public void Detach()
    {
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_list != null)
        {
            _ = m_list.RemoveEventListener(m_keyListener);
            _ = m_list.RemoveEventListener(m_menuListener);
            m_list.SetOnActivated(null);
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }
    }

    /// `text` as rich markup, each reference's part a link named by its index; empty when none has a
    /// part.
    private static string LinkMarkup(string text, List<LogReference> references)
    {
        bool any = false;
        foreach (LogReference reference in references)
        {
            any |= (reference.Length > 0)
                && ((reference.Start + reference.Length) <= text.Length);
        }

        if (!any)
        {
            return string.Empty;
        }

        StringBuilder markup = new StringBuilder();
        int at = 0;
        for (int i = 0; i < references.Count; i++)
        {
            LogReference reference = references[i];
            if ((reference.Length == 0) || (reference.Start < at)
                || ((reference.Start + reference.Length) > text.Length))
            {
                continue;
            }

            AppendPlain(text.AsSpan(at, reference.Start - at), markup);
            _ = markup.Append(CultureInfo.InvariantCulture, $"[u][link={i}]");
            AppendPlain(text.AsSpan(reference.Start, reference.Length), markup);
            _ = markup.Append("[/link][/u]");
            at = reference.Start + reference.Length;
        }

        AppendPlain(text.AsSpan(at), markup);
        return markup.ToString();
    }

    /// Text as markup: a '[' doubled, so it reads as itself.
    private static void AppendPlain(ReadOnlySpan<char> piece, StringBuilder outMarkup)
    {
        foreach (char c in piece)
        {
            if (c == '[')
            {
                _ = outMarkup.Append('[');
            }

            _ = outMarkup.Append(c);
        }
    }

    /// hh:mm:ss since the editor started.
    private static string TimeText(TimeSpan time)
    {
        long seconds = (long)time.TotalSeconds;
        return string.Create(CultureInfo.InvariantCulture,
            $"{seconds / 3600:D2}:{(seconds / 60) % 60:D2}:{seconds % 60:D2}");
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    /// Whether a line passes the level chips and the search.
    private bool Shows(Entry entry) =>
        m_visible[(int)LogBuckets.Of(entry.Level)]
            && ((m_search.Length == 0)
                || entry.Text.Contains(m_search, StringComparison.OrdinalIgnoreCase));

    private void Refilter()
    {
        m_shown.Clear();
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (Shows(m_entries[i]))
            {
                m_shown.Add(i);
            }
        }

        m_model.Reset();
    }

    /// At the bottom, or with nothing to scroll: a new line is followed.
    private bool IsAtBottom() =>
        (m_list == null)
        || (m_list.ScrollOffset.Y >= (m_list.ScrollRange.Y - FollowSlack));

    /// The chips' counts and states, the search's x, the empty line.
    private void ShowChrome()
    {
        string[] names = ["Debug", "Info", "Warnings", "Errors"];
        for (int i = 0; i < LogBuckets.Count; i++)
        {
            Button? chip = m_chips[i];
            if (chip == null)
            {
                continue;
            }

            int count = m_counts[i];
            if (count == 0)
            {
                chip.Text = names[i];
            }
            else if (count > 9999)
            {
                // The count stays exact; the chip's width does not grow.
                chip.Text = string.Create(CultureInfo.InvariantCulture, $"{names[i]} 9999+");
            }
            else
            {
                chip.Text = string.Create(CultureInfo.InvariantCulture,
                    $"{names[i]} {count}");
            }

            if (m_visible[i])
            {
                chip.AddClass("checked");
            }
            else
            {
                chip.RemoveClass("checked");
            }
        }

        Button? clearSearch = Find<Button>("console-clear-search");
        if (clearSearch != null)
        {
            // Keeps its place: the field does not jump.
            clearSearch.Visible = m_search.Length > 0;
        }

        Label? empty = Find<Label>("console-empty");
        if (empty != null)
        {
            empty.Displayed = m_shown.Count == 0;
            empty.Text = (m_entries.Count == 0) ? "No messages yet." : "No line matches.";
        }
    }

    /// A row: its time, then its text.
    private Panel MakeRow()
    {
        Panel row = new Panel();
        row.AddClass("log-row");
        Label time = new Label();
        time.AddClass("log-time");
        time.AddClass("mono");
        row.AddChild(time);
        Label text = new Label();
        text.AddClass("log-text");

        // A click on a reference's link follows it; the row is found by the entry it shows.
        _ = text.AddEventListener(EventType.Link, e =>
        {
            LinkEvent link = (LinkEvent)e;
            e.Handled = true;
            if (!int.TryParse(link.Link, CultureInfo.InvariantCulture, out int index))
            {
                return;
            }

            foreach ((Label label, ulong entry) in m_bound)
            {
                if (label != text)
                {
                    continue;
                }

                for (int shownRow = 0; shownRow < m_shown.Count; shownRow++)
                {
                    if (m_entries[m_shown[shownRow]].Id == entry)
                    {
                        _ = FollowReference(shownRow, index, false);
                    }
                }
            }
        });

        row.AddChild(text);
        return row;
    }

    private void BindRow(Node node, ModelIndex index)
    {
        if ((node is not UIWidget row) || (index.Row < 0) || (index.Row >= m_shown.Count)
            || (row.ChildCount < 2))
        {
            return;
        }

        Entry entry = m_entries[m_shown[index.Row]];
        if (row.GetChildAt(0) is Label time)
        {
            time.Text = TimeText(entry.Time);
        }

        if (row.GetChildAt(1) is Label text)
        {
            text.Rich = entry.Markup.Length > 0;
            text.Text = (entry.Markup.Length == 0) ? entry.Text : entry.Markup;
            bool known = false;
            for (int i = 0; i < m_bound.Count; i++)
            {
                if (m_bound[i].Label == text)
                {
                    m_bound[i] = (text, entry.Id);
                    known = true;
                }
            }

            if (!known)
            {
                m_bound.Add((text, entry.Id));
            }
        }

        // Its level's colour, the sheet's: info lines in the text colour.
        row.RemoveClass("debug");
        row.RemoveClass("warning");
        row.RemoveClass("error");
        if (LogBuckets.Of(entry.Level) == LogBucket.Debug)
        {
            row.AddClass("debug");
        }
        else if (entry.Level == LogLevel.Warning)
        {
            row.AddClass("warning");
        }
        else if (LogBuckets.Of(entry.Level) == LogBucket.Error)
        {
            row.AddClass("error");
        }
    }

    private void ShowMenu(Float2 at)
    {
        if (m_list == null)
        {
            return;
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        MenuItem copy = m_menu.AddItem("Copy", CopySelection);
        copy.Shortcut = "Ctrl+C";
        copy.Enabled = m_list.SelectionCount > 0;
        _ = m_menu.AddItem("Select All", m_list.SelectAll);
        m_menu.AddSeparator();
        _ = m_menu.AddItem("Clear", Clear);

        // `at` is a pointer's, in world space.
        m_menu.Open(m_list, m_list.RootNode.ConvertToNodeSpace(at));
    }

    private sealed class Entry
    {
        public LogLevel Level = LogLevel.Information;

        /// "[Category] message", or the message alone without a category.
        public string Text = string.Empty;

        public TimeSpan Time;

        /// Its own while lines come and go around it: the list's id for its row.
        public ulong Id;

        /// Text with its references as links; empty when none has a part.
        public string Markup = string.Empty;

        /// Those that can be followed, their parts in Text.
        public List<LogReference> References { get; } = [];
    }

    /// The shown lines as the list's model: a row's id its entry's, so a selection follows it.
    private sealed class LineModel : IModel
    {
        private readonly LogView m_view;

        public LineModel(LogView view) => m_view = view;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_view.m_shown.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            ((role != ModelRole.Display) || (index.Row < 0)
                || (index.Row >= m_view.m_shown.Count))
                ? default
                : new Variant(m_view.m_entries[m_view.m_shown[index.Row]].Text);

        public override ulong IdOf(ModelIndex index) =>
            ((index.Row < 0) || (index.Row >= m_view.m_shown.Count))
                ? NoItem
                : m_view.m_entries[m_view.m_shown[index.Row]].Id;

        /// The shown lines are in entry order and the ids rise with it: a binary search, so a large
        /// selection pruned after a trim or a filter does not walk every row per id.
        public override ModelIndex IndexOfId(ulong id)
        {
            int low = 0;
            int high = m_view.m_shown.Count - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                ulong at = m_view.m_entries[m_view.m_shown[mid]].Id;
                if (at == id)
                {
                    return Index(mid);
                }

                if (at < id)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return new ModelIndex();
        }

        public void Inserted(int row) => NotifyRowsInserted(new ModelIndex(), row, 1);

        public void Reset() => NotifyReset();
    }
}
