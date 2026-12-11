using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The property grid: a source's properties as rows, a label beside an editor, on the core's item
// view, so only the rows in view exist and each kind of row has a pool (a category's header, a
// group's, one per editor). What the grid keeps is outside the rows: the properties read once into
// a tree when the source says they changed, which paths are folded (categories start open, groups
// closed), the search, and one label split for every row, dragged at any row's boundary. A search
// keeps what matches by its shown name or its path, with what holds it, opened while it searches;
// the folding is left as it was. The wheel scrolls the grid and never changes a value. An edit is
// the source's gesture; while it goes, its row is not rebound from the values it previews.
//
// WHERE THE BEEF NEEDED A SHIM: its PropertyGridDetail.ReadValue reached the free
// ReadPropertyValue past the grid's own member of that name. Here the free function is
// Toolkit.ReadPropertyValue, which no member hides, so the shim is gone.

[GuiReflect(true)]
public partial class PropertyGrid : ItemView, IPropertySourceClient, IPropertyEditHost
{
    public const uint CategoryRow = 0x80000000;
    public const uint GroupRow = 0x80000001;

    private readonly PropertyGridDetail.PropertyRowModel m_rows = new();
    private readonly PropertyEditorRegistry m_editors = new();
    private readonly List<PropertyNode> m_nodes = [];
    private readonly List<int> m_top = [];

    // Paths folded unlike their default.
    private readonly List<string> m_toggled = [];

    // Not owned: it outlives the grid or is set to null first.
    private IPropertySource? m_source;
    private uint m_editorGeneration;
    private string m_filter = string.Empty;
    private string m_editPath = string.Empty;
    private Menu? m_menu;
    private System.Action<string>? m_onMessage;
    private System.Action<Menu, PropertyRow>? m_onRowMenu;

    // A grip's drag: the list, the element's index, where it would go, and the line's row.
    private string m_reorderList = string.Empty;
    private int m_reorderFrom = -1;
    private int m_reorderTo = -1;
    private int m_reorderLine = -1;
    private bool m_reorderAfter;
    private float m_labelRatio = 0.4f;
    private float m_indentWidth = 12.0f;
    private float m_arrowSize = 16.0f;

    public PropertyGrid()
    {
        Tag = "propertygrid";

        // Rows are measured, so a multi-line editor (a grid of values) gets its height and a row
        // takes its sheet's min-height (the density's); one line is the estimate until then.
        RowHeight = 0.0f;
        EstimatedRowHeight = PropertyRowContent.Line;
        Toolkit.RegisterDefaultPropertyEditors(m_editors);
        m_editorGeneration = m_editors.Generation;
        SetRowFactory(MakeFactory());
        Model = m_rows;
    }

    /// The source it shows (not owned; it outlives the grid or is set to null first).
    public IPropertySource? Source
    {
        get => m_source;
        set
        {
            if (m_source == value)
            {
                return;
            }

            if (m_source != null)
            {
                EndOpenEdit();
                if (m_source.Client == this)
                {
                    m_source.Client = null;
                }
            }

            m_source = value;
            if (m_source != null)
            {
                m_source.Client = this;
            }

            ReadProperties();
        }
    }

    /// The editors it chooses from: an application registers its own here, then Refresh.
    public PropertyEditorRegistry Editors => m_editors;

    /// Shows only what matches `filter` by its shown name or its path (letters in either case
    /// alike), with what holds it; empty shows everything.
    public string Filter
    {
        get => m_filter;
        set
        {
            string filter = value ?? string.Empty;
            if (string.Equals(m_filter, filter, StringComparison.Ordinal))
            {
                return;
            }

            m_filter = filter;
            Fold();
        }
    }

    /// The labels' share of a row's width (`label-ratio`), kept between 0.1 and 0.9.
    [GuiProperty("label-ratio")]
    public float LabelRatio
    {
        get => m_labelRatio;
        set
        {
            float ratio = CoreMath.Clamp(value, 0.1f, 0.9f);
            if (ratio == m_labelRatio)
            {
                return;
            }

            m_labelRatio = ratio;
            ForEachRow(row => row.Content?.RequestLayout());
            Invalidate();
        }
    }

