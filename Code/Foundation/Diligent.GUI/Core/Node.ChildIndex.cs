using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// Where each child's drawing reaches, so a container with many of them can answer "which of these
// could touch this area" without asking every one. A long column visited thousands of children
// only to cull them; this turns that into two binary searches.
//
// HOW IT WORKS, because the two searches are not obvious. The children are sorted by where they
// START along whichever axis they spread on, and Reach[j] holds the farthest END among the first
// j+1 of them. Anything that could touch an area must start at or before the area's far edge,
// which is a prefix of that order and the first search; and within that prefix, everything before
// the point where the running reach first touches the near edge cannot touch the area at all,
// which is the second. What is left is a window, and only those are tested properly.
//
// THE REACH ARRAY IS WHY THE ORDER MUST BE BY START and the sort must be stable in effect: it is a
// running maximum over that exact order, so a different order makes every Reach entry a lie.

public partial class Node
{
    /// The number of children past which a container keeps an index instead of asking each child.
    public const int IndexedChildren = 32;

    private bool m_stacked;
    private uint m_childIndexBuilds;

    /// Whether any child sets a z-index, so paint order is not child order.
    ///
    /// KEPT until the children or one's z-index change. The Beef recorded why, and it is a
    /// measurement: asked on every draw and every hit test, reading each child cost more on a long
    /// column than drawing what showed.
    public bool HasStackedChildren
    {
        get
        {
            if (!m_stackedKnown)
            {
                m_stacked = false;
                foreach (Node child in m_children)
                {
                    m_stacked = m_stacked || (child.m_layoutStyle.ZIndex != 0);
                }

                m_stackedKnown = true;
            }

            return m_stacked;
        }
    }

    /// How many times its index of its children was built, which the tests and the inspector
    /// read: once, then again only when something moved.
    public uint ChildIndexBuilds => m_childIndexBuilds;

    /// Its children in paint order: by z-index, which is CSS's among siblings, then as they stand.
    public void ChildrenInPaintOrder(List<Node> outOrder)
    {
        ArgumentNullException.ThrowIfNull(outOrder);

        outOrder.Clear();
        foreach (Node child in m_children)
        {
            outOrder.Add(child);
        }

        // An insertion sort: stable, and sibling lists are short.
        for (int i = 1; i < outOrder.Count; i++)
        {
            for (int j = i;
                (j > 0) && (outOrder[j].m_layoutStyle.ZIndex < outOrder[j - 1].m_layoutStyle.ZIndex);
                j--)
            {
                (outOrder[j - 1], outOrder[j]) = (outOrder[j], outOrder[j - 1]);
            }
        }
    }

    /// The children whose drawing could touch `area`, in this node's children's space.
    public void ChildrenReaching(Rect area, List<Node> outNodes)
    {
        ArgumentNullException.ThrowIfNull(outNodes);

        RefreshChildIndex();
        ChildIndex index = m_childIndex!;
        bool vertical = index.Vertical;
        float lo = vertical ? area.Y : area.X;
        float hi = vertical ? area.Bottom : area.Right;
        int n = index.Order.Count;

        // Those starting at or before the area's far edge: a prefix of the order.
        int last;
        {
            int a = 0;
            int b = n;
            while (a < b)
            {
                int mid = (a + b) / 2;
                Rect r = index.Rects[(int)index.Order[mid]];
                if ((vertical ? r.Y : r.X) <= hi)
                {
                    a = mid + 1;
                }
                else
                {
                    b = mid;
                }
            }

            last = a;
        }

        // And of those, the ones from where the farthest reach so far gets to the near edge.
        int first;
        {
            int a = 0;
            int b = last;
            while (a < b)
            {
                int mid = (a + b) / 2;
                if (index.Reach[mid] < lo)
                {
                    a = mid + 1;
                }
                else
                {
                    b = mid;
                }
            }

            first = a;
        }

        List<uint> picked = [];
        for (int j = first; j < last; j++)
        {
            uint i = index.Order[j];
            Rect r = index.Rects[(int)i];
            if ((r.X <= area.Right) && (area.X <= r.Right)
                && (r.Y <= area.Bottom) && (area.Y <= r.Bottom))
            {
                picked.Add(i);
            }
        }

        // Few, and nearly in order already.
        picked.Sort();
        foreach (uint i in picked)
        {
            outNodes.Add(m_children[(int)i]);
        }
    }

