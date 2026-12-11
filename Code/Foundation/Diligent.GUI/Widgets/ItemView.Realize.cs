using System.Collections.Generic;
using Diligent.Core;
using ItemId = System.UInt64;

namespace Diligent.GUI;

// Realisation: which rows exist, what they show, and where they sit.
//
// THE ROWS IN VIEW AND ONE PAST EACH EDGE are realised; the rest are pooled. One past each edge is
// deliberate: it means a scroll of a few pixels does not have to build a row before it can draw
// one, and it is why the loop starts a row early and stops a row late.
//
// ROWS LEAVING THE VIEW ARE RELEASED BEFORE THE NEW ONES ARE TAKEN, so the rows coming in reuse
// them rather than building fresh ones. Getting that order wrong does not break anything visible;
// it just makes every scroll allocate.
//
// THE SURVIVORS ARE FOUND BY ID, NOT BY ASKING EACH ROW. The Beef's comment says why: looking up
// an id's row is a search through a list, so doing it per row is quadratic. It gathers the ids in
// range once and keeps the rows holding one of them.
//
// IT PASSES UP TO THREE TIMES, and this is the subtle part. A row above the scroll anchor that
// measures differently from its estimate moves everything below it, including the anchor, so the
// offset is put back where it was and the rows are taken again. Three passes settle it in
// practice; a fling or a smooth scroll breaks out early, because there the offset is MEANT to be
// moving and chasing the anchor would fight it.
//
// AN UNSTYLED ROW KEEPS ITS ESTIMATE rather than its measurement. A row just made, or whose
// template attributes were just written, often measures zero because it has no font yet, and rows
// of no height all start at the same offset, so the view would scroll to the last of them. So a
// measurement is only recorded as MEASURED when nothing in the row is still style-dirty.
//
// HOLD AND LETGO ARE GONE. The Beef had two helpers whose whole bodies were AddRef and ReleaseRef
// over a list of rows, so that a row moving between the live list and a pool could not be freed
// in between. The collector covers that, and TakeLive is now the list swap it always was.

public abstract partial class ItemView
{
    /// Where an item starts, down the content.
    private float ItemTop(int item) =>
        (m_layout == ItemLayout.Grid)
            ? (item / Across) * m_cellSize.Y
            : m_heights.Top(item);

    private float ItemHeight(int item) =>
        (m_layout == ItemLayout.Grid) ? m_cellSize.Y : m_heights.At(item);

    /// How tall all the items are together.
    private float ContentHeight
    {
        get
        {
            if (m_layout == ItemLayout.Grid)
            {
                int across = Across;
                return ((ItemCount() + across - 1) / across) * m_cellSize.Y;
            }

            return m_heights.Total;
        }
    }

    private float RowEstimate => (m_rowHeight > 0.0f) ? m_rowHeight : m_estimate;

    private int GridColumns(float width) =>
        (m_layout == ItemLayout.Grid)
            ? Math.Max(1, (int)(width / m_cellSize.X))
            : 1;

    private uint RowTypeOfItem(int item) =>
        (m_factory.TypeOf != null) ? m_factory.TypeOf(ItemToModelIndex(item)) : 0;

    /// Whether anything in `node`'s tree is still waiting for a style pass. See the file comment
    /// on why an unstyled row keeps its estimate.
    private static bool StylePending(Node node)
    {
        if (node.IsStyleDirty)
        {
            return true;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            if (StylePending(node.GetChildAt(i)!))
            {
                return true;
            }
        }

        return false;
    }

    /// `next`'s rows become the live ones.
    private void TakeLive(List<ItemRow> next)
    {
        m_live.Clear();
        m_live.AddRange(next);
        next.Clear();
    }

