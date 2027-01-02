namespace Diligent.GUI;

using System;
using System.Collections.Generic;
using System.Text;
using ItemId = System.UInt64;
using Diligent.Core;

// ItemView: the base of the views that show a model's rows, which are the list, the tree and the
// table. It realises only the rows in view and pools the rest, so a model of a hundred thousand
// items costs a screenful of widgets.
//
// REALISATION IS THE WHOLE DESIGN. A row is a pooled ItemRow holding content a factory made once
// per row TYPE and fills per item; rows leave view, go back to their pool, and come out again
// bound to different items. That is why almost nothing here holds a row by item index: the row
// showing item 40 a moment ago may be showing item 900 now.
//
// HEIGHTS LIVE IN A SUM TREE because the offsets must be answerable without walking the items;
// see RowHeights. A row's height is an estimate until the row is realised and measured, which is
// what lets the view scroll a list it has never laid out.
//
// A SELECTION IS KEPT BY ID, NOT BY INDEX, and that is the one decision to hold on to: a model
// that inserts a row above the selection must not move the selection, and a sort must not scatter
// it. Ids survive both, and every index in the public surface is converted at the edge.
//
// ACCESSIBILITY SENDS A FEW DOZEN NODES, NOT A HUNDRED THOUSAND. The rows realised, a page each
// side, the current item and the first fifty selected get accessibility nodes, each saying its
// place among all of them. That is what the keys in m_accessKeys and m_accessItems are for.

/// How a view's items may be selected.
public enum SelectionMode
{
    Single,
    Multi,
}

/// How an item view lays its items out: rows down (List), or cells across then down (Grid).
public enum ItemLayout : byte
{
    List,
    Grid,
}

/// The base of the views that show a model's rows.
[GuiReflect]
public abstract partial class ItemView : UIWidget, IModelClient
{
    /// A selection of thousands: its first fifty have accessibility nodes.
    private const int AccessSelectedCap = 50;

    private readonly List<RowTemplate> m_templates = [];

    /// What bindings reading the selection follow.
    private readonly Observable m_selectionChanged = new Observable();

    /// The rows of the drag going from here, in their order.
    private readonly List<ItemId> m_dragIds = [];

    private readonly RowHeights m_heights = new RowHeights();

    /// Realised, in item order.
    private readonly List<ItemRow> m_live = [];

    // Accessibility: each item's key, and back; this view's key; what each node said.
    private readonly Dictionary<ItemId, uint> m_accessKeys = [];
    private readonly Dictionary<uint, ItemId> m_accessItems = [];
    private readonly Dictionary<ulong, ulong> m_accessItemsSent = [];

    /// Released rows, by type.
    private readonly List<Pool> m_pools = [];

    private readonly HashSet<ItemId> m_selected = [];

    private readonly TypeAheadSearch m_typeAhead = new TypeAheadSearch();

    /// Not owned, unless it is m_ownModel or m_listModel's.
    private IModel? m_model;

    /// A list model it shows.
    private ListModel? m_listModel;

    /// Markup's `items`.
    private StringListModel? m_ownModel;

    private RowFactory m_factory = new RowFactory();
    private string m_rowTypeColumn = string.Empty;

    /// A pressed row of a multi-selection, selected alone on click.
    private int m_deferredItem = -1;

    /// A drop would land here now.
    private bool m_dropOver;

    private int m_dropItem = -1;
    private DropPlace m_dropPlace = DropPlace.After;

    /// The drop the last query found, kept in parts.
    ///
    /// MODELDROP IS A REF STRUCT HERE and so cannot be a field, which the compiler refused and
    /// which turned out to be worth obeying rather than working around. The Beef kept the whole
    /// drop, its `Ids` span included, in a field between the query event and the drop event. That
    /// span points into the SOURCE VIEW's m_dragIds list, so in practice it stays valid, but
    /// nothing in the type said so: a source that cleared its list between the two events would
    /// have left the field holding a view onto nothing.
    ///
    /// So the parts that are values are kept, the source view is kept, and the drop is rebuilt at
    /// drop time with the ids re-read from that view. Same ids, same model, no stored view.
    private PendingDrop m_lastDrop;

