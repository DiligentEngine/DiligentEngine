using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.GUI;

// IModel: the abstract data source a model-backed view renders. A model exposes rows of cells
// under a parent (RowCount by ColumnCount; a flat model has the top level alone), returns a
// Variant per index and role, and tells its clients, the views, what changed: rows inserted,
// removed, moved or changed under a parent, or, when it cannot say, a reset. A client that does
// not follow ranges takes each as a reset. Each row has an id that stays its own while rows come
// and go, so a view keeps its selection and expansion as id sets. Editing (IsEditable, SetData)
// and sorting (Sort) are capabilities a model may have.
//
// AN ITEM ID IS A ulong. The Beef wrote `typealias ItemId = uint64` and a free `NoItem` constant;
// a C# file-scoped alias would not reach the other model files, so the type is spelled out and
// NoItem sits on IModel, where the models that return it already look. Accessibility made the
// same choice for its own ids.

public enum SortOrder
{
    None,
    Ascending,
    Descending,
}

/// Where in a row a drop lands: before it, onto it (a tree's child), or after it.
public enum DropPlace : byte
{
    Before,
    On,
    After,
}

/// A drop on a view, as its model hears it: what is dropped, where (a row and a place; an invalid
/// row is the end of the top level), with which effect, and, from a view, the ids of the rows
/// dragged and their model. It borrows all of them from the one asking.
///
/// A REF STRUCT, because Ids is a borrowed span and C# allows a span field only in one. That
/// matches what this is: a parameter object alive for the length of the ask, which is why the
/// Beef could borrow everything in it. If a widget ever needs to keep one past the call, this is
/// the line that has to change.
public ref partial struct ModelDrop
{
    /// The Beef wrote `public this() { }` here for the same reason C# requires it: the defaults
    /// below are After and Move, not zero, so a drop has to be made rather than defaulted.
    public ModelDrop()
    {
    }

    public DragPayload? Payload { get; set; }

    /// Invalid by default, which is the end of the top level. The Beef wrote `= .()` here, and
    /// that runs ModelIndex's constructor: without this, C# would zero the row and the drop would
    /// read as landing on row 0.
    public ModelIndex Index { get; set; } = new ModelIndex();

    public DropPlace Place { get; set; } = DropPlace.After;

    public DropEffect Effect { get; set; } = DropEffect.Move;

    public ReadOnlySpan<ulong> Ids { get; set; }

    public IModel? Source { get; set; }
}

// What a model tells a view. Each range defaults to a reset, so a client follows only the ranges
// it can. The Beef's interface carried the same default bodies.
public interface IModelClient
{
    /// Anything may have changed: read it all again.
    void OnModelReset();

    /// `count` rows were inserted under `parent`, the first now at `first`.
    void OnRowsInserted(ModelIndex parent, int first, int count) => OnModelReset();

    /// `count` rows were removed under `parent`, the first having been at `first`.
    void OnRowsRemoved(ModelIndex parent, int first, int count) => OnModelReset();

    /// `count` rows under `parent` that were at `first` now start at `to`, in the order after the
    /// move.
    void OnRowsMoved(ModelIndex parent, int first, int count, int to) => OnModelReset();

    /// The data of `count` rows under `parent` from `first` changed, not their number or order.
    void OnRowsChanged(ModelIndex parent, int first, int count) => OnModelReset();
}

public abstract partial class IModel
{
    /// No row: what an id lookup returns when it finds none.
    public const ulong NoItem = ulong.MaxValue;

    /// The clients told of each change; not owned, a client outliving the model or removing
    /// itself first.
    private readonly List<IModelClient> m_clients = [];

    /// The rows of the top level.
    public int RowCount() => RowCount(new ModelIndex());

    /// Number of rows under `parent`; an invalid parent is the top level. Flat models ignore the
    /// parent, having only a top level.
    public abstract int RowCount(ModelIndex parent);

    public abstract int ColumnCount();

    /// Appends the column's name; nothing by default.
    public virtual void ColumnName(int column, StringBuilder outText)
    {
    }

    /// The cell's value for `role`.
    public abstract Variant Data(ModelIndex index, ModelRole role = ModelRole.Display);

    /// The id of the row `index` is in. By default a tree's node id, its InternalId, else the row
    /// number, which a model whose rows move should replace with ids of its own.
    public virtual ulong IdOf(ModelIndex index)
    {
        if (!index.IsValid)
        {
            return NoItem;
        }

        return (index.InternalId >= 0) ? (ulong)index.InternalId : (ulong)index.Row;
    }

    /// The top-level row whose id is `id`; invalid for none. A tree's view finds its nodes itself.
    public virtual ModelIndex IndexOfId(ulong id)
    {
        for (int r = 0; r < RowCount(); r++)
        {
            ModelIndex index = Index(r);
            if (IdOf(index) == id)
            {
                return index;
            }
        }

        return new ModelIndex();
    }

