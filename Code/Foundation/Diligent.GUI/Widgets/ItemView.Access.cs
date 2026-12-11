using System.Collections.Generic;
using Diligent.Core;
using ItemId = System.UInt64;

namespace Diligent.GUI;

// Its items as nodes of the accessibility tree, which the GUI builds.
//
// NOT EVERY ITEM GETS A NODE, and that is the whole point of this section. A screen reader needs
// to be told about what can be reached, not about everything there is, so a view sends the rows it
// has realised plus a page of items each side, the current item, and a capped number of selected
// ones. A list of a hundred thousand items therefore sends a few dozen nodes, and each node says
// where it stands among ALL of them, so the reader still announces "row 40,000 of 100,000".
//
// A PAGE IS MEASURED FROM THE REALISED ROWS, not from a constant: it is however many rows are on
// screen. With nothing realised yet, the current item stands in as a page of one, so a view that
// has never been laid out still describes something rather than nothing.
//
// AN ITEM'S KEY FOLLOWS THE ITEM, NOT THE ROW. Keys are handed out per item id and kept both ways,
// so a key survives rows recycling, the view scrolling, and the model moving items about. Without
// that, a reader's cursor would jump to a different item whenever a row was reused.
//
// THE SELECTED ONES ARE CAPPED. Select-all on a huge list would otherwise describe every item at
// once, which is both enormous and useless to a reader.

public abstract partial class ItemView
{
    public int GetItemCount() => ItemCount();

    public void GetItemText(int item, System.Text.StringBuilder outText) =>
        TypeAheadText(item, outText);

    public ModelIndex GetItemIndex(int item) => ItemToModelIndex(item);

    /// The items that have nodes, in item order, added to `outItems`. See the file comment.
    public void GetAccessItems(List<int> outItems)
    {
        System.ArgumentNullException.ThrowIfNull(outItems);

        int count = ItemCount();
        if (count <= 0)
        {
            return;
        }

        int first = count;
        int last = -1;
        foreach (ItemRow row in m_live)
        {
            if (row.ItemIndex >= 0)
            {
                first = Math.Min(first, row.ItemIndex);
                last = Math.Max(last, row.ItemIndex);
            }
        }

        if (last < 0)
        {
            // Nothing realised: the current item stands in as a page of one.
            first = Math.Max(0, CurrentItem);
            last = first;
        }

        int page = Math.Max(1, last - first + 1);
        HashSet<int> wanted = [];
        for (int i = Math.Max(0, first - page); i <= Math.Min(count - 1, last + page); i++)
        {
            wanted.Add(i);
        }

        int current = CurrentItem;
        if (current >= 0)
        {
            wanted.Add(current);
        }

        int selected = 0;
        foreach (ItemId id in m_selected)
        {
            int item = ItemOfId(id);
            if ((item >= 0) && (selected++ < AccessSelectedCap))
            {
                wanted.Add(item);
            }
        }

        foreach (int item in wanted)
        {
            outItems.Add(item);
        }

        outItems.Sort();
    }

    /// An item's key among this view's nodes: it follows the item as rows recycle, scroll and
    /// move, made the first time the item is asked for. The GUI joins it to the view's own.
    public uint GetAccessKeyOfItem(int item)
    {
        ItemId id = ItemIdAt(item);
        if (m_accessKeys.TryGetValue(id, out uint found))
        {
            return found;
        }

        uint key = m_nextAccessKey++;
        m_accessKeys[id] = key;
        m_accessItems[key] = id;
        return key;
    }

    /// The item a key names now, or -1 when it is gone.
    public int GetItemOfAccessKey(uint key) =>
        m_accessItems.TryGetValue(key, out ItemId id) ? ItemOfId(id) : -1;

    /// This view's key among the GUI's item views; 0 until the GUI gives it one.
    public uint AccessViewKey
    {
        get => m_accessViewKey;
        set => m_accessViewKey = value;
    }

    /// What each item's node said last, by its id, so a node unchanged is not sent again.
    public Dictionary<ulong, ulong> AccessItemsSent => m_accessItemsSent;

    /// A screen reader moves to an item: as the keyboard would, selected and scrolled to.
    public void FocusItemFromAccess(int item)
    {
        RequestFocus();
        SelectByUser(item, 0);
        ScrollToItem(item);
    }

    public void ActivateItemFromAccess(int item) => ActivateItem(item);
}
