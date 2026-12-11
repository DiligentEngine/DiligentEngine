using Diligent.Core;
using System.Collections.Generic;

namespace Diligent.GUI;

// Row heights in a sum tree, which is a Fenwick tree: the offset of a row and the row at an
// offset in logarithmic time, a height changed in logarithmic time, and inserts or removals
// rebuilding it in linear time.
//
// WHY A SUM TREE AT ALL: an item view scrolled to row fifty thousand has to know where that row
// starts without adding up fifty thousand heights, and a row whose height is measured when it is
// realised has to change that total without touching the rows after it. A flat array of offsets
// gives the first and not the second; a flat array of heights gives the second and not the first.
//
// THE TREE IS 1-BASED and the heights are 0-based, which is the usual Fenwick arrangement and the
// source of every off-by-one in this kind of code. `mTree[k]` holds the sum of a block ending at
// row k, so Top(i) walks DOWN from i stripping the lowest set bit, and Set walks UP from i+1
// adding it.
//
// INSERTS AND REMOVALS REBUILD RATHER THAN PATCH. They are linear either way, since the heights
// list itself has to shift, so there is nothing to win by patching the tree in place.
//
// MEASURED IS KEPT BESIDE THE HEIGHT, not folded into it: an estimated height and a measured one
// are the same number to the tree, and the view needs to know which rows it still has to measure.

/// Row heights in a sum tree.
public partial class RowHeights
{
    private readonly List<float> m_heights = [];
    private readonly List<bool> m_measured = [];

    /// 1-based.
    private readonly List<float> m_tree = [];

    private int m_highBit = 1;

    public int Count => m_heights.Count;

    public float Total => Top(m_heights.Count);

    public void Reset(int count, float estimate)
    {
        m_heights.Clear();
        m_measured.Clear();
        for (int i = 0; i < count; i++)
        {
            m_heights.Add(estimate);
            m_measured.Add(false);
        }

        Rebuild();
    }

    public void Insert(int at, int count, float estimate)
    {
        at = Math.Min(at, m_heights.Count);
        for (int i = 0; i < count; i++)
        {
            m_heights.Insert(at, estimate);
            m_measured.Insert(at, false);
        }

        Rebuild();
    }

    public void Remove(int at, int count)
    {
        for (int i = 0; (i < count) && (at < m_heights.Count); i++)
        {
            m_heights.RemoveAt(at);
            m_measured.RemoveAt(at);
        }

        Rebuild();
    }

    /// `count` rows from `first` now start at `to`, in the order after the move.
    public void Move(int first, int count, int to)
    {
        List<float> heights = [];
        List<bool> measured = [];
        for (int i = 0; (i < count) && (first < m_heights.Count); i++)
        {
            heights.Add(m_heights[first]);
            measured.Add(m_measured[first]);
            m_heights.RemoveAt(first);
            m_measured.RemoveAt(first);
        }

        to = Math.Min(to, m_heights.Count);
        for (int i = 0; i < heights.Count; i++)
        {
            m_heights.Insert(to + i, heights[i]);
            m_measured.Insert(to + i, measured[i]);
        }

        Rebuild();
    }

    public float At(int i) => ((i >= 0) && (i < m_heights.Count)) ? m_heights[i] : 0.0f;

    public bool IsMeasured(int i) => (i >= 0) && (i < m_measured.Count) && m_measured[i];

    /// Sets a row's height, which stays until Unmeasure when measured; true when it changed.
    public bool Set(int i, float height, bool measured = true)
    {
        if ((i < 0) || (i >= m_heights.Count))
        {
            return false;
        }

        m_measured[i] = measured;
        float delta = height - m_heights[i];
        if (delta == 0.0f)
        {
            return false;
        }

        m_heights[i] = height;
        for (int k = i + 1; k <= m_heights.Count; k += k & (~k + 1))
        {
            m_tree[k] += delta;
        }

        return true;
    }

    public void Unmeasure(int i)
    {
        if ((i >= 0) && (i < m_measured.Count))
        {
            m_measured[i] = false;
        }
    }

    /// Where row `i` starts: the sum of the heights before it.
    public float Top(int i)
    {
        float sum = 0.0f;
        for (int k = Math.Min(Math.Max(i, 0), m_heights.Count); k > 0; k -= k & (~k + 1))
        {
            sum += m_tree[k];
        }

        return sum;
    }

    /// The row at offset `y`: the last row past the end, and 0 when there are none.
    public int Find(float y)
    {
        int n = m_heights.Count;
        if (n == 0)
        {
            return 0;
        }

        int pos = 0;
        for (int step = m_highBit; step > 0; step >>= 1)
        {
            if ((pos + step <= n) && (m_tree[pos + step] <= y))
            {
                pos += step;
                y -= m_tree[pos];
            }
        }

        return Math.Min(pos, n - 1);
    }

    private void Rebuild()
    {
        int n = m_heights.Count;
        m_tree.Clear();
        for (int i = 0; i <= n; i++)
        {
            m_tree.Add(0.0f);
        }

        for (int i = 1; i <= n; i++)
        {
            m_tree[i] += m_heights[i - 1];
            int parent = i + (i & (~i + 1));
            if (parent <= n)
            {
                m_tree[parent] += m_tree[i];
            }
        }

        m_highBit = 1;
        while (m_highBit * 2 <= n)
        {
            m_highBit *= 2;
        }
    }
}

/// A native row factory: a row's content made once per pooled row of a type, and filled for each
/// item it shows.
public partial class RowFactory
{
    /// The row type an item takes; null means one type, and each type has its own pool.
    public RowTypeOf? TypeOf { get; set; }

    /// A row's content of a type.
    public RowCreate? Create { get; set; }

    public RowBind? Bind { get; set; }
}

/// Which row type an item takes.
public delegate uint RowTypeOf(ModelIndex index);

/// Makes a row's content of a type.
public delegate Node RowCreate(uint type);

/// Fills a row's content for the item it shows.
public delegate void RowBind(Node content, ModelIndex index);