    public virtual bool IsEditable(ModelIndex index) => false;

    /// Whether a user may select, and so activate, the item: false for a list's section header,
    /// which clicks, the arrows, type-ahead and Select All pass over.
    public virtual bool IsSelectable(ModelIndex index) => true;

    /// Writes an edited value, the model keeping its own copy; false when it is refused, the
    /// editor then staying open.
    public virtual bool SetData(ModelIndex index, Variant value) => false;

    /// Sorts by `column`, None being the source's order; false when the model cannot sort.
    public virtual bool Sort(int column, SortOrder order) => false;

    /// What a drop would do: an effect, or none, with a reason appended to `reason` when it says
    /// why; none with no reason means the place is not one it takes, and the view tries another.
    public virtual DropEffect CanDrop(ModelDrop drop, StringBuilder reason) => DropEffect.None;

    /// Does the drop; false when it could not.
    public virtual bool Drop(ModelDrop drop) => false;

    /// Removes rows by id, which is what a view moved to another model leaves behind; false when
    /// it cannot.
    public virtual bool RemoveIds(ReadOnlySpan<ulong> ids) => false;

    /// The index of the cell at (row, column) under `parent`.
    public virtual ModelIndex Index(int row, int column, ModelIndex parent) =>
        ModelIndex.Make(row, column);

    /// The index of the cell at (row, column) of the top level.
    public ModelIndex Index(int row, int column = 0) => Index(row, column, new ModelIndex());

    /// The parent of `child`; invalid is a top-level node, and flat models have no parents.
    public virtual ModelIndex ParentIndex(ModelIndex child) => new ModelIndex();

    /// Whether `parent` has any child rows.
    public virtual bool HasChildren(ModelIndex parent) => RowCount(parent) > 0;

    /// Whether the top level has any rows.
    public bool HasChildren() => HasChildren(new ModelIndex());

    public bool IsValidIndex(ModelIndex index) =>
        (index.Row >= 0) && (index.Row < RowCount()) && (index.Column >= 0)
        && (index.Column < ColumnCount());

    /// Clients are non-owning and must outlive the model or unregister first.
    public void AddClient(IModelClient client)
    {
        if (client != null)
        {
            m_clients.Add(client);
        }
    }

    public void RemoveClient(IModelClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    public void NotifyReset()
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnModelReset();
        }
    }

    public void NotifyRowsInserted(ModelIndex parent, int first, int count)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnRowsInserted(parent, first, count);
        }
    }

    public void NotifyRowsRemoved(ModelIndex parent, int first, int count)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnRowsRemoved(parent, first, count);
        }
    }

    public void NotifyRowsMoved(ModelIndex parent, int first, int count, int to)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnRowsMoved(parent, first, count, to);
        }
    }

    public void NotifyRowsChanged(ModelIndex parent, int first, int count)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            m_clients[i].OnRowsChanged(parent, first, count);
        }
    }
}

/// Ids for a flat model's rows: one per row, handed out in turn, moving with its row. Finding an
/// id's row is a lookup, an accessibility node asking it for every item it describes, its index
/// made again on the first ask after the rows change.
public partial class RowIds
{
    private readonly List<ulong> m_ids = [];

    /// Id to row, as of the last ask.
    private readonly Dictionary<ulong, int> m_rows = [];

    private ulong m_next;
    private bool m_stale = true;

    public int Count => m_ids.Count;

    public ulong At(int row) =>
        ((row >= 0) && (row < m_ids.Count)) ? m_ids[row] : IModel.NoItem;

    public int RowOf(ulong id)
    {
        if (m_stale)
        {
            m_rows.Clear();
            for (int i = 0; i < m_ids.Count; i++)
            {
                m_rows[m_ids[i]] = i;
            }

            m_stale = false;
        }

        return m_rows.TryGetValue(id, out int row) ? row : -1;
    }

    public void Reset(int count)
    {
        m_ids.Clear();
        for (int i = 0; i < count; i++)
        {
            m_ids.Add(m_next++);
        }

        m_stale = true;
    }

    public void Insert(int row)
    {
        m_ids.Insert(row, m_next++);
        m_stale = true;
    }

    /// Puts an existing id back at `row`, a row moved by a drop keeping its id.
    public void InsertId(int row, ulong id)
    {
        m_ids.Insert(row, id);
        m_stale = true;
    }

    public void Remove(int row)
    {
        m_ids.RemoveAt(row);
        m_stale = true;
    }

    public void Move(int from, int to)
    {
        ulong id = m_ids[from];
        m_ids.RemoveAt(from);
        m_ids.Insert(to, id);
        m_stale = true;
    }
}
