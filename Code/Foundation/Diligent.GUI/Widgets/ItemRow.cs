using System.Collections.Generic;
using ItemId = System.UInt64;
using Diligent.Core;

namespace Diligent.GUI;

// One realised row of an item view, and the content a markup template makes for one.
//
// A ROW IS A CONTAINER, NOT THE CONTENT. The view pools rows and the content inside them
// separately: a row of a given type keeps its content across every item it shows, and the view
// only rebinds that content. So a row knows which item it is showing, which id that item has, and
// whether what it shows is stale, and almost nothing else.
//
// THE ID IS KEPT BESIDE THE INDEX because the index is the volatile one. A model that inserts a
// row above this one changes the index and not the id, and the view matches rows to items by id
// when it realises.
//
// IT DRAWS THE SELECTION UNDER ITS CONTENT, through the view's ::selection part, so a theme can
// restyle every row's selection in one rule without the rows knowing anything about it.

/// One realised row: the view's container round a factory's content.
public partial class ItemRow : UIWidget
{
    private readonly ItemView m_view;

    private Node? m_content;
    private int m_item = -1;
    private ItemId m_itemId = IModel.NoItem;
    private uint m_type;
    private bool m_selected;

    /// Its content shows stale data.
    private bool m_dirty = true;

    /// Claimed in this realisation.
    private bool m_taken;

    public ItemRow(ItemView view)
    {
        System.ArgumentNullException.ThrowIfNull(view);

        m_view = view;
        Tag = view.RowTagForRows;
    }

    public int ItemIndex => m_item;

    public ItemId ItemId => m_itemId;

    public uint RowType => m_type;

    public Node? Content => m_content;

    public bool IsSelected => m_selected;

    public override uint WidgetStateFlags =>
        m_selected ? WidgetStates.Selected : WidgetStates.None;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        if (m_selected)
        {
            m_view.GetPartStyle("selection").Draw(ctx, LocalBounds,
                NodeBox.FilledBox(new Color(0.18f, 0.37f, 0.62f, 1.0f), new NodeBox()));
        }
    }

    /// Its content fills it; an editor lies over it where the view says.
    public override void OnLayout()
    {
        Rect box = ContentBounds;
        m_content?.Arrange(box);
        m_view.ArrangeEditorIn(this);
    }

    protected override void OnMouseDown(MouseEvent e) => m_view.RowPressed(this, e);

    protected override void OnMouseClick(MouseEvent e) => m_view.RowClicked(this, e);

    protected override void OnTextStyleChange()
    {
        if (m_content is UINode content)
        {
            ShareTextStyle(content);
        }
    }

    /// The view's: what this row shows now.
    internal void Bind(Node? content, int item, ItemId id, uint type)
    {
        m_content = content;
        m_item = item;
        m_itemId = id;
        m_type = type;
    }

    /// What it shows is stale, so the view rebinds it at the next realisation.
    ///
    /// SETTABLE AND INTERNAL, where the Beef wrote `row.mDirty = true` through its [Friend]
    /// access. A method of the obvious name would have hidden Transformable.MarkDirty, which is
    /// about geometry and nothing to do with this; a property says the same thing and collides
    /// with nothing.
    internal bool IsDirty
    {
        get => m_dirty;
        set => m_dirty = value;
    }

    internal bool IsTaken
    {
        get => m_taken;
        set => m_taken = value;
    }

    internal void SetSelectedState(bool selected)
    {
        if (selected == m_selected)
        {
            return;
        }

        m_selected = selected;
        MarkStyleStateDirty(StateSelected);
        Invalidate();
    }
}

/// A row made from a markup template: the template's tree, and the attributes it fills from the
/// item it shows.
public partial class TemplateRowContent : UIWidget
{
    private readonly List<ItemBinding> m_itemBindings = [];

    public TemplateRowContent() => Tag = "templaterow";

    public List<ItemBinding> Bindings => m_itemBindings;

    /// The template's root fills the row, or a grid's cell, inside its margin.
    public override void OnLayout()
    {
        Rect box = ContentBounds;
        for (int i = 0; i < ChildCount; i++)
        {
            Node child = GetChildAt(i)!;
            Thickness m = child.Margin;
            child.Arrange(new Rect(
                box.X + m.Left,
                box.Y + m.Top,
                Math.Max(0.0f, box.Width - m.TotalHorizontal),
                Math.Max(0.0f, box.Height - m.TotalVertical)));
        }
    }
}
