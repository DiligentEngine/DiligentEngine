using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using ItemId = System.UInt64;

namespace Diligent.GUI;

// A virtualised tree over a model. It flattens the OPEN nodes into the items ItemView realises, so
// a huge tree costs only the rows in view.
//
// EXPANSION IS A SET OF NODE IDS, as the selection is, and that is what makes both survive the
// flattening. Every item index here is a position in the flattened list, which changes whenever
// any node opens or closes; an id does not.
//
// CLOSING A NODE THAT HOLDS THE KEYBOARD'S ROW MOVES IT TO THE NODE, selected. Without that the
// current item would be left pointing at a row that is no longer in the flattened list, which is
// the one case where closing a node has to touch the selection.
//
// THE WIDEST ROW IS REMEMBERED, AND ONLY WHILE THE MODEL IS THE SAME ONE. Rows are as wide as the
// widest bound so far, so a deep level or a long name scrolls sideways instead of being cut at the
// view's edge. The check is reference identity against the model it was measured over, because a
// hierarchy model rebuilt on every change would otherwise snap the sideways scroll back to nothing
// as rows rebind.
//
// A ROW IS MEASURED AGAIN AFTER IT IS PLACED. A row bound before the sheet reached it has no font
// yet, so its name has no width; OnLayoutDecorations measures the live rows once more so the
// widest settles on what is actually drawn.
//
// MARKUP'S CHILDREN ARE ITS ITEMS, not its children: nested TreeItems are adopted into a TreeModel
// of the view's own through a MarkupChildHost, and the TreeItem nodes themselves are never
// displayed. That is why TreeItem sets Displayed false in its constructor: it is data that arrived
// shaped like a widget.
//
// IT SCROLLS SIDEWAYS BY DEFAULT, set in its constructor inside a style-write scope so a sheet can
// take it back.

// A node's chevron: right when closed, down when open; a click opens or closes the node.
public partial class TreeArrow : UIWidget
{
    private bool m_expanded;
    private Color m_color = new Color(0.80f, 0.84f, 0.90f, 1.0f);
    /// SYSTEM'S Action, QUALIFIED. Diligent.GUI has an Action of its own, the animation action a
    /// node runs, so the bare name means that one inside this namespace.
    private System.Action? m_onClicked;

    public TreeArrow() => Tag = "treearrow";

    public bool Expanded
    {
        get => m_expanded;
        set
        {
            if (m_expanded != value)
            {
                m_expanded = value;
                Invalidate();
            }
        }
    }

    public void SetOnClicked(System.Action? callback) => m_onClicked = callback;

    /// On the press, as a row selects on it, and taken: the row under it does not select.
    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        m_onClicked?.Invoke();
    }

    /// The click after the press is the chevron's too: a row that folds on a click of its own,
    /// such as a property grid's header, would fold back what the press folded.
    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button == MouseButton.Left)
        {
            e.Handled = true;
        }
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds) =>
        Disclosure.Draw(ctx, LocalBounds, m_expanded, m_color, IsRightToLeft);
}

// A tree row's content: its indent, its chevron, its icon (`treeicon`, when it has one) and its
// text (`treecell`).
public partial class TreeRowContent : UIWidget
{
    private const float IconGap = 4.0f;

    private readonly TreeArrow m_arrow;
    private readonly Label m_label;
    private Image? m_icon;
    private string m_iconClass = string.Empty;

    /// The model's, from RowClass.
    private string m_rowClasses = string.Empty;

    private float m_indent;
    private float m_arrowSize = 16.0f;

    /// 0 means none shown.
    private float m_iconSize;

    public TreeRowContent()
    {
        Tag = "treerowcontent";
        m_arrow = new TreeArrow();
        AddChild(m_arrow);
        m_label = new Label { Tag = "treecell" };
        using (new Node.StyleWriteScope(m_label))
        {
            // Its own values, which a sheet returns to.
            m_label.SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
            m_label.HitTestVisible = false;
        }

        AddChild(m_label);
    }

    public Label Label => m_label;

