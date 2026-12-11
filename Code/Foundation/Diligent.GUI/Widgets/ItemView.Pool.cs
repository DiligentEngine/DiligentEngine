using System.Collections.Generic;
using ItemId = System.UInt64;

namespace Diligent.GUI;

// Row pooling, and the scroll anchor that keeps the view still while rows measure.
//
// A ROW IS LOOKED FOR IN THREE PLACES, in this order: among the live rows showing the same id AND
// the same type, then in the pool for that type, then made. The type has to match on the first
// test because a row's content is built once for its type and only rebound after: a row built for
// a section header cannot show an ordinary item, however right its id looks.
//
// A RELEASED ROW FORGETS ITS ITEM but keeps its content. That is the point of the pool: the
// content is the expensive part, and the next item of the same type reuses it with a rebind.
//
// RELEASING THE ROW BEING EDITED COMMITS THE EDIT, rather than cancelling it. The Beef's comment
// says why: the row scrolled out of view, and what the reader typed should not be thrown away
// because the list moved under them.
//
// THE SCROLL ANCHOR IS AN ITEM PLUS AN OFFSET INTO IT, not a pixel position. Rows above the view
// get their real heights as they are realised, which moves every pixel offset below them; the
// anchor survives that because the item it names does not move. A grid needs none, since its
// cells never change height.

public abstract partial class ItemView
{
    /// The row showing `item`, taken from the live rows, the pool, or made; added to `next`.
    private ItemRow TakeRow(int item, List<ItemRow> next)
    {
        ItemId id = ItemIdAt(item);
        uint type = RowTypeOfItem(item);

        ItemRow? row = null;
        foreach (ItemRow live in m_live)
        {
            if (!live.IsTaken && (live.ItemId == id) && (live.RowType == type))
            {
                row = live;
                break;
            }
        }

        if (row == null)
        {
            Pool pool = PoolOf(type);
            if (pool.Rows.Count != 0)
            {
                row = pool.Rows[^1];
                pool.Rows.RemoveAt(pool.Rows.Count - 1);
                next.Add(row);
            }
            else
            {
                ItemRow made = new ItemRow(this);
                Node? content = (m_factory.Create != null)
                    ? m_factory.Create(type)
                    : CreateContent(type);
                made.Bind(content, -1, IModel.NoItem, type);
                if (content != null)
                {
                    made.AddChild(content);
                }

                ShareTextStyle(made);
                AddChild(made);
                row = made;
                next.Add(made);
            }

            row.IsDirty = true;
            row.Bind(row.Content, row.ItemIndex, id, row.RowType);
        }
        else
        {
            next.Add(row);
        }

        row.IsTaken = true;
        row.Bind(row.Content, item, row.ItemId, row.RowType);

        if (row.IsDirty)
        {
            ModelIndex index = ItemToModelIndex(item);
            if (row.Content != null)
            {
                if (m_factory.Bind != null)
                {
                    m_factory.Bind(row.Content, index);
                }
                else
                {
                    BindContent(row.Content, item, index);
                }
            }

            row.IsDirty = false;
        }

        row.Displayed = true;
        row.SetSelectedState(IsIdSelected(id));
        return row;
    }

    /// Puts `row` back in its pool: unseen, forgetting its item, keeping its content.
    private void ReleaseRow(ItemRow row)
    {
        if (m_editing && (row.ItemId == m_editId))
        {
            // Scrolled away: what was typed is kept.
            EndEdit(true);
        }

        row.Displayed = false;
        row.Bind(row.Content, -1, IModel.NoItem, row.RowType);
        PoolOf(row.RowType).Rows.Add(row);
    }

    internal Pool PoolOf(uint type)
    {
        foreach (Pool pool in m_pools)
        {
            if (pool.Type == type)
            {
                return pool;
            }
        }

        Pool made = new Pool { Type = type };
        m_pools.Add(made);
        return made;
    }

    /// Every row goes, live and pooled: the factory or the templates changed, so no content it
    /// built is good any more.
    private void DropRows()
    {
        ForEachRow(row => row.RemoveFromParent());
        m_live.Clear();
        m_pools.Clear();
    }

    private void ResetScrollAnchor()
    {
        m_scrollAnchor = 0;
        m_scrollAnchorDelta = 0.0f;
    }

    private void UpdateScrollAnchor()
    {
        if (m_layout == ItemLayout.Grid)
        {
            // A grid's cells do not change height.
            return;
        }

        float y = ScrollOffset.Y;
        m_scrollAnchor = m_heights.Find(y);
        m_scrollAnchorDelta = y - m_heights.Top(m_scrollAnchor);
    }

    private void ClampScrollAnchor()
    {
        if (m_scrollAnchor >= ItemCount())
        {
            ResetScrollAnchor();
        }
    }
}
