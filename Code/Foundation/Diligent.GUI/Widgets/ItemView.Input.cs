using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// An item view's keys, its layout hooks, and the helpers a subclass calls.
//
// FOR EACH ROW MEANS THE POOLED ONES TOO. A row released to a pool keeps its content, so a change
// that invalidates what a row shows, such as a new font or a different layout mode, has to reach
// the pooled rows as well, or a row coming back out of the pool would show the old thing.
//
// THE ARROW KEYS STEP BY A LINE, WHICH IS `across` ITEMS. That one multiplier is what makes the
// same code serve a list and a grid: a list's `across` is 1, so a line is an item.
//
// A KEY THAT TYPES IS THE TYPE-AHEAD'S, and the view takes it without acting. The comment the
// Beef left on that is the important part: the TEXT the key types arrives separately, through the
// keyboard layout and any IME, so the view must swallow the key event to stop a bare-key binding
// taking it first, then do the searching when the text arrives.
//
// AN ARROW AT THE VIEW'S EDGE IS GIVEN BACK so focus moves out of the list, which is what makes a
// list sit inside a form without trapping the keyboard. It is given back only when the target did
// not move AND the current item is selected: without that second test, a list whose first row is
// unselectable would refuse the first Down.
//
// CTRL MOVES THE KEYBOARD WITHOUT MOVING THE SELECTION, and a keyboard drag does the same for a
// different reason: the drag asks the focus where a drop would land, so moving the selection under
// it would change what is being dragged.

public abstract partial class ItemView
{
    /// Every row this view holds, realised and pooled alike. See the file comment.
    protected void ForEachRow(Action<ItemRow> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach (ItemRow row in m_live)
        {
            visit(row);
        }

        foreach (Pool pool in m_pools)
        {
            foreach (ItemRow row in pool.Rows)
            {
                visit(row);
            }
        }
    }

    protected List<ItemRow> LiveRows => m_live;

    /// Typed text is its type-ahead's, so it asks for text input while it has items.
    public override bool WantsTextInput => IsTreeEnabled && (ItemCount() > 0);

    public override void OnLayout()
    {
        Realize();
        OnLayoutDecorations();
    }

    public override void OnScrollChange()
    {
        if (m_realizing)
        {
            return;
        }

        UpdateScrollAnchor();
        if (Size.Y <= 0.0f)
        {
            return;
        }

        // Laid out: the rows now in view, at once, so a press lands on them.
        Realize();
        OnLayoutDecorations();
    }

    /// The items changed in a way only the subclass knows, such as a tree opening a node:
    /// heights start again and rows are refilled.
    protected void ItemsChanged()
    {
        m_heights.Reset(ItemCount(), RowEstimate);
        ForEachRow(row => row.IsDirty = true);
        PruneSelection();
        ClampScrollAnchor();
        RequestLayout();
        if (!m_realizing && (Size.Y > 0.0f))
        {
            Realize();
        }
    }

    /// Selects as a click does, with its modifiers; a subclass's own rows call it.
    protected void SelectByUser(int item, uint modifiers)
    {
        if (!IsItemSelectable(item))
        {
            return;
        }

        bool ctrl = (modifiers & Events.KeyModCtrl) != 0;
        bool shift = (modifiers & Events.KeyModShift) != 0;
        if ((m_selectionMode == SelectionMode.Multi) && shift
            && (m_anchorSelection != IModel.NoItem))
        {
            SelectRange(item);
        }
        else if ((m_selectionMode == SelectionMode.Multi) && ctrl)
        {
            ToggleSelected(item);
        }
        else
        {
            SelectOnly(item);
        }

        NotifySelectionByUser();
    }