    public TreeArrow Arrow => m_arrow;

    /// Its icon, made when it first has one; null with none.
    public Image? Icon => m_icon;

    public void Configure(float indent, float arrowSize, bool hasChildren, bool expanded)
    {
        m_indent = indent;
        m_arrowSize = arrowSize;
        m_arrow.Visible = hasChildren;
        m_arrow.Expanded = expanded;
        RequestLayout();
    }

    /// Its icon: `source` an image's, empty for none, `iconClass` a class on it, `size` its
    /// square.
    public void SetIcon(string source, string iconClass, float size)
    {
        ArgumentNullException.ThrowIfNull(source);

        m_iconSize = (source.Length == 0) ? 0.0f : size;
        if (source.Length == 0)
        {
            if (m_icon != null)
            {
                m_icon.Displayed = false;
            }

            RequestLayout();
            return;
        }

        if (m_icon == null)
        {
            m_icon = new Image { Tag = "treeicon", HitTestVisible = false };

            // After the arrow, before the text.
            AddChildAt(m_icon, 1);
        }

        m_icon.Displayed = true;

        // The same source is not loaded again.
        m_icon.Source = source;
        if (m_iconClass != iconClass)
        {
            if (m_iconClass.Length != 0)
            {
                m_icon.RemoveClass(m_iconClass);
            }

            m_iconClass = iconClass;
            if (m_iconClass.Length != 0)
            {
                m_icon.AddClass(m_iconClass);
            }
        }

        RequestLayout();
    }

    /// Classes the model gives the row, space separated, in place of those it gave before: a
    /// state a sheet styles, such as dimmed or a member of something.
    public void SetRowClasses(string classes)
    {
        if (m_rowClasses == classes)
        {
            return;
        }

        RemoveClasses(m_rowClasses);
        m_rowClasses = classes;
        AddClasses(m_rowClasses);
    }

    public override Float2 MeasureContent(Float2 available)
    {
        float textX = TextStart;
        Float2 text = m_label.Measure(new LayoutConstraints
        {
            Min = new Float2(0.0f, 0.0f),
            Max = new Float2(Diligent.Core.Math.Max(0.0f, available.X - textX), LayoutConstraints.Unbounded),
            PercentBase = new Float2(-1.0f, -1.0f),
            ExactWidth = false,
            ExactHeight = false,
        });

        return new Float2(textX + text.X,
            Diligent.Core.Math.Max(Diligent.Core.Math.Max(text.Y, m_arrowSize), m_iconSize));
    }

    public override void OnLayout()
    {
        // Indented from the inline start, the arrow before the text.
        Rect box = ContentBounds;
        bool rtl = IsRightToLeft;
        m_arrow.Arrange(Rect.MirroredIn(
            new Rect(box.X + m_indent, box.Y, m_arrowSize, box.Height), box, rtl));

        if ((m_icon != null) && (m_iconSize > 0.0f))
        {
            float top = box.Y + ((box.Height - m_iconSize) * 0.5f);
            m_icon.Arrange(Rect.MirroredIn(
                new Rect(box.X + m_indent + m_arrowSize + 2.0f, top, m_iconSize, m_iconSize),
                box, rtl));
        }

        float textX = TextStart;
        m_label.Arrange(Rect.MirroredIn(
            new Rect(box.X + textX, box.Y, Diligent.Core.Math.Max(0.0f, box.Width - textX - 2.0f), box.Height),
            box, rtl));
    }

    protected override void OnTextStyleChange() => ShareTextStyle(m_label);

    /// Where its text starts: after the indent, the arrow's column and its icon with a gap.
    private float TextStart =>
        m_indent + m_arrowSize + 2.0f + ((m_iconSize > 0.0f) ? m_iconSize + IconGap : 0.0f);
}

/// A node of a tree written in markup: its text, whether it starts open, and its children.
[GuiReflect(true)]
public partial class TreeItem : UIWidget
{
    public TreeItem()
    {
        Tag = "treeitem";

        // Data, not drawn.
        Displayed = false;
    }