    private uint m_nextAccessKey = 1;
    private uint m_accessViewKey;

    /// Where the keyboard is.
    private ItemId m_current = IModel.NoItem;

    /// Where a Shift range starts.
    private ItemId m_anchorSelection = IModel.NoItem;

    private SelectionMode m_selectionMode = SelectionMode.Single;
    private SelectionCallback? m_onSelection;
    private SelectionCallback? m_onActivated;
    private DragPayloadFill? m_onDragPayload;

    private float m_rowHeight = 24.0f;
    private float m_estimate = 24.0f;
    private bool m_fitsRows;
    private ItemLayout m_layout = ItemLayout.List;
    private Float2 m_cellSize = new Float2(96.0f, 96.0f);
    private int m_scrollAnchor;
    private float m_scrollAnchorDelta;
    private bool m_realizing;

    // Editing.
    private TextField? m_editor;
    private bool m_editing;
    private ItemId m_editId = IModel.NoItem;
    private int m_editColumn;
    private EditHook? m_onEditBegin;
    private EditCommitHook? m_onEditCommit;
    private EditCancelHook? m_onEditCancel;

    protected ItemView()
    {
        TabFocusable = true;
        using (new Node.StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.OverflowY = Overflow.Auto);
        }

        ScrollStep = m_rowHeight;
    }

    /// The model it shows; borrowed, so it outlives the view or is replaced first.
    public IModel? Model
    {
        get => m_model;
        set
        {
            m_model?.RemoveClient(this);
            m_model = value;
            m_model?.AddClient(this);
            m_selected.Clear();
            m_current = IModel.NoItem;
            m_anchorSelection = IModel.NoItem;
            ResetScrollAnchor();

            // Its items from the new model first: the scroll's realising binds them.
            OnModelReset();
            ScrollOffset = new Float2(0.0f, 0.0f);
        }
    }

    /// The column whose text picks a row's template, by its type.
    [GuiProperty("row-type-column")]
    public string RowTypeColumn
    {
        get => m_rowTypeColumn;
        set
        {
            m_rowTypeColumn = value;
            if (m_templates.Count != 0)
            {
                UseTemplates();
            }
        }
    }

    /// A model of its own from text, with a vertical bar between the items, as markup's `items`
    /// gives them.
    [GuiProperty("items")]
    public string ItemsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            if (m_ownModel != null)
            {
                for (int i = 0; i < m_ownModel.RowCount(); i++)
                {
                    if (i > 0)
                    {
                        text.Append('|');
                    }

                    text.Append(m_ownModel.ItemAt(i));
                }
            }

            return text.ToString();
        }

        set
        {
            m_ownModel ??= new StringListModel();
            List<string> items = [];
            ListBox.SplitItems(value, items);
            m_ownModel.SetItems(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(items));
            if (m_model != m_ownModel)
            {
                Model = m_ownModel;
            }
        }
    }

    /// Single or multi, as markup's `selection-mode` names them.
    [GuiProperty("selection-mode")]
    public string SelectionModeName
    {
        get => (m_selectionMode == SelectionMode.Multi) ? "multi" : "single";
        set => m_selectionMode = ParseUtil.Trim(value).Equals("multi", StringComparison.Ordinal)
            ? SelectionMode.Multi
            : SelectionMode.Single;
    }

    /// Every row this tall; 0 means each is measured, and estimated until it is.
    [GuiProperty("row-height")]
    public float RowHeight
    {
        get => m_rowHeight;
        set
        {
            m_rowHeight = Diligent.Core.Math.Max(0.0f, value);
            ScrollStep = (m_rowHeight > 0.0f) ? m_rowHeight : m_estimate;
            m_heights.Reset(ItemCount(), RowEstimate);
            RequestLayout();
        }
    }

    /// Whether its natural height is its rows'. Off, as by default, it measures as a box of its
    /// pooled rows does and takes the height its layout gives it, which a long list wants.
    public bool FitsRows
    {
        get => m_fitsRows;
        set
        {
            if (value == m_fitsRows)
            {
                return;
            }

            m_fitsRows = value;
            RequestLayout();
        }
    }

    /// What an unmeasured row is taken to be until it is realised.
    [GuiProperty("estimated-row-height")]
    public float EstimatedRowHeight
    {
        get => m_estimate;
        set
        {
            m_estimate = Diligent.Core.Math.Max(1.0f, value);
            if (m_rowHeight <= 0.0f)
            {
                m_heights.Reset(ItemCount(), m_estimate);
            }

            RequestLayout();
        }
    }

    /// The rows realised now: those in view, and one past each edge.
    public int VisibleRowCount => m_live.Count;

    /// Lists rows down, or lays cells out in a grid.
    public ItemLayout LayoutMode
    {
        get => m_layout;
        set
        {
            m_layout = value;
            ForEachRow(row => row.IsDirty = true);
            RequestLayout();
        }
    }

    /// List or grid, as markup's `layout` names them.
    [GuiProperty("layout")]
    public string LayoutModeName
    {
        get => (m_layout == ItemLayout.Grid) ? "grid" : "list";
        set => LayoutMode = ParseUtil.Trim(value).Equals("grid", StringComparison.Ordinal)
            ? ItemLayout.Grid
            : ItemLayout.List;
    }

    /// A grid cell's least width; as many fit across as can, stretched to fill.
    [GuiProperty("cell-width")]
    public float CellWidth
    {
        get => m_cellSize.X;
        set
        {
            m_cellSize.X = Diligent.Core.Math.Max(1.0f, value);
            RequestLayout();
        }
    }

    [GuiProperty("cell-height")]
    public float CellHeight
    {
        get => m_cellSize.Y;
        set
        {
            m_cellSize.Y = Diligent.Core.Math.Max(1.0f, value);
            RequestLayout();
        }
    }

    /// How many cells a grid lays across; 1 for a list.
    public int ColumnsAcross => GridColumns(ContentBounds.Width);

    /// The ids of the rows of the drag going from here, in their order.
    public List<ItemId> DraggedIds => m_dragIds;

    /// Where a drop would land now: the item, or -1 for the end, while one is over it.
    public int DropItem => m_dropOver ? m_dropItem : -1;

    public DropPlace DropPlace => m_dropPlace;

    public bool IsDropOver => m_dropOver;

    public SelectionMode SelectionMode
    {
        get => m_selectionMode;
        set => m_selectionMode = value;
    }

    public int SelectionCount => m_selected.Count;

    /// The item the keyboard is on; -1 means none.
    public int CurrentItem => ItemOfId(m_current);

    /// The current item when it is selected, else -1; read, it is a read a binding records. Set
    /// from code it selects that item alone, scrolled into view and with no events; -1 clears.
    [GuiProperty("selected", GuiPropertyFlags.TwoWay)]
    public int SelectedItem
    {
        get
        {
            m_selectionChanged.Track();
            int item = ItemOfId(m_current);
            return ((item >= 0) && IsIdSelected(m_current)) ? item : -1;
        }

        set
        {
            if ((value < 0) || (value >= ItemCount()))
            {
                ClearSelection();
                return;
            }

            SelectOnly(value);
            ScrollToItem(value);
        }
    }

    public ModelIndex SelectedIndex
    {
        get
        {
            int item = SelectedItem;
            return (item >= 0) ? ItemToModelIndex(item) : new ModelIndex();
        }
    }

    /// Rows from a native factory instead of the view's own; the pools start again. Null restores
    /// the view's own rows.
    public void SetRowFactory(RowFactory? factory)
    {
        m_factory = factory ?? new RowFactory();
        DropRows();
        RequestLayout();
    }

    /// A markup template for rows; `type` names one of several, picked by the row-type-column's
    /// text, and empty is the default.
    public override bool SetMarkupTemplate(ReadOnlySpan<char> type, ReadOnlySpan<char> markup)
    {
        m_templates.Add(new RowTemplate
        {
            Type = new string(type),
            Markup = new string(markup),
        });
        UseTemplates();
        return true;
    }

    /// Shows a list model, keeping it alive while it does.
    public void SetListModel(ListModel? model)
    {
        m_listModel = model;
        Model = m_listModel?.Model;
    }

    /// The realised row showing `item`; null when it is not in view.
    public ItemRow? RowForItem(int item)
    {
        foreach (ItemRow row in m_live)
        {
            if (row.ItemIndex == item)
            {
                return row;
            }
        }

        return null;
    }

    /// The item under a point in world space; -1 for none.
    public int ItemAt(Float2 world)
    {
        foreach (ItemRow row in m_live)
        {
            if (row.ScreenBounds.Contains(world))
            {
                return row.ItemIndex;
            }
        }

        return -1;
    }

    /// Where an item starts in the content and how tall it is, estimated until measured.
    public Rect ItemBounds(int item)
    {
        Rect box = ContentBounds;
        int i = Diligent.Core.Math.Max(0, item);
        if (m_layout == ItemLayout.Grid)
        {
            int across = GridColumns(box.Width);
            float w = box.Width / across;
            return CellBounds(box, i, across, w,
                box.Y + ContentTopInset + ItemTop(i), ItemHeight(i));
        }

        float width = RowWidth(box.Width);
        return new Rect(RowLeft(box, width), box.Y + ContentTopInset + ItemTop(i), width,
            ItemHeight(i));
    }

    /// Where a row `width` wide starts: at the box's left, or, scrolling from the right, at its
    /// right less the width, overflowing leftward.
    public float RowLeft(Rect box, float width) => ScrollsFromRight ? box.Right - width : box.X;

    /// A grid's cell: across its line from the inline start.
    public Rect CellBounds(Rect box, int item, int across, float width, float y, float height) =>
        Rect.MirroredIn(new Rect(box.X + ((item % across) * width), y, width, height), box,
            IsRightToLeft);

    /// Scrolls so `item` shows; Nearest makes the least move.
    public void ScrollToItem(int item, ScrollAlign align = ScrollAlign.Nearest)
    {
        if ((item < 0) || (item >= ItemCount()))
        {
            return;
        }

        Rect box = ContentBounds;
        float view = Diligent.Core.Math.Max(0.0f, box.Height - ContentTopInset);
        float top = ItemTop(item);
        float bottom = top + ItemHeight(item);
        float now = ScrollTarget.Y;
        float to = now;
        switch (align)
        {
            case ScrollAlign.Start:
                to = top;
                break;
            case ScrollAlign.End:
                to = bottom - view;
                break;
            case ScrollAlign.Center:
                to = (top + bottom - view) * 0.5f;
                break;
            default:
                if (top < now)
                {
                    to = top;
                }
                else if (bottom > now + view)
                {
                    to = Diligent.Core.Math.Min(top, bottom - view);
                }

                break;
        }

        // Its offset is known now, so the extent is brought up to date first, which is the range.
        SetScrollExtent(new Float2(ContentExtent.X, ContentTopInset + ContentHeight));
        ScrollTo(new Float2(ScrollTarget.X, to));
        if (!m_realizing)
        {
            Realize();
        }
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("selection");
        outParts.Add("drop-indicator");
    }

    /// The user changed the selection; code's changes report nothing. The index is the current
    /// item's.
    public void SetOnSelectionChanged(SelectionCallback? callback) => m_onSelection = callback;

    /// A row was activated: a double click, Return or the pad's South.
    public void SetOnActivated(SelectionCallback? callback) => m_onActivated = callback;

    /// What a drag of its items carries, the owner's say: told the payload as the view filled it
    /// and the dragged items' ids in item order, it may put what it carries instead.
    public void SetOnDragPayload(DragPayloadFill? callback) => m_onDragPayload = callback;

    public bool IsIdSelected(ItemId id) => m_selected.Contains(id);

    public bool IsItemSelected(int item) => (item >= 0) && IsIdSelected(ItemIdAt(item));

    /// The selected ids, added to `outIds`.
    public void GetSelectedIds(List<ItemId> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        foreach (ItemId id in m_selected)
        {
            outIds.Add(id);
        }
    }

    // The model's own reports. EVERY RANGE FALLS BACK TO A FULL RESET for a parent index or a
    // view whose items are not the model's top-level rows, which a tree's are not: a range in a
    // tree can change how the whole thing flattens, so there is nothing to patch.

    public void OnModelReset()
    {
        OnModelChanged();
        if (m_editing && (ItemOfId(m_editId) < 0))
        {
            EndEdit(false);
        }

        m_heights.Reset(ItemCount(), RowEstimate);
        ForEachRow(row => row.IsDirty = true);
        PruneSelection();
        ClampScrollAnchor();
        RequestLayout();
    }

    public void OnRowsInserted(ModelIndex parent, int first, int count)
    {
        if (parent.IsValid || !IsFlat)
        {
            OnModelReset();
            return;
        }

        m_heights.Insert(first, count, RowEstimate);
        // What is in view stays in view, except at the very top: there the new rows are what the
        // reader expects to see, as a feed shows its newest at the top.
        bool atTop = (m_scrollAnchor == 0) && (m_scrollAnchorDelta <= 0.0f);
        if ((first < m_scrollAnchor) || ((first == m_scrollAnchor) && !atTop))
        {
            m_scrollAnchor += count;
        }

        RequestLayout();
    }

    public void OnRowsRemoved(ModelIndex parent, int first, int count)
    {
        if (parent.IsValid || !IsFlat)
        {
            OnModelReset();
            return;
        }

        m_heights.Remove(first, count);
        if (m_editing && (ItemOfId(m_editId) < 0))
        {
            EndEdit(false);
        }

        if (m_scrollAnchor >= first + count)
        {
            m_scrollAnchor -= count;
        }
        else if (m_scrollAnchor >= first)
        {
            // Its row went: the one now in its place, from its top.
            m_scrollAnchor = first;
            m_scrollAnchorDelta = 0.0f;
        }

        PruneSelection();
        ClampScrollAnchor();
        RequestLayout();
    }

    public void OnRowsMoved(ModelIndex parent, int first, int count, int to)
    {
        if (parent.IsValid || !IsFlat)
        {
            OnModelReset();
            return;
        }

        m_heights.Move(first, count, to);
        RequestLayout();
    }

    public void OnRowsChanged(ModelIndex parent, int first, int count)
    {
        if (parent.IsValid || !IsFlat)
        {
            OnModelReset();
            return;
        }

        for (int i = first; i < first + count; i++)
        {
            m_heights.Unmeasure(i);
            ItemRow? row = RowForItem(i);
            if (row != null)
            {
                row.IsDirty = true;
            }
        }

        RequestLayout();
    }

    /// With FitsRows, as tall as its rows and what is above them; otherwise as any box.
    public override Float2 MeasureContent(Float2 available)
    {
        Float2 measured = base.MeasureContent(available);
        return m_fitsRows
            ? new Float2(measured.X, ContentTopInset + ContentHeight)
            : measured;
    }

    // What a subclass says.

    /// Its items are the model's top-level rows; a tree's are not, since it resets on every
    /// range.
    protected virtual bool IsFlat => true;

    /// Room above the rows, such as a table's header.
    protected virtual float ContentTopInset => 0.0f;

    /// Its rows' tag.
    protected virtual string RowTag => "itemrow";

    /// Its rows' tag, for the rows themselves to read.
    ///
    /// RowTag is protected, as the Beef had it, and a row is not a subclass of its view, so it
    /// cannot read a protected member. The Beef reached it with [Friend]; this is the same reach
    /// spelled `internal`.
    internal string RowTagForRows => RowTag;

    /// Puts the editor over `row` where this view says, when it is editing in that row.
    ///
    /// THE BEEF DID THIS INLINE IN ItemRow.OnLayout, reaching m_editor, m_editColumn and the
    /// protected EditRect through [Friend]. Three private members of the view read from outside
    /// it read better as one question asked OF the view, and it keeps EditRect protected.
    internal void ArrangeEditorIn(ItemRow row)
    {
        if ((m_editor != null) && (m_editor.Parent == row) && m_editor.Displayed)
        {
            m_editor.Arrange(EditRect(row, m_editColumn));
        }
    }

    protected virtual int ItemCount() => (m_model != null) ? m_model.RowCount() : 0;

    protected virtual ModelIndex ItemToModelIndex(int item) =>
        (m_model != null) ? m_model.Index(item) : new ModelIndex();

    protected virtual ItemId ItemIdAt(int item) =>
        ((m_model != null) && (item >= 0)) ? m_model.IdOf(ItemToModelIndex(item)) : IModel.NoItem;

    protected virtual int ItemOfId(ItemId id)
    {
        if ((m_model == null) || (id == IModel.NoItem))
        {
            return -1;
        }

        ModelIndex index = m_model.IndexOfId(id);
        return index.IsValid ? index.Row : -1;
    }

    /// A default row's content, used when no factory is set; null when a view has none of its own
    /// (the pool takes a row with no content), as the grid's rows come from its factory alone.
    protected abstract Node? CreateContent(uint type);

    /// Fills a default row's content for the item it shows.
    protected abstract void BindContent(Node content, int item, ModelIndex index);

    /// How wide a row is in a content box `width` wide; a table's columns may be wider.
    protected virtual float RowWidth(float width) => width;

    /// The model was set or reset: a tree flattens, a table rebuilds its header.
    protected virtual void OnModelChanged()
    {
    }

    /// After the rows are placed, so a table can place its header.
    protected virtual void OnLayoutDecorations()
    {
    }

    /// A key before the view's own, such as a tree's Left and Right; true when used.
    protected virtual bool OnExtraKey(KeyCode key, uint modifiers) => false;

    /// Where an editor goes over a row, in the row's space.
    protected virtual Rect EditRect(ItemRow row, int column) => row.ContentBounds;

    /// The text type-ahead matches, which is the display text of the item's first column.
    protected virtual void TypeAheadText(int item, StringBuilder outText)
    {
        if (m_model != null)
        {
            m_model.Data(ItemToModelIndex(item)).AppendTo(outText);
        }
    }

    // Its rows draw the selection in the selection part's style.
    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        if (part.Equals("selection", StringComparison.Ordinal))
        {
            ForEachRow(row => row.Invalidate());
        }
    }

    /// One pool of released rows, all of one type.
    internal partial class Pool
    {
        public uint Type { get; set; }

        public List<ItemRow> Rows { get; } = [];
    }

    /// One markup template for rows, by its type name.
    private partial class RowTemplate
    {
        public string Type { get; set; } = string.Empty;

        public string Markup { get; set; } = string.Empty;
    }

    /// What the last drop query decided, without the borrowed ids. See m_lastDrop.
    private struct PendingDrop
    {
        public DragPayload? Payload { get; set; }

        public ModelIndex Index { get; set; }

        public DropPlace Place { get; set; }

        public DropEffect Effect { get; set; }

        public IModel? Source { get; set; }

        /// The view the dragged ids belong to, read again when the drop lands.
        public ItemView? SourceView { get; set; }

        /// The drop this decided, with the ids read from the source view now.
        public ModelDrop ToDrop() => new ModelDrop
        {
            Payload = Payload,
            Index = Index,
            Place = Place,
            Effect = Effect,
            Source = Source,
            Ids = (SourceView != null)
                ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(SourceView.m_dragIds)
                : default,
        };
    }
}

/// Told the index of the item a selection or activation concerns.
public delegate void SelectionCallback(ModelIndex index);

/// Fills what a drag of a view's items carries.
public delegate void DragPayloadFill(DragPayload payload, IReadOnlyList<ItemId> ids);

/// Asked whether an edit may begin.
public delegate bool EditHook(ModelIndex index);

/// Told that an edit was cancelled. It has the same shape as SelectionCallback and a different
/// job, and the Beef named neither: each of its hooks was an anonymous delegate type at its own
/// site, so nothing there invited one name to stand for both.
public delegate void EditCancelHook(ModelIndex index);

/// Asked whether an edit's text may be committed.
public delegate bool EditCommitHook(ModelIndex index, ReadOnlySpan<char> text);