    private void RefreshChildIndex()
    {
        m_childIndex ??= new ChildIndex();
        ChildIndex index = m_childIndex;
        int n = m_children.Count;
        bool moved = false;

        if (!index.Built || m_childIndexAll || (index.Rects.Count != n))
        {
            moved = !index.Built || (index.Rects.Count != n);
            Resize(index.Rects, n);
            for (int i = 0; i < n; i++)
            {
                Node c = m_children[i];
                Rect r = c.Transform.TransformRect(c.SubtreeInk);
                moved = moved || (index.Rects[i] != r);
                index.Rects[i] = r;
            }
        }
        else
        {
            foreach (Node child in m_changedChildren)
            {
                int i = GetChildIndex(child);
                if (i == InvalidIndex)
                {
                    continue;
                }

                Rect r = child.Transform.TransformRect(child.SubtreeInk);
                moved = moved || (index.Rects[i] != r);
                index.Rects[i] = r;
            }
        }

        m_childIndexAll = false;
        m_changedChildren.Clear();
        if (!moved)
        {
            return;
        }

        // The axis they spread along more, a column's or a row's, and the bounds of them all.
        float minX = 0.0f;
        float maxX = 0.0f;
        float minY = 0.0f;
        float maxY = 0.0f;
        for (int i = 0; i < n; i++)
        {
            Rect r = index.Rects[i];
            minX = (i == 0) ? r.X : MathF.Min(minX, r.X);
            maxX = (i == 0) ? r.X : MathF.Max(maxX, r.X);
            minY = (i == 0) ? r.Y : MathF.Min(minY, r.Y);
            maxY = (i == 0) ? r.Y : MathF.Max(maxY, r.Y);
            index.Bounds = (i == 0) ? r : Rect.Union(index.Bounds, r);
        }

        index.Vertical = (maxY - minY) >= (maxX - minX);
        bool vertical = index.Vertical;

        // Ordered by start: a merge sort, as children placed anywhere may come in any order.
        Resize(index.Order, n);
        for (int i = 0; i < n; i++)
        {
            index.Order[i] = (uint)i;
        }

        List<uint> scratch = [];
        Resize(scratch, n);
        for (int width = 1; width < n; width *= 2)
        {
            for (int low = 0; low < n; low += 2 * width)
            {
                int mid = System.Math.Min(low + width, n);
                int high = System.Math.Min(low + (2 * width), n);
                int a = low;
                int b = mid;
                int k = low;
                while ((a < mid) && (b < high))
                {
                    scratch[k++] = (StartOf(index, vertical, index.Order[b])
                        < StartOf(index, vertical, index.Order[a]))
                        ? index.Order[b++]
                        : index.Order[a++];
                }

                while (a < mid)
                {
                    scratch[k++] = index.Order[a++];
                }

                while (b < high)
                {
                    scratch[k++] = index.Order[b++];
                }
            }

            (index.Order, scratch) = (scratch, index.Order);
        }

        Resize(index.Reach, n);
        float reach = 0.0f;
        for (int j = 0; j < n; j++)
        {
            Rect r = index.Rects[(int)index.Order[j]];
            float end = vertical ? r.Bottom : r.Right;
            reach = (j == 0) ? end : MathF.Max(reach, end);
            index.Reach[j] = reach;
        }

        index.Built = true;
        m_childIndexBuilds++;
    }

    /// Where a child starts along the index's axis.
    ///
    /// A STATIC METHOD WHERE THE BEEF HAD A LOCAL FUNCTION. Its StartOf closed over `index` and
    /// `vertical`; the merge below calls it four times per comparison, so the capture is worth
    /// avoiding, and a local function cannot be static while it captures.
    private static float StartOf(ChildIndex index, bool vertical, uint i) =>
        vertical ? index.Rects[(int)i].Y : index.Rects[(int)i].X;

    /// Grows or shrinks a list to exactly `n` entries, as Beef's List.Resize does. C# has no such
    /// method, and the index relies on assigning into the slots afterwards.
    private static void Resize<T>(List<T> list, int n)
        where T : struct
    {
        while (list.Count > n)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < n)
        {
            list.Add(default);
        }
    }
}