    [GuiProperty]
    public string Text { get; set; } = string.Empty;

    /// Its icon: an image's source, and a class on it a sheet styles.
    [GuiProperty("icon")]
    public string Icon { get; set; } = string.Empty;

    [GuiProperty("icon-class")]
    public string IconClass { get; set; } = string.Empty;

    [GuiProperty("expanded")]
    public bool Expanded { get; set; }

    public override bool SetMarkupAttribute(ReadOnlySpan<char> name,
        ReadOnlySpan<char> value)
    {
        if (!name.Equals("text", StringComparison.Ordinal))
        {
            return base.SetMarkupAttribute(name, value);
        }

        Text = value.ToString();
        return true;
    }
}

[GuiReflect(true)]
public partial class TreeView : ItemView
{
    private partial struct FlatEntry
    {
        public FlatEntry(ModelIndex index, ItemId id, int depth, bool hasChildren)
        {
            Index = index;
            Id = id;
            Depth = depth;
            HasChildren = hasChildren;
        }

        public ModelIndex Index { get; }

        public ItemId Id { get; }

        public int Depth { get; }

        public bool HasChildren { get; }
    }

    /// The open nodes, in display order.
    private readonly List<FlatEntry> m_flat = [];

    /// The open nodes' ids.
    private readonly HashSet<ItemId> m_expanded = [];

    /// An id's flat item.
    private readonly Dictionary<ItemId, int> m_itemOfId = [];

    private float m_indentWidth = 16.0f;

    /// The widest row bound. See the file comment.
    private float m_widest;

    /// The model it was measured over: compared, never read through.
    private IModel? m_widestOf;

    private float m_arrowSize = 16.0f;

    /// A row's icon's square.
    private float m_iconSize = 16.0f;

    /// Markup's items.
    private TreeModel? m_ownTree;

    /// Where markup's items land, then are taken in.
    private Node? m_markupHost;

    private bool m_adopting;

