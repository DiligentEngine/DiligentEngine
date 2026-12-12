using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// The picker: one for paths, groups and components (an asset slot's is the asset picker,
// AssetPickerWindow), as the kit draws it (Data/Editor/Picker.xml). A search over the rows, which
// sit under their sections in the order the owner gives them, favourites first in a section of their
// own; a row shows its glyph (its category's tint), its name, what it is, a star when a favourite,
// and a check on the current value. The current value is lit when it opens; Up and Down move the
// light past the section headings while the search keeps the keys, and Enter, a double click or
// Enter on the list picks. The foot says so ("Esc keeps" the current value), and a close at the
// search's end keeps it too: no button sets nothing, so a pick never clears a value by a slip. With
// nothing to pick it says what is missing and offers the owner's next step; with nothing matching,
// it says so and offers to clear the search. A tree request (the groups') indents its rows by level
// in its order, and a search keeps the rows above each match, dimmed, so a match reads where it is.
// It opens as a modal popup in the window's middle.

/// One thing a picker offers.
public sealed class PickerItem
{
    /// What a pick answers (a guid's text, a path); unique in a request.
    public string Key = string.Empty;

    public string Name = string.Empty;

    /// What it is, dim after the name (a type, a folder): a few words.
    public string Detail = string.Empty;

    /// A sentence about it, the foot's while its row is lit (a component's).
    public string Description = string.Empty;

    /// The heading it is listed under.
    public string Section = string.Empty;

    /// Its icon's source.
    public string Glyph = string.Empty;

    /// The class tinting it (a category's).
    public string GlyphClass = string.Empty;

    public bool Favourite;

    /// Its level in a tree request, under the item before it one level up.
    public uint Depth;
}

/// What a picker is opened with.
public sealed class PickerRequest
{
    /// The search's ("Search materials").
    public string Placeholder = string.Empty;

    /// The current value's key: checked, and lit when it opens.
    public string Current = string.Empty;

    /// The items a tree (by Depth, in their order): a search keeps where each match is.
    public bool Tree;

    /// With nothing to pick ("No materials yet").
    public string EmptyTitle = string.Empty;

    public string EmptyText = string.Empty;

    /// The next step it offers then ("Import..."), run after it closes.
    public string EmptyVerb = string.Empty;

    /// In their order; each section where its first item is.
    public List<PickerItem> Items { get; } = [];

    public System.Action? OnEmptyVerb { get; set; }

    public System.Action<string>? OnPicked { get; set; }

    /// Adds what can be done where the picker was right-clicked to `menu`: on the item `key`, or in
    /// the space under the items (`key` empty). An empty menu is not shown; null: no menu.
    public System.Action<Menu, string>? OnContextMenu { get; set; }

    /// An item at the end; it is the request's.
    public PickerItem Add(string key, string name, string section = "", string detail = "")
    {
        PickerItem item = new PickerItem
        {
            Key = key,
            Name = name,
            Section = section,
            Detail = detail,
        };
        Items.Add(item);
        return item;
    }
}

/// One row: an item's glyph, name, detail, favourite star and current check.
[GuiReflect]
public partial class PickerRow : UIWidget
{
    /// A level's indent, in pixels.
    private const uint Indentation = 16;

    // Owned by the tree: the row holds its parts and never lets one go.
    private readonly Panel m_indent;
    private readonly GUI.Image m_glyph;
    private readonly Label m_name;
    private readonly Label m_detail;
    private readonly GUI.Image m_star;
    private readonly GUI.Image m_check;

    private uint m_indentLevels;

    /// The category class on the glyph now, taken off when the glyph changes.
    private string m_glyphClass = string.Empty;

    public PickerRow()
    {
        AddClass("asset-row");
        m_indent = Part<Panel>("picker-indent");
        m_glyph = Part<GUI.Image>("row-icon");
        m_name = Part<Label>("row-name");
        m_detail = Part<Label>("row-kind");
        m_star = Part<GUI.Image>("badge-icon");
        m_star.AddClass("star");
        m_star.Source = "Editor/Icons/star.svg";
        m_star.Tooltip = "Favourite";
        m_check = Part<GUI.Image>("row-trail");
        m_check.Source = "Editor/Icons/check.svg";
        m_check.Tooltip = "The current value";
    }

    public string ShownName => m_name.Text;