    /// A nested property's indent per level (`indent-width`).
    [GuiProperty("indent-width")]
    public float IndentWidth
    {
        get => m_indentWidth;
        set
        {
            m_indentWidth = CoreMath.Max(0.0f, value);
            ItemsChanged();
        }
    }

    /// The column a row keeps for a group's arrow (`arrow-size`), the arrow drawn to fit it.
    [GuiProperty("arrow-size")]
    public float ArrowSize
    {
        get => m_arrowSize;
        set
        {
            m_arrowSize = CoreMath.Max(0.0f, value);
            ItemsChanged();
        }
    }

    /// The place the element would go now (its index after the move), or -1.
    public int ReorderTarget => m_reorderTo;

    /// The row's menu, while it is open.
    public Menu? RowMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    public int RowCount => m_rows.Rows.Count;

    /// The path an edit is open on (empty: none).
    public string EditPath => m_editPath;

    /// The parts it draws: a sheet reaches only the parts named here.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        base.CollectStyleParts(outParts);
        outParts.Add("drop-indicator");
    }

    /// Reads the properties again (an editor registered, a source's change it did not say).
    public void Refresh()
    {
        if (m_editorGeneration != m_editors.Generation)
        {
            m_editorGeneration = m_editors.Generation;

            // The pools start again.
            SetRowFactory(MakeFactory());
        }

        ReadProperties();
    }

    /// Whether `path` (a group's, or a category's `#Name`) is open: categories start open, groups
    /// closed.
    public bool IsOpen(ReadOnlySpan<char> path)
    {
        bool byDefault = (path.Length != 0) && (path[0] == '#');
        return byDefault != (ToggledAt(path) >= 0);
    }

    public void SetOpen(ReadOnlySpan<char> path, bool open)
    {
        if (IsOpen(path) == open)
        {
            return;
        }

        int at = ToggledAt(path);
        if (at >= 0)
        {
            m_toggled.RemoveAt(at);
        }
        else
        {
            m_toggled.Add(new string(path));
        }

        Fold();
    }

    public void ToggleOpen(ReadOnlySpan<char> path) => SetOpen(path, !IsOpen(path));

    /// Changes the list `path` through the source (an open edit ends first); an insert opens it.
    public bool EditPropertyList(ReadOnlySpan<char> path, ListEdit edit)
    {
        if (m_source == null)
        {
            return false;
        }

        EndOpenEdit();
        string list = new string(path);
        if (!m_source.EditList(list, edit))
        {
            return false;
        }

        if (edit.Kind == ListEdit.ListOp.Insert)
        {
            SetOpen(list, true);
        }

        return true;
    }

    /// What the application adds to a row's menu, after the grid's own items: a header's menu is
    /// the application's alone (a component's verbs on its section), and shows only when it adds
    /// something. `row` is the row the menu is for (a header's path is `#` and its name), a copy
    /// alive for the call only.
    public void SetOnRowMenu(System.Action<Menu, PropertyRow>? extend) => m_onRowMenu = extend;

    public PropertyRow? GetRow(int item) =>
        ((item >= 0) && (item < m_rows.Rows.Count)) ? m_rows.Rows[item] : null;

    /// The row of `path` shown now, or -1.
    public int FindRow(ReadOnlySpan<char> path)
    {
        for (int i = 0; i < m_rows.Rows.Count; i++)
        {
            if (path.Equals(m_rows.Rows[i].Path, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// The editor showing `path` now (its row realised), or null.
    public PropertyEditor? FindEditor(ReadOnlySpan<char> path) => FindRowContent(path)?.Editor;

    /// The row showing `path` (null when it is not in view).
    public PropertyRowContent? FindRowContent(ReadOnlySpan<char> path)
    {
        int item = FindRow(path);
        ItemRow? row = (item >= 0) ? RowForItem(item) : null;
        return row?.Content as PropertyRowContent;
    }

    /// Whether `path`'s row shows: an object differs from its default there, or under there.
    public bool IsRowChanged(ReadOnlySpan<char> path)
    {
        PropertyRow? row = GetRow(FindRow(path));
        return (row != null) && (row.Node >= 0) && (row.Node < m_nodes.Count)
            && IsChanged(row.Node);
    }

    /// Puts each object's default back at `path` and under it, through the source.
    public bool RevertProperty(ReadOnlySpan<char> path)
    {
        if (m_source == null)
        {
            return false;
        }

        EndOpenEdit();
        return m_source.Revert(new string(path));
    }

    /// Copies `path` (and what is under it) to the clipboard through the source; false when the
    /// source cannot.
    public bool CopyProperty(ReadOnlySpan<char> path)
    {
        EventDispatcher? dispatcher = EventDispatcher;
        IClipboard? clipboard = dispatcher?.Clipboard;
        if ((m_source == null) || (clipboard == null))
        {
            return false;
        }

        string text = m_source.CopyValue(path);
        if (text.Length == 0)
        {
            return false;
        }

        clipboard.SetText(text);
        return true;
    }

    /// Pastes the clipboard's text into `path` through the source; refused, the reason goes to
    /// SetOnMessage's callback.
    public bool PasteProperty(ReadOnlySpan<char> path)
    {
        EventDispatcher? dispatcher = EventDispatcher;
        IClipboard? clipboard = dispatcher?.Clipboard;
        if ((m_source == null) || (clipboard == null) || !clipboard.HasText)
        {
            return false;
        }

        EndOpenEdit();
        string at = new string(path);
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        clipboard.GetText(text);
        if (m_source.PasteValue(at, text.ToString(), out string reason))
        {
            return true;
        }

        m_onMessage?.Invoke((reason.Length != 0) ? reason : "Cannot paste that here");
        return false;
    }

    /// Told what the grid has to say: why a paste was refused (for a status bar).
    public void SetOnMessage(System.Action<string>? onMessage) => m_onMessage = onMessage;

    public void GetChildProperties(ReadOnlySpan<char> path, List<PropertyInfo> outInfos) =>
        m_source?.GetProperties(path, outInfos);

    public PropertyValue ReadPropertyValue(ReadOnlySpan<char> path, PropertyKind kind) =>
        (m_source != null)
            ? Toolkit.ReadPropertyValue(m_source, new string(path), kind)
            : default;

    public void OnPropertiesChanged() => ReadProperties();

    public void OnValuesChanged() => m_rows.ValuesChanged();

    public void BeginPropertyEdit(ReadOnlySpan<char> path)
    {
        if (m_source == null)
        {
            return;
        }

        if ((m_editPath.Length != 0) && !path.Equals(m_editPath, StringComparison.Ordinal))
        {
            EndOpenEdit();
        }

        if (path.Equals(m_editPath, StringComparison.Ordinal))
        {
            return;
        }

        m_editPath = new string(path);
        m_source.BeginEdit(path);
    }

    public void PreviewPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        if ((m_source != null) && path.Equals(m_editPath, StringComparison.Ordinal))
        {
            m_source.PreviewEdit(path, write);
        }
    }

    public void CommitPropertyEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        if ((m_source == null) || !path.Equals(m_editPath, StringComparison.Ordinal))
        {
            return;
        }

        // `path` may be a view of what is cleared.
        string at = new string(path);
        m_editPath = string.Empty;
        m_source.CommitEdit(at, write);

        // Its own row too, now the gesture is over.
        m_rows.ValuesChanged();
    }

    public void CancelPropertyEdit(ReadOnlySpan<char> path)
    {
        if ((m_source == null) || !path.Equals(m_editPath, StringComparison.Ordinal))
        {
            return;
        }

        string at = new string(path);
        m_editPath = string.Empty;
        m_source.CancelEdit(at);
        m_rows.ValuesChanged();
    }

    /// A grip's drag: the element at `path` picked up, moved over the rows, let go (or given up).
    public void BeginReorder(ReadOnlySpan<char> path)
    {
        PropertyRow? row = GetRow(FindRow(path));
        if ((row == null) || !row.Element || ((row.ListOps & Toolkit.PropertyListMove) == 0))
        {
            return;
        }

        EndOpenEdit();
        m_reorderList = new string(Toolkit.ParentPropertyPath(path));
        m_reorderFrom = row.Index;
        m_reorderTo = -1;
        m_reorderLine = -1;
    }

    // Over an element of the same list: before it or after it, by its halves.
    public void MoveReorder(Float2 screen)
    {
        if (m_reorderFrom < 0)
        {
            return;
        }

        m_reorderTo = -1;
        m_reorderLine = -1;
        int item = ItemAt(screen);
        PropertyRow? row = GetRow(item);
        if ((row != null) && row.Element
            && Toolkit.ParentPropertyPath(row.Path).Equals(
                m_reorderList, StringComparison.Ordinal))
        {
            Rect bounds = ItemBounds(item);
            float y = ConvertToNodeSpace(screen).Y + ScrollOffset.Y;
            m_reorderAfter = y > (bounds.Y + (bounds.Height * 0.5f));

            // A gap between elements.
            int slot = row.Index + (m_reorderAfter ? 1 : 0);
            m_reorderTo = (slot > m_reorderFrom) ? (slot - 1) : slot;
            m_reorderLine = item;
        }

        Invalidate();
    }

    public void EndReorder(bool drop)
    {
        string list = m_reorderList;
        m_reorderList = string.Empty;
        int from = m_reorderFrom;
        int to = m_reorderTo;
        m_reorderFrom = -1;
        m_reorderTo = -1;
        m_reorderLine = -1;
        Invalidate();
        if (drop && (from >= 0) && (to >= 0) && (to != from))
        {
            _ = EditPropertyList(
                list, new ListEdit(ListEdit.ListOp.Move, from, to));
        }
    }

    // A row's menu: an element's insert before it, remove it, move it up or down; any row's
    // revert.

    /// Opens the menu of the row `item` at `position` (in the root's space); false when it has
    /// none.
    public bool OpenRowMenu(int item, Float2 position)
    {
        PropertyRow? found = GetRow(item);
        if ((found == null) || (found.Category && (m_onRowMenu == null)))
        {
            return false;
        }

        // The rows change under the menu's actions.
        PropertyRow row = new PropertyRow();
        row.Set(found);
        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        bool any = false;
        if (row.Category)
        {
            m_onRowMenu!(m_menu, row);
            if (m_menu.ChildCount == 0)
            {
                return false;
            }

            m_menu.Open(this, position);
            return true;
        }

        if (row.Element)
        {
            int index = row.Index;
            MenuItem insert = m_menu.AddItem(
                "Insert above", ListAction(row.Path, ListEdit.ListOp.Insert, index, 0));
            insert.Enabled = (row.ListOps & Toolkit.PropertyListAdd) != 0;
            MenuItem remove = m_menu.AddItem(
                "Remove", ListAction(row.Path, ListEdit.ListOp.Remove, index, 0));
            remove.Enabled = (row.ListOps & Toolkit.PropertyListRemove) != 0;
            m_menu.AddSeparator();
            MenuItem up = m_menu.AddItem(
                "Move up", ListAction(row.Path, ListEdit.ListOp.Move, index, index - 1));
            up.Enabled = ((row.ListOps & Toolkit.PropertyListMove) != 0) && (index > 0);
            MenuItem down = m_menu.AddItem(
                "Move down", ListAction(row.Path, ListEdit.ListOp.Move, index, index + 1));
            down.Enabled = ((row.ListOps & Toolkit.PropertyListMove) != 0)
                && ((index + 1) < row.Count);
            any = true;
        }

        if (m_source != null)
        {
            if (any)
            {
                m_menu.AddSeparator();
            }

            EventDispatcher? dispatcher = EventDispatcher;
            IClipboard? clipboard = dispatcher?.Clipboard;
            string copyPath = row.Path;
            MenuItem copy = m_menu.AddItem("Copy", () => _ = CopyProperty(copyPath));
            copy.Enabled = (clipboard != null) && (m_source.CopyValue(row.Path).Length != 0);
            MenuItem paste = m_menu.AddItem("Paste", () => _ = PasteProperty(copyPath));
            paste.Enabled = (clipboard != null) && clipboard.HasText && !row.Info.ReadOnly;
            m_menu.AddSeparator();
            MenuItem revert = m_menu.AddItem(
                m_source.GetRevertText(row.Path), () => _ = RevertProperty(copyPath));
            revert.Enabled = (row.Node >= 0) && (row.Node < m_nodes.Count)
                && IsChanged(row.Node);
            any = true;
        }

        if (m_onRowMenu != null)
        {
            int before = m_menu.ChildCount;
            m_onRowMenu(m_menu, row);
            any = any || (m_menu.ChildCount != before);
        }

        if (!any)
        {
            return false;
        }

        m_menu.Open(this, position);
        return true;
    }

    /// The row whose editor took the focus is the current one, however it took it (a click, Tab,
    /// code): every editor alike, quietly marked, and where the arrow keys go on from.
    public override void OnDescendantFocused(Node focused)
    {
        base.OnDescendantFocused(focused);
        for (Node? node = focused; (node != null) && (node != this); node = node.Parent)
        {
            if (node is ItemRow row)
            {
                if ((row.ItemIndex >= 0) && !IsItemSelected(row.ItemIndex))
                {
                    SelectedItem = row.ItemIndex;
                }

                return;
            }
        }
    }

    protected override Node? CreateContent(uint type) => null;

    protected override void BindContent(Node content, int item, ModelIndex index)
    {
    }

    protected override string RowTag => "propertyrow";

    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // The row selected.
        base.OnContextMenu(e);
        int item = ItemAt(e.Position);
        Node? top = RootNode;
        if ((item >= 0) && (top != null)
            && OpenRowMenu(item, top.ConvertToNodeSpace(e.Position)))
        {
            e.Handled = true;
        }
    }

    // The line where a dragged element would go.
    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDrawAbove(ctx);
        if ((m_reorderLine < 0) || (m_reorderTo < 0))
        {
            return;
        }

        PartStyle part = GetPartStyle("drop-indicator");
        Color color = part.HasBackground
            ? part.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);
        Rect box = ContentBounds;
        Rect row = ItemBounds(m_reorderLine);
        row.X -= ScrollOffset.X;
        row.Y -= ScrollOffset.Y;
        float y = m_reorderAfter ? (row.Y + row.Height - 1.0f) : (row.Y - 1.0f);
        ctx.PushClip(box);
        ctx.VG.FillRect(new Rectangle(row.X, y, row.Width, 2.0f), color);
        ctx.PopClip();
    }

    // Right opens a category or a group, Left closes it (mirrored right to left).
    protected override bool OnExtraKey(KeyCode key, uint modifiers)
    {
        if ((modifiers == Events.KeyModCtrl) && ((key == KeyCode.C) || (key == KeyCode.V)))
        {
            PropertyRow? current = GetRow(CurrentItem);
            if ((current == null) || current.Category)
            {
                return false;
            }

            return (key == KeyCode.C)
                ? CopyProperty(current.Path)
                : PasteProperty(current.Path);
        }

        if ((modifiers != 0) || ((key != KeyCode.Left) && (key != KeyCode.Right)))
        {
            return false;
        }

        PropertyRow? row = GetRow(CurrentItem);
        if ((row == null) || !(row.Category || row.HasChildren))
        {
            return false;
        }

        SetOpen(row.Path, (key == KeyCode.Right) != IsRightToLeft);
        return true;
    }

    private System.Action ListAction(string path, ListEdit.ListOp op, int index, int to)
    {
        string list = new string(Toolkit.ParentPropertyPath(path));
        return () => _ = EditPropertyList(list, new ListEdit(op, index, to));
    }

    private int ToggledAt(ReadOnlySpan<char> path)
    {
        for (int i = 0; i < m_toggled.Count; i++)
        {
            if (path.Equals(m_toggled[i], StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private RowFactory MakeFactory() => new RowFactory
    {
        TypeOf = index =>
        {
            PropertyRow? row = GetRow(index.Row);
            return (row != null) ? row.Type : PropertyEditorRegistry.NoEditor;
        },

        Create = type =>
        {
            if (type == CategoryRow)
            {
                return new PropertyCategoryContent(this);
            }

            PropertyEditor? editor = (type != GroupRow) ? m_editors.Create(type) : null;
            return new PropertyRowContent(this, editor);
        },

        Bind = BindRow,
    };

    private void BindRow(Node content, ModelIndex index)
    {
        PropertyRow? row = GetRow(index.Row);
        if (row == null)
        {
            return;
        }

        if (content is PropertyCategoryContent category)
        {
            category.Show(row);
            return;
        }

        if (content is not PropertyRowContent property)
        {
            return;
        }

        // The row an edit is open on keeps what its editor shows: the source's values are its
        // previews, and the editor is mid-gesture. So does one being typed into: the text is the
        // edit's until it commits (the values refresh each frame; typed text went back at once).
        bool same = string.Equals(property.Path, row.Path, StringComparison.Ordinal);
        bool editing = same
            && (IsUnderEdit(row.Path)
                || ((property.Editor != null) && property.Editor.IsTyping));
        property.Show(row);
        property.IsChanged = (row.Node >= 0) && (row.Node < m_nodes.Count)
            && IsChanged(row.Node);
        PropertyEditor? editor = property.Editor;
        if ((editor != null) && !editing && (m_source != null))
        {
            editor.Bind(
                this, row.Path, row.Info, ReadPropertyValue(row.Path, row.Info.Kind));
        }
    }

    private void ReadProperties()
    {
        m_nodes.Clear();
        m_top.Clear();
        if (m_source != null)
        {
            ReadChildren(default, m_top, 0);
        }

        Fold();
    }

    private void ReadChildren(ReadOnlySpan<char> parent, List<int> into, int depth)
    {
        List<PropertyInfo> infos = [];
        m_source!.GetProperties(parent, infos);
        foreach (PropertyInfo info in infos)
        {
            int at = m_nodes.Count;
            PropertyNode node = new PropertyNode
            {
                Path = Toolkit.JoinPropertyPath(parent, info.Name),

                // The node takes it.
                Info = info,
            };

            m_nodes.Add(node);
            into.Add(at);
            PropertyKind kind = node.Info.Kind;

            // A cycle in a source stops here.
            if (((kind == PropertyKind.Group) || (kind == PropertyKind.List)) && (depth < 32))
            {
                ReadChildren(node.Path, node.Children, depth + 1);
            }
        }
    }

    private bool Matches(PropertyNode node) =>
        ContainsFilter(node.Info.ShownName) || ContainsFilter(node.Path);

    private bool ContainsFilter(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> filter = m_filter;
        for (int i = 0; (i + filter.Length) <= text.Length; i++)
        {
            // Inside a character.
            if ((i > 0) && char.IsLowSurrogate(text[i]))
            {
                continue;
            }

            if (Mnemonics.StartsWithIgnoringCase(text[i..], filter))
            {
                return true;
            }
        }

        return false;
    }

    // An object differs from its default here (a value, a list's count), or under here.
    private bool IsChanged(int node)
    {
        if (m_source == null)
        {
            return false;
        }

        PropertyNode at = m_nodes[node];
        if (at.Info.Kind != PropertyKind.Group)
        {
            for (int i = 0; i < m_source.ObjectCount; i++)
            {
                Variant byDefault = m_source.GetDefault(at.Path, i);
                if (byDefault.IsEmpty)
                {
                    continue;
                }

                // An int and a float by value.
                if (m_source.GetValue(at.Path, i).Compare(byDefault) != 0)
                {
                    return true;
                }
            }
        }

        foreach (int child in at.Children)
        {
            if (IsChanged(child))
            {
                return true;
            }
        }

        return false;
    }

    private bool SubtreeMatches(int node)
    {
        if (!m_nodes[node].Info.Visible)
        {
            return false;
        }

        if (Matches(m_nodes[node]))
        {
            return true;
        }

        foreach (int child in m_nodes[node].Children)
        {
            if (SubtreeMatches(child))
            {
                return true;
            }
        }

        return false;
    }

    // `filtered`: only what matches, and what holds it, shows (an ancestor matched clears it).
    private void AddRows(List<PropertyRow> rows, int index, int depth, bool filtered,
        PropertyNode? parent = null)
    {
        PropertyNode node = m_nodes[index];
        if (!node.Info.Visible)
        {
            return;
        }

        bool matches = !filtered || Matches(node);
        if (!matches && !SubtreeMatches(index))
        {
            return;
        }

        PropertyRow row = new PropertyRow
        {
            Path = node.Path,
            Depth = depth,
        };

        row.Info.Set(node.Info);

        // A group has no editor unless a hint asks for one (a Float3), which may be none; an
        // editor covering the children shows them on this row, so none go under it.
        row.Type = ((node.Info.Kind == PropertyKind.Group) && (node.Info.Hint.Length == 0))
            ? GroupRow
            : m_editors.Choose(node.Info);
        if ((row.Type == PropertyEditorRegistry.NoEditor)
            && (node.Info.Kind == PropertyKind.Group) && (node.Children.Count != 0))
        {
            // A hint no editor takes: its own rows, if it has any.
            row.Type = GroupRow;
        }

        bool covered = m_editors.CoversChildren(row.Type);
        bool holds = (node.Info.Kind == PropertyKind.Group)
            || (node.Info.Kind == PropertyKind.List);
        row.HasChildren = holds && (node.Children.Count != 0) && !covered;
        if ((parent != null) && (parent.Info.Kind == PropertyKind.List))
        {
            row.Element = true;
            row.ListOps = parent.Info.ReadOnly ? (byte)0 : parent.Info.ListOps;
            row.Count = parent.Children.Count;
            for (int i = 0; i < parent.Children.Count; i++)
            {
                if (parent.Children[i] == index)
                {
                    row.Index = i;
                }
            }
        }

        row.Open = row.HasChildren && (IsOpen(node.Path) || !matches);
        row.Id = Hashing.HashText(node.Path);
        row.Node = index;
        rows.Add(row);
        if (row.Open)
        {
            foreach (int child in node.Children)
            {
                AddRows(rows, child, depth + 1, !matches, node);
            }
        }
    }

    private void Fold()
    {
        List<PropertyRow> rows = [];
        bool filtered = m_filter.Length != 0;

        // The categories in the order they first come; what has none comes first, without a
        // header.
        List<string> categories = [];
        foreach (int top in m_top)
        {
            string category = m_nodes[top].Info.Category;
            if (category.Length == 0)
            {
                AddRows(rows, top, 0, filtered);
            }
            else
            {
                bool seen = false;
                foreach (string known in categories)
                {
                    seen = seen || string.Equals(known, category, StringComparison.Ordinal);
                }

                if (!seen)
                {
                    categories.Add(category);
                }
            }
        }

        foreach (string category in categories)
        {
            // A header over nothing shown (each of its rows hidden, or none matching) is left out.
            bool any = false;
            foreach (int top in m_top)
            {
                if (string.Equals(m_nodes[top].Info.Category, category, StringComparison.Ordinal)
                    && (filtered ? SubtreeMatches(top) : m_nodes[top].Info.Visible))
                {
                    any = true;
                }
            }

            if (!any)
            {
                continue;
            }

            PropertyRow header = new PropertyRow
            {
                Path = "#" + category,
                Category = true,
                Type = CategoryRow,
            };

            header.Info.Name = category;
            header.Id = Hashing.HashText(header.Path);
            header.Open = IsOpen(header.Path) || filtered;
            bool open = header.Open;
            rows.Add(header);
            if (open)
            {
                foreach (int top in m_top)
                {
                    if (string.Equals(
                        m_nodes[top].Info.Category, category, StringComparison.Ordinal))
                    {
                        AddRows(rows, top, 0, filtered);
                    }
                }
            }
        }

        m_rows.SetRows(rows);
    }

    // An edit is open on `path` or on a part of it (a Float3's field).
    private bool IsUnderEdit(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> edit = m_editPath;
        if ((edit.Length == 0) || (edit.Length < path.Length)
            || !edit[..path.Length].Equals(path, StringComparison.Ordinal))
        {
            return false;
        }

        return (edit.Length == path.Length) || (edit[path.Length] == '.');
    }

    private void EndOpenEdit()
    {
        if ((m_editPath.Length == 0) || (m_source == null))
        {
            return;
        }

        string path = m_editPath;
        m_editPath = string.Empty;
        m_source.CancelEdit(path);
    }

    // The properties as read from the source: a tree, each node's children by index.
    private sealed class PropertyNode
    {
        public string Path { get; set; } = string.Empty;

        public PropertyInfo Info { get; set; } = new PropertyInfo();

        public List<int> Children { get; } = [];
    }
}