    public TreeView()
    {
        Tag = "treeview";

        // What a screen reader takes it for.
        AccessRoleName = "tree";

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            TextColor = new Color(0.88f, 0.90f, 0.94f, 1.0f);

            // Sideways too, as a table across its columns. See the file comment on the widest
            // row.
            EditLayoutStyle(s => s.OverflowX = Overflow.Auto);
        }
    }

    /// A level's indent, which a sheet sets as an editor's density asks.
    [GuiProperty("indent-width")]
    public float IndentWidth
    {
        get => m_indentWidth;
        set
        {
            m_indentWidth = Diligent.Core.Math.Max(0.0f, value);
            ItemsChanged();
        }
    }

    /// The column a row keeps for its arrow, the arrow drawn to fit it.
    [GuiProperty("arrow-size")]
    public float ArrowSize
    {
        get => m_arrowSize;
        set
        {
            m_arrowSize = Diligent.Core.Math.Max(0.0f, value);
            ItemsChanged();
        }
    }

    /// A row's icon's square, where the model gives one.
    [GuiProperty("icon-size")]
    public float IconSize
    {
        get => m_iconSize;
        set
        {
            m_iconSize = Diligent.Core.Math.Max(0.0f, value);
            ItemsChanged();
        }
    }

    /// Markup's children are its items, nested TreeItems, made into a model of its own.
    public override Node ChildHost =>
        m_markupHost ??= new MarkupChildHost(AdoptItems);

    public void ExpandItem(int item) => SetExpanded(item, true);

    public void CollapseItem(int item) => SetExpanded(item, false);

    public void ToggleItem(int item) => SetExpanded(item, !IsItemExpanded(item));

    public bool IsItemExpanded(int item) =>
        (item >= 0) && (item < m_flat.Count) && m_expanded.Contains(m_flat[item].Id);

    public int ItemDepth(int item) =>
        ((item >= 0) && (item < m_flat.Count)) ? m_flat[item].Depth : 0;

    /// Expansion by node id, open or not, shown or not.
    public bool IsIdExpanded(ItemId id) => m_expanded.Contains(id);

    public void SetIdExpanded(ItemId id, bool expanded)
    {
        if (expanded)
        {
            m_expanded.Add(id);
        }
        else
        {
            m_expanded.Remove(id);
        }

        Reflatten();
        ItemsChanged();
    }

    protected override int ItemCount() => m_flat.Count;

    protected override ModelIndex ItemToModelIndex(int item) =>
        ((item >= 0) && (item < m_flat.Count)) ? m_flat[item].Index : default;

    protected override ItemId ItemIdAt(int item) =>
        ((item >= 0) && (item < m_flat.Count)) ? m_flat[item].Id : IModel.NoItem;

    protected override int ItemOfId(ItemId id) =>
        m_itemOfId.TryGetValue(id, out int item) ? item : -1;

    protected override bool IsFlat => false;

    protected override string RowTag => "treerow";

    /// A drag resting on a closed node opens it.
    protected override bool OnDragHoverOpen(Float2 local)
    {
        int item = ItemAt(ConvertToWorldSpace(local));
        if ((item < 0) || !m_flat[item].HasChildren || IsItemExpanded(item))
        {
            return false;
        }

        ExpandItem(item);
        return true;
    }

    protected override void OnModelChanged() => Reflatten();

    protected override Node CreateContent(uint type)
    {
        TreeRowContent content = new TreeRowContent();
        content.Arrow.SetOnClicked(() =>
        {
            if (content.Parent is ItemRow row)
            {
                ToggleItem(row.ItemIndex);
            }
        });

        return content;
    }

    protected override void BindContent(Node content, int item, ModelIndex index)
    {
        ArgumentNullException.ThrowIfNull(content);

        FlatEntry entry = m_flat[item];
        TreeRowContent row = (TreeRowContent)content;

        StringBuilder text = new StringBuilder();
        Model!.Data(index).AppendTo(text);
        row.Label.Text = text.ToString();

        StringBuilder icon = new StringBuilder();
        Model.Data(index, ModelRole.Icon).AppendTo(icon);
        StringBuilder iconClass = new StringBuilder();
        Model.Data(index, ModelRole.IconClass).AppendTo(iconClass);
        row.SetIcon(icon.ToString(), iconClass.ToString(), m_iconSize);

        StringBuilder rowClasses = new StringBuilder();
        Model.Data(index, ModelRole.RowClass).AppendTo(rowClasses);
        row.SetRowClasses(rowClasses.ToString());

        row.Configure(entry.Depth * m_indentWidth, m_arrowSize, entry.HasChildren,
            m_expanded.Contains(entry.Id));
        NoteRowWidth(content);
    }

    /// Rows as wide as the widest one bound, or the view when it is wider. See the file comment.
    protected override float RowWidth(float width) => Diligent.Core.Math.Max(width, m_widest);

    /// The rows in view measured again once placed. See the file comment.
    protected override void OnLayoutDecorations()
    {
        foreach (ItemRow row in LiveRows)
        {
            NoteRowWidth(row);
        }
    }

    /// The arrow toward the inline end opens a node, or on an open one goes to its first child;
    /// toward the start it closes an open one, or goes to its parent.
    protected override bool OnExtraKey(KeyCode key, uint modifiers)
    {
        int item = CurrentItem;
        if ((modifiers != 0) || (item < 0) || (item >= m_flat.Count))
        {
            return false;
        }

        FlatEntry entry = m_flat[item];
        int along = InlineStep(key);

        if ((along > 0) && entry.HasChildren)
        {
            if (!IsItemExpanded(item))
            {
                ExpandItem(item);
            }
            else
            {
                SelectByUser(item + 1, 0);
                ScrollToItem(item + 1);
            }

            return true;
        }

        if (along < 0)
        {
            if (entry.HasChildren && IsItemExpanded(item))
            {
                CollapseItem(item);
                return true;
            }

            int parent = ParentItem(item);
            if (parent >= 0)
            {
                SelectByUser(parent, 0);
                ScrollToItem(parent);
                return true;
            }
        }

        return false;
    }

    private void AdoptItems(Node host)
    {
        if (m_adopting)
        {
            return;
        }

        m_adopting = true;
        m_ownTree ??= new TreeModel();
        while (host.ChildCount != 0)
        {
            Node child = host.GetChildAt(0)!;
            host.RemoveChild(child);
            if (child is TreeItem item)
            {
                AddItem(item, TreeModel.Root);
            }
        }

        m_adopting = false;
        if (Model != m_ownTree)
        {
            Model = m_ownTree;
        }

        Reflatten();
        ItemsChanged();
    }

    private void AddItem(TreeItem item, int parent)
    {
        int id = m_ownTree!.AddNode(parent, item.Text);
        if (item.Icon.Length != 0)
        {
            m_ownTree.SetIcon(id, item.Icon, item.IconClass);
        }

        if (item.Expanded)
        {
            m_expanded.Add((ItemId)id);
        }

        for (int i = 0; i < item.ChildCount; i++)
        {
            if (item.GetChildAt(i) is TreeItem child)
            {
                AddItem(child, id);
            }
        }
    }

    private void SetExpanded(int item, bool expanded)
    {
        if ((item < 0) || (item >= m_flat.Count))
        {
            return;
        }

        ItemId id = m_flat[item].Id;
        if (expanded == m_expanded.Contains(id))
        {
            return;
        }

        if (expanded)
        {
            m_expanded.Add(id);
        }
        else
        {
            // Closing a node that holds the keyboard's row moves it, selected, to the node.
            int current = CurrentItem;
            bool holdsCurrent = (current > item) && IsUnder(current, item);
            m_expanded.Remove(id);
            if (holdsCurrent)
            {
                SelectedItem = item;
            }
        }

        Reflatten();
        ItemsChanged();
    }

    /// Whether flat item `item` lies under flat item `ancestor`.
    private bool IsUnder(int item, int ancestor)
    {
        int depth = m_flat[ancestor].Depth;
        for (int i = ancestor + 1; i < m_flat.Count; i++)
        {
            if (m_flat[i].Depth <= depth)
            {
                return false;
            }

            if (i == item)
            {
                return true;
            }
        }

        return false;
    }

    private int ParentItem(int item)
    {
        int depth = m_flat[item].Depth;
        for (int i = item - 1; i >= 0; i--)
        {
            if (m_flat[i].Depth < depth)
            {
                return i;
            }
        }

        return -1;
    }

    /// The widest row bound so far, kept while the model is the same one. See the file comment.
    private void NoteRowWidth(Node content)
    {
        if (!ReferenceEquals(Model, m_widestOf))
        {
            m_widestOf = Model;
            m_widest = 0.0f;
        }

        // The row's own padding too.
        Node row = (content is ItemRow) ? content : (content.Parent ?? content);
        float width = row.Measure(new LayoutConstraints()).X;
        if (width > m_widest + 0.5f)
        {
            m_widest = width;
            RequestLayout();
        }
    }

    private void Reflatten()
    {
        m_flat.Clear();
        m_itemOfId.Clear();
        if (Model != null)
        {
            // new, not default: a DEFAULTED struct skips its field initializers, so
            // default(ModelIndex) has Row 0 and reads as VALID. Flattening from it took the first
            // node's children for the whole tree, and a drag resting on a closed node found no
            // children to open.
            FlattenLevel(new ModelIndex(), 0);
        }
    }

    private void FlattenLevel(ModelIndex parent, int depth)
    {
        IModel model = Model!;
        int rows = model.RowCount(parent);
        for (int r = 0; r < rows; r++)
        {
            ModelIndex index = model.Index(r, 0, parent);
            ItemId id = model.IdOf(index);
            bool hasChildren = model.HasChildren(index);
            m_itemOfId[id] = m_flat.Count;
            m_flat.Add(new FlatEntry(index, id, depth, hasChildren));
            if (hasChildren && m_expanded.Contains(id))
            {
                FlattenLevel(index, depth + 1);
            }
        }
    }
}
