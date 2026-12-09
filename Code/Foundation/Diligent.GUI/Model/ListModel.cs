using System;

namespace Diligent.GUI;

// ListModel: a list of texts a script makes and fills, for a list, table or tree view to show.
// Its edits reach the views as the model's do, a row inserted, removed or changed rather than a
// reset.
//
// THE SCRIPT SURFACE IS GONE BY DECISION, not pending. The no-scripting decision dropped
// ScriptableAttribute and ScriptCounted along with the nine script modules, so the Beef's
// `[GuiReflect(true), Scriptable] class ListModel : RefCounted, IScriptCounted` keeps only its
// GuiReflect attribute here, and the nine [Scriptable] sites on it (the type, the constructor,
// Add, Insert, Remove, Set, Get, Count and Clear) are nine of the 605 the decision deletes
// engine-wide as they are met.
//
// THE CLASS ITSELF STAYS, because the decision removes the script surface rather than the types
// that carried it: markup builds one by its tag through the GuiReflect table, which is what the
// ported case checks, and a view shows its Model like any other.
//
// The reference counting goes with the same decision and with the collector: the Beef counted
// references so a script could hold the list while a view kept it alive, and neither half of that
// is needed now.
[GuiReflect(true)]
public partial class ListModel
{
    private readonly StringListModel m_model = new StringListModel();

    public int Count => m_model.RowCount();

    /// The model a view shows; the list's own.
    public StringListModel Model => m_model;

    public void Add(ReadOnlySpan<char> text) => m_model.AddItem(text);

    public void Insert(int row, ReadOnlySpan<char> text) =>
        m_model.InsertItem((row < 0) ? 0 : row, text);

    public void Remove(int row)
    {
        if (row >= 0)
        {
            m_model.RemoveItem(row);
        }
    }

    public void Set(int row, ReadOnlySpan<char> text)
    {
        if (row >= 0)
        {
            m_model.SetItem(row, text);
        }
    }

    /// The row's text, the list's own; empty past the end.
    public string Get(int row) => m_model.ItemAt(row);

    public void Clear() => m_model.Clear();
}
