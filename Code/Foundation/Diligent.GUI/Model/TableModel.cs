using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.GUI;

// TableModel: a concrete multi-column model, named columns and a grid of Variant cells, each row
// with an id of its own. Each cell may be any Variant (string, number, bool), so numeric columns
// sort by value through Variant.Compare rather than as text. Its edits tell its views the rows
// they touch; SetColumns and Clear reset them.
//
// WHAT THE COLLECTOR TOOK OUT: Variant.View and Variant.Dispose, so Cell hands back the value
// itself and nothing frees a row. COPY STAYS, and it is not ceremony: a Variant may hold a
// ColorGradient, which is a class, so copying a cell is what keeps two rows from sharing one
// gradient. The Beef's defensive orderings, copying before the old cell went because the new one
// might be a view of it, are no longer needed; see StringListModel for that note in full.
public partial class TableModel : IModel
{
    private readonly List<List<Variant>> m_rows = [];
    private readonly RowIds m_ids = new RowIds();
    private List<string> m_columns = [];

    /// Its cells may be edited in place.
    public bool Editable { get; set; }

    public void SetColumns(ReadOnlySpan<string> columns)
    {
        List<string> next = new List<string>(columns.Length);
        foreach (string column in columns)
        {
            next.Add(column);
        }

        m_columns = next;
        NotifyReset();
    }

    public void AddRow(ReadOnlySpan<Variant> cells) => InsertRow(m_rows.Count, cells);

    /// Inserts a row of copies of `cells` at `at`; past the end is last.
    public void InsertRow(int at, ReadOnlySpan<Variant> cells)
    {
        if ((at < 0) || (at > m_rows.Count))
        {
            at = m_rows.Count;
        }

        List<Variant> row = new List<Variant>(cells.Length);
        foreach (Variant cell in cells)
        {
            row.Add(cell.Copy());
        }

        m_rows.Insert(at, row);
        m_ids.Insert(at);
        NotifyRowsInserted(new ModelIndex(), at, 1);
    }

    public void RemoveRow(int row)
    {
        if ((row < 0) || (row >= m_rows.Count))
        {
            return;
        }

        m_rows.RemoveAt(row);
        m_ids.Remove(row);
        NotifyRowsRemoved(new ModelIndex(), row, 1);
    }

    /// Sets a cell to a copy of `value`, the row grown with empty cells to reach it.
    public void SetCell(int row, int column, Variant value)
    {
        if ((row < 0) || (row >= m_rows.Count) || (column < 0))
        {
            return;
        }

        List<Variant> cells = m_rows[row];
        while (cells.Count <= column)
        {
            cells.Add(default);
        }

        cells[column] = value.Copy();
        NotifyRowsChanged(new ModelIndex(), row, 1);
    }

    public void Clear()
    {
        m_rows.Clear();
        m_ids.Reset(0);
        NotifyReset();
    }

    /// The raw cell, with no display conversion; empty if out of range.
    public Variant Cell(int row, int column)
    {
        if ((row < 0) || (row >= m_rows.Count) || (column < 0) || (column >= m_rows[row].Count))
        {
            return default;
        }

        return m_rows[row][column];
    }

    public override int RowCount(ModelIndex parent) => parent.IsValid ? 0 : m_rows.Count;

    public override int ColumnCount() => m_columns.Count;

    public override void ColumnName(int column, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        if ((column >= 0) && (column < m_columns.Count))
        {
            outText.Append(m_columns[column]);
        }
    }

    public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
    {
        if (!IsValidIndex(index))
        {
            return default;
        }

        if ((role == ModelRole.Display) || (role == ModelRole.Sort))
        {
            return Cell(index.Row, index.Column);
        }

        return default;
    }

    public override ulong IdOf(ModelIndex index) => index.IsValid ? m_ids.At(index.Row) : NoItem;

    public override ModelIndex IndexOfId(ulong id)
    {
        int row = m_ids.RowOf(id);
        return (row >= 0) ? ModelIndex.Make(row) : new ModelIndex();
    }

    public override bool IsEditable(ModelIndex index) => Editable && IsValidIndex(index);

    public override bool SetData(ModelIndex index, Variant value)
    {
        if (!IsEditable(index))
        {
            return false;
        }

        // An edit keeps the cell's kind: a number column takes numbers.
        Variant before = Cell(index.Row, index.Column);
        Variant next = value;
        if ((before.Kind == VariantType.Int) || (before.Kind == VariantType.Float))
        {
            if (!double.TryParse(value.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double number))
            {
                return false;
            }

            next = (before.Kind == VariantType.Int)
                ? new Variant((long)number)
                : new Variant(number);
        }

        SetCell(index.Row, index.Column, next);
        return true;
    }
}
