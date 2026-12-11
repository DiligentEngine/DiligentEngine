using System;
using System.Collections.Generic;
using ItemId = System.UInt64;

namespace Diligent.GUI;

// An item view's selection, kept as a set of ids.
//
// IDS, NOT INDICES, AND EVERY PATH HERE CONVERTS AT THE EDGE. A model that inserts a row above
// the selection must not move the selection, and a sort must not scatter it; ids survive both,
// indices survive neither. The anchor a Shift range measures from is an id for the same reason.
//
// AN ID NOT SHOWN NOW STAYS SELECTED. A tree whose node is closed still holds its descendants'
// ids in the set, so opening the node again finds them selected. That is why SetSelectedIds does
// not filter by what is visible, and why PruneSelection is called only when the MODEL changed
// rather than whenever the view did.
//
// CODE'S CHANGES REPORT NOTHING; the user's do. Every public setter here refreshes the rows and
// notifies the observable, which is what a binding reads, but only the paths a click or a key
// took call NotifySelectionByUser, which runs the owner's callback and sends the changed event.
// Without that split, a view bound two-way to a model would fire its own callback on every model
// update and loop.

public abstract partial class ItemView
{
    /// Selects the items with `ids` from code, one alone without multi-selection, the first being
    /// the current one and scrolled into view; no events. See the file comment on hidden ids.
    public void SetSelectedIds(ReadOnlySpan<ItemId> ids)
    {
        m_selected.Clear();
        m_anchorSelection = IModel.NoItem;
        foreach (ItemId id in ids)
        {
            if ((m_selectionMode != SelectionMode.Multi) && (m_selected.Count != 0))
            {
                break;
            }

            m_selected.Add(id);
        }

        if (!ids.IsEmpty)
        {
            m_current = ids[0];
            m_anchorSelection = ids[0];
        }

        RefreshSelectionStates();
        int item = ids.IsEmpty ? -1 : ItemOfId(ids[0]);
        if (item >= 0)
        {
            ScrollToItem(item);
        }
    }

    public void ClearSelection()
    {
        m_selected.Clear();
        m_anchorSelection = IModel.NoItem;
        RefreshSelectionStates();
    }

    /// Every item, in a multi-selection, as Ctrl+A does.
    public void SelectAll()
    {
        if (m_selectionMode != SelectionMode.Multi)
        {
            return;
        }

        for (int i = 0; i < ItemCount(); i++)
        {
            if (IsItemSelectable(i))
            {
                m_selected.Add(ItemIdAt(i));
            }
        }

        RefreshSelectionStates();
    }

    /// Whether a user may select the item: its model's say, since a section header may not be.
    public bool IsItemSelectable(int item) =>
        (item >= 0) && (item < ItemCount())
        && ((m_model == null) || m_model.IsSelectable(ItemToModelIndex(item)));

    private void SelectOnly(int item)
    {
        ItemId id = ItemIdAt(item);
        m_selected.Clear();
        m_selected.Add(id);
        m_current = id;
        m_anchorSelection = id;
        RefreshSelectionStates();
    }

    private void SelectRange(int item)
    {
        int anchor = ItemOfId(m_anchorSelection);
        int from = (anchor >= 0) ? anchor : item;
        m_selected.Clear();
        for (int i = Diligent.Core.Math.Min(from, item); i <= Diligent.Core.Math.Max(from, item); i++)
        {
            if (IsItemSelectable(i))
            {
                m_selected.Add(ItemIdAt(i));
            }
        }

        m_current = ItemIdAt(item);
        RefreshSelectionStates();
    }

    private void ToggleSelected(int item)
    {
        ItemId id = ItemIdAt(item);
        if (!m_selected.Remove(id))
        {
            m_selected.Add(id);
        }

        m_current = id;
        m_anchorSelection = id;
        RefreshSelectionStates();
    }

    /// Drops the selected ids the model no longer holds, and the current and anchor ids with
    /// them. Called when the MODEL changed, not when the view did.
    private void PruneSelection()
    {
        List<ItemId> gone = [];
        foreach (ItemId id in m_selected)
        {
            if (ItemOfId(id) < 0)
            {
                gone.Add(id);
            }
        }

        foreach (ItemId id in gone)
        {
            m_selected.Remove(id);
        }

        if (ItemOfId(m_current) < 0)
        {
            m_current = IModel.NoItem;
        }

        if (ItemOfId(m_anchorSelection) < 0)
        {
            m_anchorSelection = IModel.NoItem;
        }
    }

    private void RefreshSelectionStates()
    {
        m_selectionChanged.Notify();
        foreach (ItemRow row in m_live)
        {
            row.SetSelectedState(IsIdSelected(row.ItemId));
        }
    }

    /// An item was activated, by a double click, Return, or an accessibility action.
    private void ActivateItem(int item)
    {
        if (!IsItemSelectable(item))
        {
            return;
        }

        ModelIndex index = ItemToModelIndex(item);
        m_onActivated?.Invoke(index);
        SendEvent(new ItemEvent(EventType.ItemActivate, this, item, index));
    }

    /// A press on one of its rows.
    ///
    /// A PLAIN PRESS ON A ROW OF A MULTI-SELECTION DOES NOT SELECT IT YET. The Beef's reason: a
    /// drag from there should take the WHOLE selection, so narrowing to one row on press would
    /// make dragging several rows impossible. The row is remembered instead, and the CLICK selects
    /// it alone, which only arrives if no drag started. The keyboard's current item still moves at
    /// once, so the press is not silent.
    ///
    /// Internal because a row calls it, where the Beef reached a private method with [Friend].
    internal void RowPressed(ItemRow row, MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(e);

        if (row.ItemIndex < 0)
        {
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        RequestFocus();
        if (e.ClickCount == 2)
        {
            ActivateItem(row.ItemIndex);
            return;
        }

        if ((m_selectionMode == SelectionMode.Multi) && (e.Modifiers == 0)
            && (m_selected.Count > 1) && IsItemSelected(row.ItemIndex))
        {
            m_deferredItem = row.ItemIndex;
            m_current = ItemIdAt(row.ItemIndex);
            return;
        }

        SelectByUser(row.ItemIndex, e.Modifiers);
    }

    /// A click on one of its rows: the selection a press deferred happens now. See RowPressed.
    internal void RowClicked(ItemRow row, MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(row);

        if ((m_deferredItem >= 0) && (m_deferredItem == row.ItemIndex))
        {
            SelectOnly(m_deferredItem);
            NotifySelectionByUser();
        }

        m_deferredItem = -1;
    }

    /// The user changed the selection: the owner's callback runs and the changed event goes.
    /// See the file comment on why code's changes do not come here.
    private void NotifySelectionByUser()
    {
        m_onSelection?.Invoke(SelectedIndex);
        SendEvent(new Event(EventType.Changed, this));
    }
}