    public string ShownDetail => m_detail.Text;

    public string ShownGlyph => m_glyph.Source;

    public bool ShowsCheck => m_check.Displayed;

    public bool ShowsStar => m_star.Displayed;

    /// How deep it is indented, in levels.
    public uint Indent => m_indentLevels;

    /// Whether it is shown only as where a match is.
    public bool IsContext => HasClass("context");

    /// `context`: a tree's item shown only as where a match is, dimmed.
    public void Show(PickerItem item, bool current, bool context = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        m_indentLevels = item.Depth;
        m_indent.Displayed = item.Depth > 0;
        if (item.Depth > 0)
        {
            m_indent.SetInlineStyle("width",
                string.Create(CultureInfo.InvariantCulture, $"{item.Depth * Indentation}px"));
        }

        if (context)
        {
            AddClass("context");
        }
        else
        {
            RemoveClass("context");
        }

        if (m_glyphClass.Length > 0)
        {
            m_glyph.RemoveClass(m_glyphClass);
        }

        m_glyphClass = item.GlyphClass;
        if (m_glyphClass.Length > 0)
        {
            m_glyph.AddClass(m_glyphClass);
        }

        m_glyph.Source = item.Glyph;
        m_glyph.Displayed = item.Glyph.Length > 0;
        m_name.Text = item.Name;
        m_detail.Text = item.Detail;
        m_star.Displayed = item.Favourite;
        m_check.Displayed = current;
    }

    /// A part of class `cls`, the row's.
    private T Part<T>(string cls)
        where T : UIWidget, new()
    {
        T part = new T();
        part.AddClass(cls);
        part.HitTestVisible = false;
        AddChild(part);
        return part;
    }
}

[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "The GUI tree owns the windows, menus and grids this holds: the Beef kept a " +
        "reference beside the tree's own, and what this type does as it goes is close them, " +
        "which its own teardown already does.")]
public sealed class Picker
{
    /// Its frame's markup, under the data root.
    public const string MarkupPath = "Editor/Picker.xml";

    /// The favourites' section, listed first.
    public const string Favourites = "Favourites";

    private const float RowEstimate = 26.0f;

    /// A heading's id has it; an item's never does.
    private const ulong HeaderBit = 1UL << 63;

    private readonly Node? m_content;
    private readonly RowModel m_model;
    private readonly List<Row> m_rows = [];

    /// The sections in the order each first came.
    private readonly List<string> m_sections = [];

    // The frame's: the tree holds them.
    private readonly TextField? m_search;
    private readonly ListView? m_list;
    private readonly UIWidget? m_state;
    private readonly Label? m_hint;

    /// What the keys do, the foot's when the lit item says nothing.
    private string m_keysHint = string.Empty;

    /// The root it opened over, held weakly: a window closing destroys its root before the pickers
    /// of the editor go, and one that is gone reads as closed, so nothing reaches it.
    private Element<SceneRoot>? m_root;

    /// What it was opened with last; an empty one before.
    private PickerRequest m_request = new PickerRequest();

    /// A right-click's menu (the request's OnContextMenu), while it is the last one.
    private Menu? m_menu;

    private readonly uint m_listMenuListener;

