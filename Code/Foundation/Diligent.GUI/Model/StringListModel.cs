using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// StringListModel: the simplest concrete model, a single column of strings, one per row, each with
// an id of its own. Its edits tell its views the rows they touch: an insert, a removal, a move or
// a change; SetItems and Clear reset them. Editable, a view may edit its rows in place.
//
// THE BEEF COPIED EVERY STRING IT WAS GIVEN and said so, because a String was owned and a
// StringView into one could be invalidated. SetItems went further and built its copies BEFORE
// freeing the old list, with a comment that `items` may view the strings being replaced. A C#
// string is immutable, so that hazard does not exist and the order no longer matters; the
// defensive copy is left out rather than written as a no-op, and this is the note that it was
// deliberate.
public partial class StringListModel : IModel
{
    private readonly RowIds m_ids = new RowIds();
    private List<string> m_items = [];

    public StringListModel()
    {
    }

    public StringListModel(ReadOnlySpan<string> items)
    {
        foreach (string item in items)
        {
            m_items.Add(item);
        }

        m_ids.Reset(m_items.Count);
    }

    /// Its rows may be edited in place.
    public bool Editable { get; set; }

    public void SetItems(ReadOnlySpan<string> items)
    {
        List<string> next = new List<string>(items.Length);
        foreach (string item in items)
        {
            next.Add(item);
        }

        m_items = next;
        m_ids.Reset(m_items.Count);
        NotifyReset();
    }

    public void AddItem(ReadOnlySpan<char> item) => InsertItem(m_items.Count, item);

    /// Inserts at `row`; past the end is last.
    public void InsertItem(int row, ReadOnlySpan<char> item)
    {
        if ((row < 0) || (row > m_items.Count))
        {
            row = m_items.Count;
        }

        m_items.Insert(row, new string(item));
        m_ids.Insert(row);
        NotifyRowsInserted(new ModelIndex(), row, 1);
    }

    public void RemoveItem(int row)
    {
        if ((row < 0) || (row >= m_items.Count))
        {
            return;
        }

        m_items.RemoveAt(row);
        m_ids.Remove(row);
        NotifyRowsRemoved(new ModelIndex(), row, 1);
    }

    public void SetItem(int row, ReadOnlySpan<char> item)
    {
        if ((row < 0) || (row >= m_items.Count))
        {
            return;
        }

        m_items[row] = new string(item);
        NotifyRowsChanged(new ModelIndex(), row, 1);
    }

    public void MoveItem(int from, int to)
    {
        if ((from < 0) || (from >= m_items.Count) || (to < 0) || (to >= m_items.Count)
            || (from == to))
        {
            return;
        }

        string item = m_items[from];
        m_items.RemoveAt(from);
        m_items.Insert(to, item);
        m_ids.Move(from, to);
        NotifyRowsMoved(new ModelIndex(), from, 1, to);
    }

    public void Clear()
    {
        m_items.Clear();
        m_ids.Reset(0);
        NotifyReset();
    }

    /// The row's text; empty past the end.
    public string ItemAt(int row) =>
        ((row >= 0) && (row < m_items.Count)) ? m_items[row] : string.Empty;

    public override int RowCount(ModelIndex parent) => parent.IsValid ? 0 : m_items.Count;

    public override int ColumnCount() => 1;

    public override Variant Data(ModelIndex index, ModelRole role = ModelRole.Display)
    {
        if (!IsValidIndex(index))
        {
            return default;
        }

        if ((role == ModelRole.Display) || (role == ModelRole.Sort))
        {
            return new Variant(m_items[index.Row]);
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

        SetItem(index.Row, value.ToString());
        return true;
    }

    // Its own rows move or copy between rows, not onto one; another model's rows, or a text
    // payload, come in as text, copied or moved, the source removing what moved.
    public override DropEffect CanDrop(ModelDrop drop, StringBuilder reason)
    {
        ArgumentNullException.ThrowIfNull(reason);

        if (drop.Place == DropPlace.On)
        {
            // A list has nothing to drop onto: the view tries between.
            return DropEffect.None;
        }

        bool rows = (drop.Source != null) && !drop.Ids.IsEmpty;
        bool text = (drop.Payload != null)
            && string.Equals(drop.Payload.Type, "text", StringComparison.Ordinal);
        if (!rows && !text)
        {
            return DropEffect.None;
        }

        if (drop.Effect == DropEffect.Link)
        {
            reason.Clear();
            reason.Append("A list cannot link its rows");
            return DropEffect.None;
        }

        return text ? DropEffect.Copy : drop.Effect;
    }

    public override bool Drop(ModelDrop drop)
    {
        if (CanDrop(drop, new StringBuilder()) == DropEffect.None)
        {
            return false;
        }

        int at = !drop.Index.IsValid
            ? m_items.Count
            : ((drop.Place == DropPlace.Before) ? drop.Index.Row : (drop.Index.Row + 1));

        if (drop.Ids.IsEmpty)
        {
            // The payload's string, or its label. The Beef asked the variant for its type and
            // fetched a String out of it; `is string` is the same question.
            DragPayload payload = drop.Payload!;
            string text = (payload.Value is string held) ? held : payload.Label;

            m_items.Insert(System.Math.Min(at, m_items.Count), text);
            m_ids.Insert(System.Math.Min(at, m_ids.Count));
            NotifyReset();
            return true;
        }

        // The rows, in their order, taken out (moving within) or read (copying, or from another
        // model).
        IModel source = drop.Source!;
        bool within = ReferenceEquals(source, this) && (drop.Effect == DropEffect.Move);

        List<int> rows = [];
        foreach (ulong id in drop.Ids)
        {
            ModelIndex index = source.IndexOfId(id);
            if (index.IsValid)
            {
                rows.Add(index.Row);
            }
        }

        // The Beef sorted these with an insertion sort written out by hand.
        rows.Sort();

        // Read out before any row is taken, which the Beef had to do because what a source hands
        // out is a view of its own storage. A string here is immutable, but the ORDER still
        // matters: a move takes rows out of this very list, so their text must be in hand first.
        List<string> texts = [];
        List<ulong> ids = [];
        foreach (int row in rows)
        {
            ModelIndex index = source.Index(row);
            texts.Add(source.Data(index).ToString());
            ids.Add(source.IdOf(index));
        }

        if (within)
        {
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                m_items.RemoveAt(rows[i]);
                m_ids.Remove(rows[i]);
                if (rows[i] < at)
                {
                    at--;
                }
            }
        }

        at = System.Math.Min(at, m_items.Count);
        for (int i = 0; i < texts.Count; i++)
        {
            m_items.Insert(at + i, texts[i]);
            if (within)
            {
                // A moved row keeps its id, and so its selection.
                m_ids.InsertId(at + i, ids[i]);
            }
            else
            {
                m_ids.Insert(at + i);
            }
        }

        NotifyReset();
        return true;
    }

    public override bool RemoveIds(ReadOnlySpan<ulong> ids)
    {
        bool removed = false;
        foreach (ulong id in ids)
        {
            int row = m_ids.RowOf(id);
            if (row < 0)
            {
                continue;
            }

            m_items.RemoveAt(row);
            m_ids.Remove(row);
            removed = true;
        }

        if (removed)
        {
            NotifyReset();
        }

        return removed;
    }
}