    /// The rows in view, and one past each edge, realised, measured and placed; the scroll
    /// anchor kept where it was when rows above it measured differently from their estimate.
    private void Realize()
    {
        if (m_realizing)
        {
            return;
        }

        if (m_layout == ItemLayout.Grid)
        {
            RealizeGrid();
            return;
        }

        m_realizing = true;
        Rect box = ContentBounds;
        float inset = ContentTopInset;
        float width = RowWidth(box.Width);
        int count = ItemCount();
        if (m_heights.Count != count)
        {
            m_heights.Reset(count, RowEstimate);
        }

        bool measured = m_rowHeight <= 0.0f;
        LayoutConstraints across = new LayoutConstraints
        {
            Min = new Float2(width, 0.0f),
            Max = new Float2(width, LayoutConstraints.Unbounded),
            PercentBase = new Float2(width, -1.0f),
            ExactWidth = false,
            ExactHeight = false,
        };

        // See the file comment on the three passes.
        for (int pass = 0; pass < 3; pass++)
        {
            float top = ScrollOffset.Y;
            float bottom = top + Math.Max(0.0f, box.Height - inset);
            List<ItemRow> next = [];
            int first = (count > 0) ? m_heights.Find(top) : 0;
            if (first > 0)
            {
                // One above the view.
                first--;
            }

            // The rows leaving the view go back to their pools first, so those coming in take
            // them rather than new ones, judged by the heights as they stand.
            {
                int last = first;
                while ((last < count) && (m_heights.Top(last) < bottom))
                {
                    last++;
                }

                // By the ids in range, not each row's lookup: an id's row is a search in a list.
                List<ItemId> inRange = [];
                for (int i = first; (count > 0) && (i <= Math.Min(last, count - 1)); i++)
                {
                    inRange.Add(ItemIdAt(i));
                }

                List<ItemRow> kept = [];
                foreach (ItemRow row in m_live)
                {
                    bool stays = false;
                    foreach (ItemId id in inRange)
                    {
                        stays = stays || (id == row.ItemId);
                    }

                    if (stays)
                    {
                        kept.Add(row);
                    }
                    else
                    {
                        ReleaseRow(row);
                    }
                }

                TakeLive(kept);
            }

            foreach (ItemRow row in m_live)
            {
                row.IsTaken = false;
            }

            if (count > 0)
            {
                bool pastEnd = false;
                for (int i = first; (i < count) && !pastEnd; i++)
                {
                    // One below the view.
                    pastEnd = m_heights.Top(i) >= bottom;
                    ItemRow row = TakeRow(i, next);

                    if (measured && !m_heights.IsMeasured(i))
                    {
                        bool pending = StylePending(row);
                        float height = row.Measure(across).Y;
                        if (!pending || (height > 0.0f))
                        {
                            m_heights.Set(i, height, !pending);
                        }
                    }
                }
            }

            foreach (ItemRow row in m_live)
            {
                if (!row.IsTaken)
                {
                    ReleaseRow(row);
                }
            }

            TakeLive(next);
            foreach (ItemRow row in m_live)
            {
                row.IsTaken = false;
            }

            SetScrollExtent(new Float2(width, inset + m_heights.Total));

            // The new range moved the offset, as for a scroll aimed before a layout and clamped
            // now: the rows are taken again where it is, since the scroll it reports is not
            // heard here.
            if (Math.Abs(ScrollOffset.Y - top) >= 0.5f)
            {
                UpdateScrollAnchor();
                continue;
            }

            if (IsFlinging || IsSmoothScrolling || (m_scrollAnchor >= count))
            {
                break;
            }

            float want = m_heights.Top(m_scrollAnchor) + m_scrollAnchorDelta;
            if ((Math.Abs(want - ScrollOffset.Y) < 0.5f) || (ScrollRange.Y < want - 0.5f))
            {
                break;
            }

            ApplyScrollOffset(new Float2(ScrollOffset.X, want));
        }

        foreach (ItemRow row in m_live)
        {
            int i = row.ItemIndex;
            row.Arrange(new Rect(RowLeft(box, width), box.Y + inset + m_heights.Top(i), width,
                m_heights.At(i)));
        }

        m_realizing = false;
    }

    /// A grid's cells in view, and a line past each edge, at the cell size, stretched across.
    ///
    /// NO ANCHOR AND NO PASSES, unlike the list above: every cell is the same height, so nothing
    /// a realisation measures can move anything else, and one pass settles it.
    private void RealizeGrid()
    {
        m_realizing = true;
        Rect box = ContentBounds;
        float inset = ContentTopInset;
        int count = ItemCount();
        int across = GridColumns(box.Width);
        float cellW = box.Width / across;
        float top = ScrollOffset.Y;
        float bottom = top + Math.Max(0.0f, box.Height - inset);
        int firstLine = Math.Max(0, (int)(top / m_cellSize.Y) - 1);
        int lastLine = (int)(bottom / m_cellSize.Y) + 1;
        int first = Math.Min(count, firstLine * across);
        int last = Math.Min(count, (lastLine + 1) * across);

        List<ItemId> inRange = [];
        for (int i = first; i < last; i++)
        {
            inRange.Add(ItemIdAt(i));
        }

        List<ItemRow> kept = [];
        foreach (ItemRow row in m_live)
        {
            bool stays = false;
            foreach (ItemId id in inRange)
            {
                stays = stays || (id == row.ItemId);
            }

            if (stays)
            {
                kept.Add(row);
            }
            else
            {
                ReleaseRow(row);
            }
        }

        TakeLive(kept);
        foreach (ItemRow row in m_live)
        {
            row.IsTaken = false;
        }

        List<ItemRow> next = [];
        for (int i = first; i < last; i++)
        {
            TakeRow(i, next);
        }

        // A row kept for its item but not taken, because the item's row type changed, goes back
        // too.
        foreach (ItemRow row in m_live)
        {
            if (!row.IsTaken)
            {
                ReleaseRow(row);
            }
        }

        TakeLive(next);
        foreach (ItemRow row in m_live)
        {
            row.IsTaken = false;
            int i = row.ItemIndex;
            row.Arrange(CellBounds(box, i, across, cellW,
                box.Y + inset + ((i / across) * m_cellSize.Y), m_cellSize.Y));
        }

        SetScrollExtent(new Float2(box.Width, inset + ContentHeight));
        m_realizing = false;
    }
}