    /// The picker in `content` (the markup's: `picker-search`, `picker-list`, `picker-state` and its
    /// parts, `picker-hint`, `picker-close`, by id). Null makes a picker that never opens.
    public Picker(Node? content)
    {
        m_content = content;
        m_model = new RowModel(this);
        if (m_content == null)
        {
            return;
        }

        m_search = Find<TextField>("picker-search");
        m_list = Find<ListView>("picker-list");
        m_state = Find<UIWidget>("picker-state");
        m_hint = Find<Label>("picker-hint");
        m_search?.SetOnTextChanging(text => Filter(new string(text)));
        if (m_list != null)
        {
            RowFactory rows = new RowFactory
            {
                TypeOf = index => IsHeader(index.Row) ? 1u : 0u,
                Create = MakeRow,
                Bind = (row, index) => BindRow(row, index.Row),
            };
            m_list.SetRowFactory(rows);
            m_list.EstimatedRowHeight = RowEstimate;
            m_list.Model = m_model;
            m_list.SetOnActivated(index => PickRow(index.Row));
            m_list.SetOnSelectionChanged(index => ShowHint());

            // A right-click's menu, from the request: on an item, or in the space under them.
            m_listMenuListener = m_list.AddEventListener(EventType.ContextMenu, e =>
            {
                if (m_request.OnContextMenu == null)
                {
                    return;
                }

                Float2 at = ((MouseEvent)e).Position;
                int row = m_list.ItemAt(at);
                OpenMenu(IsItemRow(row) ? m_request.Items[m_rows[row].Item].Key : string.Empty,
                    at);
                e.Handled = true;
            });
        }

        CloseButton?.SetOnClick(Close);
        StateVerbButton?.SetOnClick(StateVerb);

        // Up, Down and Enter before the search takes them.
        _ = m_content.AddEventListener(EventType.KeyDown, e =>
        {
            KeyEvent key = (KeyEvent)e;
            KeyCode code = (KeyCode)key.KeyCode;
            if (key.Modifiers != 0)
            {
                return;
            }

            if ((code == KeyCode.Down) || (code == KeyCode.Up))
            {
                Step((code == KeyCode.Down) ? 1 : -1);
                e.Handled = true;
            }
            else if ((code == KeyCode.Return) || (code == KeyCode.KeypadEnter))
            {
                PickLit();
                e.Handled = true;
            }
        }, true);
    }

    public bool IsOpen
    {
        get
        {
            SceneRoot? root = Root;
            return (root != null) && (m_content != null) && (root.EventDispatcher != null)
                && root.EventDispatcher.IsPopupOpen(m_content);
        }
    }

    /// The rows shown, headings included.
    public int RowCount => m_rows.Count;

    /// The menu a right-click opened, while it is the last one (tests).
    public Menu? ContextMenu => m_menu;

    public string Hint => (m_hint != null) ? m_hint.Text : string.Empty;

    public Label? HintLabel => m_hint;

    /// Whether it shows its state (nothing to pick, nothing matching) instead of rows.
    public bool ShowsState => (m_state != null) && m_state.Displayed;

    /// What the state says.
    public string StateTitle => Find<Label>("picker-state-title")?.Text ?? string.Empty;

    public string StateText => Find<Label>("picker-state-text")?.Text ?? string.Empty;

    /// The state's icon's source.
    public string StateIcon => Find<GUI.Image>("picker-state-icon")?.Source ?? string.Empty;

    /// The frame's: the tree holds them.
    public ListView? List => m_list;

    public TextField? Search => m_search;

    public Button? CloseButton => Find<Button>("picker-close");

    public Button? StateVerbButton => Find<Button>("picker-state-verb");

    /// Its frame.
    public Node? Content => m_content;

    /// The lit item's key (Enter's); empty with none.
    public string LitKey
    {
        get
        {
            int row = (m_list != null) ? m_list.SelectedItem : -1;
            return IsItemRow(row) ? m_request.Items[m_rows[row].Item].Key : string.Empty;
        }
    }

    private SceneRoot? Root => m_root?.Get();

    /// Opens it over `root` for `request`, in the window's middle whatever asked (every picker the
    /// same: the user, 2026-10-25); the search empty and focused, the current value lit. False with
    /// no frame, a root in no GUI, or one open already.
    public bool Open(SceneRoot root, PickerRequest request)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(request);
        EventDispatcher? dispatcher = root.EventDispatcher;
        if ((m_content == null) || (dispatcher == null) || IsOpen)
        {
            return false;
        }

        m_root = new Element<SceneRoot>(root);
        m_rows.Clear();
        m_sections.Clear();
        m_request = request;
        if (m_search != null)
        {
            m_search.Placeholder = m_request.Placeholder;
            m_search.Text = string.Empty;
        }

        Filter(string.Empty);
        PopupOptions options = new PopupOptions
        {
            // Escape and a press outside close it, keeping the current value.
            Kind = PopupKind.Auto,
            Modal = true,
            TakesFocus = true,
            FitContent = true,
            Centered = true,
        };
        dispatcher.OpenPopup(root, m_content, options);
        if (m_search != null)
        {
            dispatcher.FocusNode = m_search;
        }

