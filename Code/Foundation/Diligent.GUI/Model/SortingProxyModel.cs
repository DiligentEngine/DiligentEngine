using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// SortingProxyModel: wraps a source model and presents the same columns with the rows reordered by
// a sort column. It is both an IModel, which a view binds to, and an IModelClient of the source,
// so it re-sorts and re-notifies when the source changes. Sorting uses Variant.Compare on the Sort
// role, so numeric columns order by value, and a stable sort keeps equal rows in source order.
//
// Because a table view is a client of this proxy, its column-header click asks the model to Sort,
// which re-sorts and refreshes the view with no view-side changes.
//
// THE DESTRUCTOR IS GONE, AND THAT IS NOT QUITE FREE. The Beef removed itself from the source's
// client list as it was destroyed, so the source never held a dangling client. Nothing dangles
// here, but the retention runs the other way: the SOURCE holds this proxy in its client list, so a
// proxy outlives its last view for as long as its source lives. Setting Source to null unhooks it,
// which is what a caller that wants it gone should do and what the Beef's destructor amounted to.
// No IDisposable, because unhooking is already reachable and nothing else is held.

public partial class SortingProxyModel : IModel, IModelClient
{
    /// Proxy row to source row.
    private readonly List<int> m_rowMap = [];

    /// Not owned: the source outlives the proxy, or is replaced first.
    private IModel? m_source;

    private int m_sortColumn = -1;
    private SortOrder m_order = SortOrder.None;

    public SortingProxyModel()
    {
    }

    public SortingProxyModel(IModel? source) => Source = source;

    /// The model it sorts; setting it re-sorts and resets its views.
    public IModel? Source
    {
        get => m_source;
        set
        {
            m_source?.RemoveClient(this);
            m_source = value;
            m_source?.AddClient(this);
            Rebuild();
            NotifyReset();
        }
    }

    public int SortColumn => m_sortColumn;

    public SortOrder SortOrder => m_order;

    /// Sort by a column in a given order, None restoring source order: the sort capability a
    /// view's header asks for.
    public override bool Sort(int column, SortOrder order)
    {
        m_sortColumn = column;
        m_order = order;
        Rebuild();
        NotifyReset();
        return true;
    }

    /// Header-click behaviour: a new column sorts ascending; the same column toggles between
    /// ascending and descending.
    public void ToggleSort(int column)
    {
        if (m_sortColumn == column)
        {
            m_order = (m_order == SortOrder.Ascending)
                ? SortOrder.Descending
                : SortOrder.Ascending;
        }
        else
        {
            m_sortColumn = column;
            m_order = SortOrder.Ascending;
        }

        Rebuild();
        NotifyReset();
    }

    /// The source row a proxy row maps to; -1 if out of range.
    public int SourceRow(int proxyRow) =>
        ((proxyRow >= 0) && (proxyRow < m_rowMap.Count)) ? m_rowMap[proxyRow] : -1;

    /// The source changed, in any way: re-sort and reset our own views, since a range in the
    /// source lands anywhere in the sorted order. The ranges default to this.
    public void OnModelReset()
    {
        Rebuild();
        NotifyReset();
    }

    public override int RowCount(ModelIndex parent) => parent.IsValid ? 0 : m_rowMap.Count;

    public override int ColumnCount() => (m_source != null) ? m_source.ColumnCount() : 0;

    public override void ColumnName(int column, StringBuilder outText) =>
        m_source?.ColumnName(column, outText);

    public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
    {
        int sourceRow = SourceRow(index.Row);
        if ((m_source == null) || (sourceRow < 0))
        {
            return default;
        }

        return m_source.Data(ModelIndex.Make(sourceRow, index.Column), role);
    }

    /// A row keeps its source row's id, so a view's selection survives a sort.
    public override ulong IdOf(ModelIndex index)
    {
        int sourceRow = SourceRow(index.Row);
        return ((m_source != null) && (sourceRow >= 0))
            ? m_source.IdOf(m_source.Index(sourceRow, index.Column))
            : NoItem;
    }

    public override bool IsEditable(ModelIndex index)
    {
        int sourceRow = SourceRow(index.Row);
        return (m_source != null) && (sourceRow >= 0)
            && m_source.IsEditable(ModelIndex.Make(sourceRow, index.Column));
    }

    public override bool SetData(ModelIndex index, Variant value)
    {
        int sourceRow = SourceRow(index.Row);
        return (m_source != null) && (sourceRow >= 0)
            && m_source.SetData(ModelIndex.Make(sourceRow, index.Column), value);
    }

    private void Rebuild()
    {
        int n = (m_source != null) ? m_source.RowCount() : 0;
        m_rowMap.Clear();
        for (int i = 0; i < n; i++)
        {
            m_rowMap.Add(i);
        }

        if ((m_source != null) && (m_sortColumn >= 0) && (m_order != SortOrder.None))
        {
            StableSort();
        }
    }

    /// A stable insertion sort of the row map by the sort column's Variant order. Kept as the Beef
    /// wrote it rather than handed to List.Sort, which is NOT stable: equal rows must keep their
    /// source order, and that is what makes a second sort on another column predictable.
    private void StableSort()
    {
        bool ascending = m_order == SortOrder.Ascending;
        for (int a = 1; a < m_rowMap.Count; a++)
        {
            int key = m_rowMap[a];
            int b = a;
            while ((b > 0) && ShouldPrecede(key, m_rowMap[b - 1], ascending))
            {
                m_rowMap[b] = m_rowMap[b - 1];
                b--;
            }

            m_rowMap[b] = key;
        }
    }

    /// True if source row `lhs` should sort before `rhs`, strictly: equal keeps their order, which
    /// is what makes the sort stable.
    private bool ShouldPrecede(int lhs, int rhs, bool ascending)
    {
        Variant a = m_source!.Data(ModelIndex.Make(lhs, m_sortColumn), ModelRole.Sort);
        Variant b = m_source.Data(ModelIndex.Make(rhs, m_sortColumn), ModelRole.Sort);
        int cmp = a.Compare(b);
        if (cmp == 0)
        {
            return false;
        }

        return ascending ? (cmp < 0) : (cmp > 0);
    }
}