    protected override void OnTextStyleChange()
    {
        ForEachRow(row => ShareTextStyle(row));
        if (m_rowHeight <= 0.0f)
        {
            // A new font measures anew.
            m_heights.Reset(ItemCount(), RowEstimate);
        }

        RequestLayout();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        KeyCode key = (KeyCode)e.KeyCode;
        if (m_editing && (e.Target == m_editor))
        {
            if (key == KeyCode.Escape)
            {
                EndEdit(false);
                e.Handled = true;
            }

            return;
        }

        if (e.Target != this)
        {
            return;
        }

        if (OnExtraKey(key, e.Modifiers))
        {
            e.Handled = true;
            return;
        }

        int items = ItemCount();
        if (items == 0)
        {
            return;
        }

        bool shift = (e.Modifiers & Events.KeyModShift) != 0;
        bool ctrl = (e.Modifiers & Events.KeyModCtrl) != 0;

        if ((key == KeyCode.F2) && (e.Modifiers == 0))
        {
            if ((CurrentItem >= 0) && BeginEdit(CurrentItem))
            {
                e.Handled = true;
            }

            return;
        }

        if ((key == KeyCode.A) && ctrl && (m_selectionMode == SelectionMode.Multi))
        {
            SelectAll();
            NotifySelectionByUser();
            e.Handled = true;
            return;
        }

        if ((key == KeyCode.Space) && ctrl && (m_selectionMode == SelectionMode.Multi)
            && (CurrentItem >= 0))
        {
            ToggleSelected(CurrentItem);
            NotifySelectionByUser();
            e.Handled = true;
            return;
        }

        // A key that types is its type-ahead's. See the file comment.
        if (((e.Modifiers & ~Events.KeyModShift) == 0) && Events.KeyTypesText(key)
            && (ItemCount() > 0))
        {
            e.Handled = true;
            return;
        }

        int current = CurrentItem;

        // A grid's line is a step of `across` items; a page is the lines that fit.
        int across = Across;
        float rowH = Diligent.Core.Math.Max(1.0f, ItemHeight(Diligent.Core.Math.Max(0, current)));
        int page = Diligent.Core.Math.Max(1,
            (int)((ContentBounds.Height - ContentTopInset) / rowH) - 1) * across;
        bool grid = m_layout == ItemLayout.Grid;

        int target = current;
        switch (key)
        {
            case KeyCode.Up:
                target = (current < 0)
                    ? 0
                    : ((current - across >= 0) ? current - across : current);
                break;
            case KeyCode.Down:
                target = (current < 0)
                    ? 0
                    : ((current + across < items) ? current + across : current);
                break;
            case KeyCode.Left:
            case KeyCode.Right:
                // Along a grid's rows as they run: toward the inline end is the next item.
                if (!grid)
                {
                    return;
                }

                target = (InlineStep(key) < 0)
                    ? ((current <= 0) ? 0 : current - 1)
                    : ((current < 0) ? 0 : Diligent.Core.Math.Min(items - 1, current + 1));
                break;
            case KeyCode.Home:
                target = 0;
                break;
            case KeyCode.End:
                target = items - 1;
                break;
            case KeyCode.PageUp:
                target = Diligent.Core.Math.Max(0, Diligent.Core.Math.Max(0, current) - page);
                break;
            case KeyCode.PageDown:
                target = Diligent.Core.Math.Min(items - 1, Diligent.Core.Math.Max(0, current) + page);
                break;
            default:
                return;
        }

        // Past what may not be selected, such as a section header, on in the key's direction;
        // none there keeps where it is.
        if (!IsItemSelectable(target))
        {
            bool back = (key == KeyCode.Up) || (key == KeyCode.PageUp) || (key == KeyCode.End)
                || (((key == KeyCode.Left) || (key == KeyCode.Right)) && (InlineStep(key) < 0));
            int step = ((key == KeyCode.Up) || (key == KeyCode.Down)) ? across : 1;
            int next = target;
            while ((next >= 0) && (next < items) && !IsItemSelectable(next))
            {
                next += back ? -step : step;
            }

            target = ((next >= 0) && (next < items)) ? next : current;
        }

        // An arrow at the view's edge is given back, so focus moves on.
        bool arrow = (key == KeyCode.Up) || (key == KeyCode.Down)
            || (key == KeyCode.Left) || (key == KeyCode.Right);
        if (arrow && (target == current) && IsItemSelected(current))
        {
            return;
        }

        e.Handled = true;
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher != null) && dispatcher.IsKeyboardDrag)
        {
            // Dragging from the keys: the keyboard moves, the selection stays.
            m_current = ItemIdAt(target);
            Invalidate();
        }
        else if (ctrl && (m_selectionMode == SelectionMode.Multi))
        {
            // Ctrl moves the keyboard alone; Ctrl+Space picks.
            m_current = ItemIdAt(target);
        }
        else if (shift && (m_selectionMode == SelectionMode.Multi))
        {
            SelectRange(target);
            NotifySelectionByUser();
        }
        else
        {
            SelectOnly(target);
            NotifySelectionByUser();
        }

        ScrollToItem(target);
    }

    protected override void OnTextInput(TextInputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Target == this) && TypeAhead(e.Text))
        {
            e.Handled = true;
        }
    }

    /// How many cells a grid lays across, and 1 for a list.
    private int Across => GridColumns(ContentBounds.Width);

    /// Return or the pad's South over the current row: it is activated.
    protected override bool OnActivate()
    {
        int item = CurrentItem;
        if (item < 0)
        {
            return false;
        }

        ActivateItem(item);
        return true;
    }

    // A context menu asked for over a row selects it first (unless it is selected already), and
    // goes on (to whoever opens a menu: its own `context-menu`, or one above).
    protected override void OnContextMenu(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        int item = ItemAt(e.Position);
        if ((item >= 0) && !IsItemSelected(item))
        {
            SelectByUser(item, 0);
        }

        base.OnContextMenu(e);
    }
}