        return true;
    }

    public void Close()
    {
        if (IsOpen)
        {
            _ = Root!.EventDispatcher!.ClosePopup(m_content!);
        }
    }

    /// Filters for `text`, as typing it in the search does.
    public void SetQuery(string text)
    {
        if (m_search != null)
        {
            m_search.Text = text;
        }

        Filter(text);
    }

    public bool IsHeader(int row) =>
        (row >= 0) && (row < m_rows.Count) && m_rows[row].Header;

    /// What a shown row says: a heading's section, an item's name; empty past the end.
    public string RowText(int row)
    {
        if ((row < 0) || (row >= m_rows.Count))
        {
            return string.Empty;
        }

        Row r = m_rows[row];
        return r.Header ? r.Section : m_request.Items[r.Item].Name;
    }

    /// A tree's row: how deep it is.
    public uint RowDepth(int row) =>
        IsItemRow(row) ? m_request.Items[m_rows[row].Item].Depth : 0;

    /// Whether the row is shown only as where a match is.
    public bool IsContext(int row) => IsItemRow(row) && m_rows[row].Context;

    /// Moves the light `by` items, past the headings; it stays at the ends.
    public void Step(int by)
    {
        if ((m_list == null) || (m_rows.Count == 0))
        {
            return;
        }

        int row = m_list.SelectedItem;
        if (row < 0)
        {
            Light(FirstItemFrom(0, 1));
            return;
        }

        int step = (by < 0) ? -1 : 1;
        for (int left = (by < 0) ? -by : by; left > 0; left--)
        {
            int next = FirstItemFrom(row + step, step);
            if (next < 0)
            {
                break;
            }

            row = next;
        }

        Light(row);
    }

    /// Shows the items `items` holds in place of the request's, while it stays open (one was just
    /// made), the search cleared and the item `lit` lit. TAKES the items out of `items`.
    public void Refill(List<PickerItem> items, string lit)
    {
        ArgumentNullException.ThrowIfNull(items);
        m_rows.Clear();
        m_sections.Clear();
        m_request.Items.Clear();
        m_request.Items.AddRange(items);
        items.Clear();
        SetQuery(string.Empty);
        for (int row = 0; row < m_rows.Count; row++)
        {
            if (IsItemRow(row) && (m_request.Items[m_rows[row].Item].Key == lit))
            {
                Light(row);
                break;
            }
        }
    }

    /// Opens the right-click menu as a right-click on the item `key` (empty: the space under the
    /// items) does, for tests and a keyboard's menu key.
    public void OpenContextMenu(string key) => OpenMenu(key, new Float2(0.0f, 0.0f));

    /// Picks the lit item; with none lit, nothing.
    public void PickLit() => PickRow((m_list != null) ? m_list.SelectedItem : -1);

    /// What of the list calls back here goes first: the content may outlive this.
    public void Detach()
    {
        Close();
        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        if (m_list != null)
        {
            _ = m_list.RemoveEventListener(m_listMenuListener);
            m_list.Model = null;
            m_list.SetRowFactory(null);
        }
    }

    /// The request's menu for `key` at `at` (world space, a pointer's); an empty one is not shown.
    private void OpenMenu(string key, Float2 at)
    {
        if ((m_request.OnContextMenu == null) || (m_list == null))
        {
            return;
        }

        if ((m_menu != null) && m_menu.IsOpen)
        {
            m_menu.Close();
        }

        m_menu = new Menu();
        m_request.OnContextMenu(m_menu, key);
        if (m_menu.ItemCount > 0)
        {
            // A menu opens in the root's space.
            m_menu.Open(m_list, m_list.RootNode.ConvertToNodeSpace(at));
        }
    }

    private bool IsItemRow(int row) =>
        (row >= 0) && (row < m_rows.Count) && !m_rows[row].Header;

    /// The first item row from `row` on in `step`'s direction; -1 when there is none.
    private int FirstItemFrom(int row, int step)
    {
        for (int at = row; (at >= 0) && (at < m_rows.Count); at += step)
        {
            if (!m_rows[at].Header)
            {
                return at;
            }
        }

        return -1;
    }

    private void Light(int row)
    {
        if ((m_list != null) && IsItemRow(row))
        {
            m_list.SelectedItem = row;

            // Lit from code: the list's own callback does not hear it.
            ShowHint();
        }
    }

    /// The rows for `query` (case folded; a name that starts with it before one that holds it, or
    /// whose detail does), favourites first, then each section in the order it first came.
    private void Filter(string query)
    {
        m_rows.Clear();
        if (m_request.Tree)
        {
            FilterTree(query);
            return;
        }

        AddSection(Favourites, true, query);
        m_sections.Clear();
        foreach (PickerItem item in m_request.Items)
        {
            if (!m_sections.Contains(item.Section))
            {
                m_sections.Add(item.Section);
            }
        }

        foreach (string section in m_sections)
        {
            AddSection(section, false, query);
        }

        Shown(query);
    }

    /// A tree's rows for `query`: its items in their order, those matching by name and the groups
    /// above each, so a match reads where it is (two of one name under different parents apart). No
    /// sections, no favourites: the tree is the order.
    private void FilterTree(string query)
    {
        int count = m_request.Items.Count;
        bool[] shown = new bool[count];
        bool[] matched = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (!Contains(m_request.Items[i].Name, query))
            {
                continue;
            }

            matched[i] = true;
            shown[i] = true;
            uint depth = m_request.Items[i].Depth;
            for (int up = i - 1; (up >= 0) && (depth > 0); up--)
            {
                if (m_request.Items[up].Depth < depth)
                {
                    shown[up] = true;
                    depth = m_request.Items[up].Depth;
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (shown[i])
            {
                m_rows.Add(new Row(false, i, string.Empty,
                    (query.Length > 0) && !matched[i]));
            }
        }

        Shown(query);
    }

    /// After filtering: the list told, the state shown, the current value lit, else the first match.
    private void Shown(string query)
    {
        m_model.Reset();
        ShowState(query);
        int lit = -1;
        for (int row = 0; (row < m_rows.Count) && (lit < 0); row++)
        {
            if (!m_rows[row].Header && !m_rows[row].Context
                && IsCurrent(m_request.Items[m_rows[row].Item]))
            {
                lit = row;
            }
        }

        m_list?.ClearSelection();
        for (int row = 0; (row < m_rows.Count) && (lit < 0); row++)
        {
            if (!m_rows[row].Header && !m_rows[row].Context)
            {
                lit = row;
            }
        }

        Light(lit);
    }

    /// A section's matching items under its heading (none: no heading, nor one for the unnamed
    /// section), those whose name starts with `query` first.
    private void AddSection(string section, bool favourites, string query)
    {
        bool headed = false;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < m_request.Items.Count; i++)
            {
                PickerItem item = m_request.Items[i];
                bool member = favourites ? item.Favourite : (item.Section == section);
                if (!member || !Matches(item, query) || (Starts(item, query) != (pass == 0)))
                {
                    continue;
                }

                if (!headed && (section.Length > 0))
                {
                    m_rows.Add(new Row(true, 0, section));
                }

                headed = true;
                m_rows.Add(new Row(false, i, section));
            }
        }
    }

    private static bool Contains(string text, string part) =>
        text.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(PickerItem item, string query) =>
        Contains(item.Name, query) || Contains(item.Detail, query);

    private static bool Starts(PickerItem item, string query) =>
        (query.Length == 0) || item.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase);

    private bool IsCurrent(PickerItem item) =>
        (m_request.Current.Length > 0) && (item.Key == m_request.Current);

    private void ShowState(string query)
    {
        bool none = m_request.Items.Count == 0;
        bool unmatched = !none && (m_rows.Count == 0);
        if (m_list != null)
        {
            m_list.Displayed = !none && !unmatched;
        }

        if (m_state != null)
        {
            m_state.Displayed = none || unmatched;
        }

        GUI.Image? icon = Find<GUI.Image>("picker-state-icon");
        if (icon != null)
        {
            icon.Source = unmatched
                ? "Editor/Icons/search.svg"
                : "Editor/Icons/folder-open.svg";
        }

        Label? title = Find<Label>("picker-state-title");
        if (title != null)
        {
            title.Text = unmatched
                ? string.Create(CultureInfo.InvariantCulture, $"Nothing matches {query}")
                : m_request.EmptyTitle;
        }

        Label? text = Find<Label>("picker-state-text");
        if (text != null)
        {
            text.Text = m_request.EmptyText;
            text.Displayed = none && (m_request.EmptyText.Length > 0);
        }

        Button? verb = StateVerbButton;
        if (verb != null)
        {
            verb.Text = unmatched ? "Clear the search" : m_request.EmptyVerb;
            verb.Displayed = unmatched || (none && (m_request.OnEmptyVerb != null)
                && (m_request.EmptyVerb.Length > 0));
        }

        if (m_hint != null)
        {
            string current = string.Empty;
            foreach (PickerItem item in m_request.Items)
            {
                if (IsCurrent(item))
                {
                    current = item.Name;
                }
            }

            m_keysHint = (current.Length == 0)
                ? "Enter picks, Esc closes"
                : string.Create(CultureInfo.InvariantCulture,
                    $"Enter picks, Esc keeps {current}");
            ShowHint();
        }
    }

    // The foot: the lit item's description where it has one (read as the arrows move), else what
    // the keys do.
    private void ShowHint()
    {
        if (m_hint == null)
        {
            return;
        }

        int lit = (m_list != null) ? m_list.SelectedItem : -1;
        string description = IsItemRow(lit)
            ? m_request.Items[m_rows[lit].Item].Description
            : string.Empty;
        if (description.Length > 0)
        {
            m_hint.Text = description;
            m_hint.AddClass("described");
        }
        else
        {
            m_hint.Text = m_keysHint;
            m_hint.RemoveClass("described");
        }
    }

    /// No match: the search cleared. Nothing to pick: the owner's next step, after it closes.
    private void StateVerb()
    {
        if (m_request.Items.Count > 0)
        {
            SetQuery(string.Empty);
            if ((m_search != null) && (m_search.EventDispatcher != null))
            {
                m_search.EventDispatcher.FocusNode = m_search;
            }

            return;
        }

        System.Action? verb = m_request.OnEmptyVerb;
        m_request.OnEmptyVerb = null;
        Close();
        verb?.Invoke();
    }

    private void PickRow(int row)
    {
        if (IsItemRow(row))
        {
            Pick(m_request.Items[m_rows[row].Item].Key);
        }
    }

    /// It closes first: what is picked may open something of its own (this picker again).
    private void Pick(string key)
    {
        System.Action<string>? picked = m_request.OnPicked;
        m_request.OnPicked = null;
        Close();
        picked?.Invoke(key);
    }

    /// A row's content: a heading's label, or an item's row.
    private Node MakeRow(uint type)
    {
        if (type == 1)
        {
            Label heading = new Label();
            heading.AddClass("picker-group");
            return heading;
        }

        return new PickerRow();
    }

    private void BindRow(Node node, int row)
    {
        if ((row < 0) || (row >= m_rows.Count))
        {
            return;
        }

        Row r = m_rows[row];
        if (r.Header)
        {
            if (node is Label heading)
            {
                heading.Text = r.Section;
            }
        }
        else if (node is PickerRow shown)
        {
            PickerItem item = m_request.Items[r.Item];
            shown.Show(item, IsCurrent(item), r.Context);
        }
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    private readonly struct Row
    {
        public Row(bool header, int item, string section, bool context = false)
        {
            Header = header;
            Item = item;
            Section = section;
            Context = context;
        }

        public bool Header { get; }

        /// An item's, in the request.
        public int Item { get; }

        /// Its section (a heading's text).
        public string Section { get; }

        /// A tree's item shown only as where a match is.
        public bool Context { get; }
    }

    /// The shown rows as the list's model: a heading cannot be selected; an id follows the row.
    private sealed class RowModel : IModel
    {
        private readonly Picker m_picker;

        public RowModel(Picker picker) => m_picker = picker;

        public override int RowCount(ModelIndex parent) =>
            parent.IsValid ? 0 : m_picker.m_rows.Count;

        public override int ColumnCount() => 1;

        public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display) =>
            (role != ModelRole.Display)
                ? default
                : new Variant(m_picker.RowText(index.Row));

        public override bool IsSelectable(ModelIndex index) => m_picker.IsItemRow(index.Row);

        public override ulong IdOf(ModelIndex index)
        {
            if ((index.Row < 0) || (index.Row >= m_picker.m_rows.Count))
            {
                return NoItem;
            }

            Row row = m_picker.m_rows[index.Row];
            ulong section = (ulong)(uint)row.Section.GetHashCode(StringComparison.Ordinal);
            if (row.Header)
            {
                return section | HeaderBit;
            }

            ulong key = (ulong)(uint)m_picker.m_request.Items[row.Item].Key
                .GetHashCode(StringComparison.Ordinal);
            return ((section * 31) ^ key) & ~HeaderBit;
        }

        public void Reset() => NotifyReset();
    }
}
