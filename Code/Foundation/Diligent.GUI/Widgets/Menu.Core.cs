using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;

namespace Diligent.GUI;

// A floating vertical list of rows: a context menu, or a menu dropped from a menu bar.
//
// A SUBMENU IS A POPUP OF ITS ITEM, and that one decision gives the whole chain for free. Open, it
// is the item's child, so the menus holding it are its ancestors and the popup stack's own nesting
// rules do the rest: a press inside any open menu of the chain closes only the menus DEEPER than
// it, opening another item's submenu closes the open one, and closing a menu closes what it holds.
// Nothing here tracks a chain.
//
// THE SAFE AREA IS WHY A SUBMENU DOES NOT FLICKER SHUT. While the pointer heads for an open
// submenu it crosses other rows on the way, and each of those hovers would normally close it. So a
// hover is DEFERRED while the pointer is inside the triangle from where it was to the submenu's
// near edge; if it rests there a moment instead, the row under it takes over. The apex is where
// this menu last saw the pointer, because the hover arrives BEFORE the move does.
//
// A ROW IS LIT BY FOCUS, AND THE POINTER MOVES THE FOCUS. A hovered row takes focus, so the keys
// carry on from wherever the pointer left off and only one row is ever lit. A row that cannot take
// focus, a separator or a disabled item, gives it back to the menu, which lights nothing.
//
// ITS KEYS ARE BINDINGS IN THE MENU KEY CONTEXT, not hard-coded, so a game remaps them like any
// others. The arrow toward the inline start closes a submenu and goes back to its item; in a menu
// of a bar it is PROPAGATED instead, so the bar moves along.
//
// AUTO WIDTH IS THE DEFAULT because a fixed width cut long items and ran labels under their
// shortcuts. It measures every item's label and shortcut and takes the widest.
//
// TALLER THAN THE WINDOW, IT SCROLLS BETWEEN TWO ARROWS rather than running off the edge. The
// arrows are added last so they sit over the items and are hit before them, and the rows are added
// before them for the same reason.
//
// IT SIZES ITSELF THROUGH Arrange, NOT THROUGH Size. A popup that fits its content measures again
// every pass, and setting Size would PIN it, holding a stale height when a font arrives and the
// items grow.
//
// A MENU IS NOT SHOWN UNTIL OPENED. One sitting in a page waits there unseen for a `context-menu`
// naming it, which is why it starts undisplayed and goes back to undisplayed when it closes.
//
// EVERY OPEN TELLS ITS OWNER FIRST, submenus included, so an owner can refresh what its items show
// and the enabled and checked states are true as the user sees them.

public partial class Menu : UIWidget
{
    /// Seconds a resting pointer waits before switching. See the file comment on the safe area.
    private const double SafeAreaGrace = 0.3;

    private const float ArrowHeight = 16.0f;

    /// Kept from the window's top and bottom.
    private const float ScreenMargin = 8.0f;

    /// Points a wheel notch turns.
    private const float WheelStep = 40.0f;

    /// Rows, owned as children.
    private readonly List<MenuRow> m_rows = [];

    /// Keeps submenus alive, their items holding them only while open.
    private readonly List<Menu> m_ownedSubMenus = [];

    private readonly TypeAheadSearch m_typeAhead = new TypeAheadSearch();

    private string m_title = string.Empty;

    /// Its row in the menu holding it, when a submenu; not owned.
    private MenuSubItem? m_row;

    /// Where markup's children land, then taken in.
    private Node? m_markupHost;
    private bool m_adopting;

    /// A fixed default cut long items and ran labels under shortcuts. See the file comment.
    private bool m_autoWidth = true;

    /// The safe area's apex: where this menu last saw the pointer.
    private Float2 m_pointerAt = new Float2(0.0f, 0.0f);
    private bool m_pointerKnown;

    /// Not owned: one of its rows.
    private MenuRow? m_deferredRow;
    private double m_deferredFor;
    private bool m_deferring;

    private float m_width = 160.0f;
    private float m_itemHeight = 26.0f;
    private bool m_scrolls;
    private float m_scroll;
    private MenuScrollArrow? m_scrollUp;
    private MenuScrollArrow? m_scrollDown;
    private readonly Color m_panelColor = new Color(0.16f, 0.17f, 0.21f, 1.0f);

    private System.Action<PopupCloseReason>? m_onClosed;
    private System.Action<Menu>? m_onOpening;

    public Menu()
    {
        Tag = "menu";

        // What a screen reader takes it for.
        AccessRoleName = "menu";

        // Open, it takes focus itself, with no item lit until a key or the pointer picks one, and
        // up and down go round its items.
        TabFocusable = true;
        NavScope = NavScope.Wrap;

        // Shown when opened: one in a page waits there, unseen.
        Displayed = false;

        // Its keys are bindings in the menu key context. See the file comment.
        KeyContext = Keys.MenuKeyContext;

        OnCommand(Keys.MenuDownCommand, (ref CommandEvent command) => Step(1));
        OnCommand(Keys.MenuUpCommand, (ref CommandEvent command) => Step(-1));

        OnCommand(Keys.MenuActivateCommand, (ref CommandEvent command) =>
        {
            EventDispatcher? d = EventDispatcher;
            Node? focus = d?.FocusNode;
            if ((focus == null) || !HoldsRow(focus) || !focus.IsTreeEnabled
                || !focus.HandleActivate())
            {
                command.Propagate = true;
            }
        });

        OnCommand(Keys.MenuLeftCommand, (ref CommandEvent command) =>
            Across(false, ref command));
        OnCommand(Keys.MenuRightCommand, (ref CommandEvent command) =>
            Across(true, ref command));

        // Its own face, which a sheet's replaces.
        SetBox(NodeBox.FilledBox(m_panelColor, new NodeBox()));

        // Taller than the window, its items scroll, and the wheel turns them.
        AddEventListener(EventType.MouseWheel, e =>
        {
            if (!m_scrolls)
            {
                return;
            }

            ScrollBy(-((WheelEvent)e).Delta.Y * WheelStep);
            e.Handled = true;
        });

        using (new Node.StyleWriteScope(this))
        {
            // Its own values, which a sheet returns to.
            TextColor = new Color(0.88f, 0.90f, 0.94f, 1.0f);
        }
    }

    /// Whether its items are taller than the window holds, so they scroll.
    public bool Scrolls => m_scrolls;

    /// How far its items are scrolled, in points; 0 puts the first at the top.
    public float ItemScroll => m_scroll;

    public int RowCount => m_rows.Count;

    public int ItemCount
    {
        get
        {
            int n = 0;
            foreach (MenuRow row in m_rows)
            {
                if (row.IsSelectable)
                {
                    n++;
                }
            }

            return n;
        }
    }

    public bool IsOpen
    {
        get
        {
            EventDispatcher? d = EventDispatcher;
            return (d != null) && d.IsPopupOpen(this);
        }
    }

    /// The open submenu of one of its items, or null.
    public Menu? CurrentSubMenu
    {
        get
        {
            foreach (MenuRow row in m_rows)
            {
                if ((row is MenuSubItem sub) && (sub.SubMenu != null) && sub.SubMenu.IsOpen)
                {
                    return sub.SubMenu;
                }
            }

            return null;
        }
    }

    /// Its title: a menu bar's button, or a submenu's item.
    public string Title
    {
        get => m_title;
        set
        {
            m_title = value;
            if (m_row != null)
            {
                // The row in the menu that holds it.
                m_row.Text = value;
            }
        }
    }

    /// Markup's children are its items; a menu given items there sizes to its widest.
    public override Node ChildHost
    {
        get
        {
            if (m_markupHost == null)
            {
                m_markupHost = new MarkupChildHost(host => AdoptMarkupChildren(host));
                m_autoWidth = true;
            }

            return m_markupHost;
        }
    }

    public void ScrollBy(float delta)
    {
        if (delta == 0.0f)
        {
            return;
        }

        m_scroll += delta;
        Relayout();
        Invalidate();
    }

    public void SetWidth(float width)
    {
        m_width = Diligent.Core.Math.Max(1.0f, width);
        m_autoWidth = false;
        Relayout();
    }

    public void SetItemHeight(float height)
    {
        m_itemHeight = Diligent.Core.Math.Max(1.0f, height);
        ApplyItemHeights();
        Relayout();
    }

    /// Sizes the menu to its widest item, its label and its shortcut both. See the file comment.
    public void SetAutoWidth(bool enabled)
    {
        m_autoWidth = enabled;
        Relayout();
    }

    /// Adds a plain activatable item. Activating runs `action`, then closes the whole chain.
    public MenuItem AddItem(ReadOnlySpan<char> text, System.Action? action)
    {
        MenuItem item = new MenuItem { Text = text.ToString() };
        item.SetOnPicked(action);
        AddItemNode(item, item);
        return item;
    }

    /// Adds a checkable item. Activating toggles it and closes the chain.
    public MenuItem AddCheckItem(ReadOnlySpan<char> text, bool on,
        System.Action<bool>? onToggled)
    {
        MenuItem item = new MenuItem
        {
            Text = text.ToString(),
            Checkable = true,
        };

        item.SetCheckedSilently(on);
        item.SetOnToggled(onToggled);
        AddItemNode(item, item);
        return item;
    }

    /// Adds a divider, which nothing can pick.
    public void AddSeparator() => AdoptSeparator(new MenuSeparator());

    /// Takes `sep` as a row.
    public void AdoptSeparator(MenuSeparator sep)
    {
        ArgumentNullException.ThrowIfNull(sep);

        sep.SetOnHovered(() => OnRowHovered(sep));
        AddChild(sep);
        m_rows.Add(sep);
        Relayout();
    }

    /// Adds a submenu item and gives back the empty child Menu to fill.
    public Menu AddSubMenu(ReadOnlySpan<char> text)
    {
        Menu sub = new Menu();
        AdoptSubMenu(sub, text);
        return sub;
    }

    /// Takes `sub` as the submenu of a new item titled `text`.
    public Menu AdoptSubMenu(Menu sub, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(sub);

        MenuSubItem item = new MenuSubItem { Text = text.ToString() };
        ShareTextStyle(sub, false);
        sub.SetItemHeight(m_itemHeight);
        item.SubMenu = sub;

        // Its title, set later, names the row.
        sub.m_row = item;

        item.SetOnOpenSubMenu(fromKeys => OpenSubMenuFor(item, fromKeys));
        AddItemNode(item, item);

        m_ownedSubMenus.Add(sub);
        return sub;
    }

    /// Takes an item made elsewhere, as markup's MenuItem.
    public void AdoptItem(MenuItem item) => AddItemNode(item, item);

    /// Removes every row, closing the menu first when it is open. An owner whose list changes
    /// empties the menu as it opens and adds what it knows now.
    public void ClearItems()
    {
        Close();

        // Taken out of the list first: each removal is told to OnChildrenChanged.
        List<MenuRow> rows = [.. m_rows];
        m_rows.Clear();
        foreach (MenuRow row in rows)
        {
            RemoveChild(row);
        }

        m_ownedSubMenus.Clear();

        // It was one of the rows.
        m_deferredRow = null;
        m_deferring = false;
        m_scroll = 0.0f;
        Relayout();
    }

    /// The rows markup gave it, taken in; its MarkupChildHost calls this.
    public void AdoptMarkupChildren(Node host)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (m_adopting)
        {
            return;
        }

        m_adopting = true;
        while (host.ChildCount != 0)
        {
            Node? child = host.GetChildAt(0);
            if (child == null)
            {
                break;
            }

            host.RemoveChild(child);
            if (child is Menu sub)
            {
                AdoptSubMenu(sub, sub.Title);
            }
            else if (child is MenuSeparator sep)
            {
                AdoptSeparator(sep);
            }
            else if (child is MenuItem item)
            {
                AdoptItem(item);
            }
        }

        m_adopting = false;
    }

    /// Told when this menu closes, and why. A MenuBar uses it to clear its open-menu state.
    public void SetOnClosed(System.Action<PopupCloseReason>? callback) => m_onClosed = callback;

    /// Told just before it opens, a submenu too. See the file comment.
    public void SetOnOpening(System.Action<Menu>? callback) => m_onOpening = callback;

    /// Closes this menu, and the submenus it holds, if it is open.
    public new void Close() => EventDispatcher?.ClosePopup(this);

    /// Shows the menu as a popup of `owner` at `position`, in the root's space.
    public void Open(Node owner, Float2 position)
    {
        PopupOptions options = new PopupOptions
        {
            AnchorRect = new Rect(position.X, position.Y, 0.0f, 0.0f),
            HasAnchorRect = true,

            // The keyboard and the pad work in it; focus comes back on close.
            TakesFocus = true,
        };

        OpenAs(owner, options);
    }

    /// Opens it at a point in the root's space, as a popup of what holds it; whether it opened.
    public bool OpenAtPoint(float x, float y)
    {
        Node? owner = Parent ?? RootNode;
        if ((owner == null) || ReferenceEquals(owner, this))
        {
            return false;
        }

        PopupOptions options = new PopupOptions
        {
            AnchorRect = new Rect(x, y, 0.0f, 0.0f),
            HasAnchorRect = true,
            TakesFocus = true,

            // Back where it waits, to open again.
            ReturnHome = true,
        };

        OpenAs(owner, options);
        return IsOpen;
    }

    /// Focuses its first item that can take it, for a menu opened from the keyboard or the pad.
    public void FocusFirstItem() => FocusItem(0, 1);

    /// Shows the menu as a popup of `owner`, against `anchor`, as a menu bar's button does.
    public void OpenBelow(Node owner, Node anchor)
    {
        PopupOptions options = new PopupOptions
        {
            Anchor = anchor,
            TakesFocus = true,
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        options.Placement = placement;

        OpenAs(owner, options);
    }

    /// Opens it below `anchor`, as that node's popup; whether it opened.
    public bool OpenBelowNode(Node? anchor)
    {
        if (anchor == null)
        {
            return false;
        }

        PopupOptions options = new PopupOptions
        {
            Anchor = anchor,
            TakesFocus = true,
            ReturnHome = true,
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 0.0f;
        placement.Shrink = true;
        options.Placement = placement;

        OpenAs(anchor, options);
        return IsOpen;
    }

    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (!name.Equals("text", StringComparison.Ordinal))
        {
            return base.SetMarkupAttribute(name, value);
        }

        Title = value.ToString();
        return true;
    }

    /// Measured as it lays itself out: its rows' width, and the height it keeps. A popup fitting
    /// its content asks this, so a menu that scrolls is placed at the height it shows.
    public override Float2 MeasureContent(Float2 available)
    {
        Extent extent = MeasureItems();
        return new Float2(extent.Width, extent.Height);
    }

    public override void OnSizeChange() => Relayout();

    /// A row taken out other than by ClearItems leaves the rows, and a hover waiting on it is
    /// dropped. The row being removed is still alive here.
    public override void OnChildrenChanged()
    {
        base.OnChildrenChanged();

        // Compacted in place BY INDEX rather than by foreach: a List's indexer setter bumps its
        // version, so writing a kept row back while enumerating throws. The Beef's list had no
        // version to bump and read as a foreach.
        int kept = 0;
        for (int i = 0; i < m_rows.Count; i++)
        {
            MenuRow row = m_rows[i];
            if (ReferenceEquals(row.Parent, this))
            {
                m_rows[kept++] = row;
            }
            else if (ReferenceEquals(row, m_deferredRow))
            {
                m_deferredRow = null;
                m_deferring = false;
            }
        }

        if (kept == m_rows.Count)
        {
            return;
        }

        m_rows.RemoveRange(kept, m_rows.Count - kept);
        Relayout();
    }

    /// Its items take its font and colour.
    protected override void OnTextStyleChange()
    {
        foreach (MenuRow row in m_rows)
        {
            if (row is MenuItem it)
            {
                ShareTextStyle(it);
            }
        }
    }

    /// The pointer over it, in the root's space: where it was is the safe area's apex.
    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        Node? root = RootNode;
        m_pointerAt = (root != null) ? root.ConvertToNodeSpace(e.Position) : e.Position;
        m_pointerKnown = true;
    }

    /// Typed text in it: a character that is one item's access key runs that item, as a desktop's
    /// menus do; else the focus goes to the next item whose text starts with what was typed.
    protected override void OnTextInput(TextInputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!HoldsRow(e.Target) || (e.Text.Length == 0))
        {
            return;
        }

        e.Handled = true;

        int end = 0;
        uint typed = Mnemonics.SimpleLowerCase(TextUtil.DecodeCodepoint(e.Text, ref end));

        MenuItem? keyed = null;
        int keys = 0;
        foreach (MenuRow row in m_rows)
        {
            if ((row is MenuItem it) && it.IsTreeEnabled && (it.Mnemonic == typed))
            {
                keyed = it;
                keys++;
            }
        }

        // ONE item marked with it, and nothing else typed: run it.
        if ((keys == 1) && (end == e.Text.Length))
        {
            keyed!.RequestFocus();
            keyed.HandleActivate();
            return;
        }

        EventDispatcher? d = EventDispatcher;
        int current = -1;
        for (int i = 0; i < m_rows.Count; i++)
        {
            if (m_rows[i].IsFocusWithin)
            {
                current = i;
            }
        }

        int found = m_typeAhead.Find(e.Text, (d != null) ? d.Time : 0.0f, m_rows.Count, current,
            (i, outText) =>
            {
                if ((m_rows[i] is MenuItem it) && it.IsSelectable && it.IsTreeEnabled)
                {
                    outText.Append(it.Text);
                }
            });

        if (found >= 0)
        {
            FocusItem(found, 1);
        }
    }

    /// Whether `node` is one of its rows.
    private bool HoldsRow(Node? node)
    {
        foreach (MenuRow row in m_rows)
        {
            if (ReferenceEquals(row, node))
            {
                return true;
            }
        }

        return false;
    }

    /// Up and down go round the items; from the menu itself, the first or the last.
    private void Step(int step)
    {
        int at = -1;
        for (int i = 0; i < m_rows.Count; i++)
        {
            if (m_rows[i].IsFocusWithin)
            {
                at = i;
            }
        }

        FocusItem((at < 0) ? ((step > 0) ? 0 : m_rows.Count - 1) : at + step, step);
    }

    /// Focuses the first item from `start` going `step`, round the end, that can take focus.
    private bool FocusItem(int start, int step)
    {
        int count = m_rows.Count;
        for (int n = 0; n < count; n++)
        {
            int i = (((start + (n * step)) % count) + count) % count;
            MenuRow row = m_rows[i];
            if (row.IsSelectable && row.IsTreeEnabled && row.TabFocusable)
            {
                ScrollRowIntoView(row);
                row.RequestFocus();
                return true;
            }
        }

        return false;
    }

    /// The arrow toward the inline start closes a submenu; in a menu of a bar it is propagated.
    /// See the file comment.
    private void Across(bool right, ref CommandEvent e)
    {
        if ((right == IsRightToLeft) && (Parent is MenuSubItem))
        {
            Close();
        }
        else
        {
            e.Propagate = true;
        }
    }

    private void AddItemNode(Node node, MenuRow row)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(row);

        if (row is MenuItem it)
        {
            ShareTextStyle(it);
            it.SetRowHeight(m_itemHeight);
            it.SetOnActivated(() => RootMenu().Close());
            it.SetOnWidthChanged(Relayout);
        }

        row.SetOnHovered(() => OnRowHovered(row));

        // Before the scroll arrows, which stay over the items.
        if (m_scrollUp != null)
        {
            AddChildAt(node, GetChildIndex(m_scrollUp));
        }
        else
        {
            AddChild(node);
        }

        m_rows.Add(row);
        Relayout();
    }

    private void ApplyItemHeights()
    {
        foreach (MenuRow row in m_rows)
        {
            if (row is MenuItem it)
            {
                it.SetRowHeight(m_itemHeight);
            }
        }
    }

    private Extent MeasureItems()
    {
        Extent e = new Extent
        {
            Width = m_width,
        };

        if (m_autoWidth)
        {
            float widest = 1.0f;
            foreach (MenuRow row in m_rows)
            {
                if (row is MenuItem it)
                {
                    widest = Diligent.Core.Math.Max(widest, it.PreferredWidth);
                }
            }

            e.Width = widest;
        }

        foreach (MenuRow row in m_rows)
        {
            e.Content += row.RowHeight;
        }

        Node? root = RootNode;
        float room = ((root != null) && !ReferenceEquals(root, this) && (root.Size.Y > 0.0f))
            ? root.Size.Y - (2.0f * ScreenMargin) - Chrome.TotalVertical
            : 0.0f;

        e.Scrolls = (room > ((2.0f * ArrowHeight) + m_itemHeight)) && (e.Content > room);
        e.Height = e.Scrolls ? room : e.Content;
        return e;
    }

    private void Relayout()
    {
        Extent extent = MeasureItems();

        // Its padding and border: its rows and arrows inside them, its size theirs added, so a
        // sheet's padding insets a lit row from the menu's rounded edge.
        Thickness inset = Chrome;

        // Being placed, as a popup shrunk to the room beside its anchor, it keeps the height it
        // was given and scrolls within it; else the height it measures.
        bool placed = IsBeingPlaced && (Size.Y > 0.0f);
        float width = extent.Width;
        float content = extent.Content;
        float height = placed
            ? Diligent.Core.Math.Min(
                Diligent.Core.Math.Max(0.0f, Size.Y - inset.TotalVertical), extent.Content)
            : extent.Height;

        m_scrolls = placed
            ? ((content > (height + 0.5f))
                && (height > ((2.0f * ArrowHeight) + m_itemHeight)))
            : extent.Scrolls;

        float top = m_scrolls ? ArrowHeight : 0.0f;
        float view = height - (2.0f * top);
        m_scroll = m_scrolls
            ? Diligent.Core.Math.Clamp(m_scroll, 0.0f,
                Diligent.Core.Math.Max(0.0f, content - view))
            : 0.0f;

        float y = inset.Top + top - m_scroll;
        foreach (MenuRow row in m_rows)
        {
            float h = row.RowHeight;
            row.Position = new Float2(inset.Left, y);
            row.Size = new Float2(width, h);
            y += h;
        }

        if (m_scrolls && (m_scrollUp == null))
        {
            m_scrollUp = new MenuScrollArrow(true);
            m_scrollDown = new MenuScrollArrow(false);
            m_scrollUp.SetOnScroll(ScrollBy);
            m_scrollDown.SetOnScroll(ScrollBy);

            // Last: over the items, hit before them.
            AddChild(m_scrollUp);
            AddChild(m_scrollDown);
        }

        if (m_scrollUp != null)
        {
            foreach (MenuScrollArrow arrow in new[] { m_scrollUp, m_scrollDown! })
            {
                arrow.Displayed = m_scrolls;
                arrow.SetColors(m_panelColor, TextColor);
            }

            m_scrollUp.Position = new Float2(inset.Left, inset.Top);
            m_scrollUp.Size = new Float2(width, ArrowHeight);
            m_scrollUp.Live = m_scroll > 0.0f;

            m_scrollDown!.Position = new Float2(inset.Left, inset.Top + height - ArrowHeight);
            m_scrollDown.Size = new Float2(width, ArrowHeight);
            m_scrollDown.Live = m_scroll < (content - view);
        }

        ClipChildren = m_scrolls;

        // Sized by its items WITHOUT pinning the size. See the file comment.
        float outerWidth = width + inset.TotalHorizontal;
        float outerHeight = height + inset.TotalVertical;
        if ((Size.X != outerWidth) || (Size.Y != outerHeight))
        {
            Arrange(new Rect(Position.X, Position.Y, outerWidth, outerHeight));
        }
    }

    /// Scrolls so `row` shows whole between the arrows, a key having moved to it.
    private void ScrollRowIntoView(MenuRow row)
    {
        if (!m_scrolls)
        {
            return;
        }

        float y = 0.0f;
        foreach (MenuRow r in m_rows)
        {
            if (ReferenceEquals(r, row))
            {
                break;
            }

            y += r.RowHeight;
        }

        float view = Size.Y - Chrome.TotalVertical - (2.0f * ArrowHeight);
        if (y < m_scroll)
        {
            m_scroll = y;
        }
        else if ((y + row.RowHeight) > (m_scroll + view))
        {
            m_scroll = y + row.RowHeight - view;
        }
        else
        {
            return;
        }

        Relayout();
        Invalidate();
    }

    private void OpenAs(Node owner, PopupOptions options)
    {
        EventDispatcher? dispatcher = owner.EventDispatcher;
        if ((dispatcher == null) || IsOpen)
        {
            return;
        }

        // Every open tells its owner first. See the file comment.
        m_onOpening?.Invoke(this);

        Displayed = true;
        Relayout();

        // Sized as it measures, again when a font arrives.
        options.FitContent = true;
        options.OnClosed = reason =>
        {
            // One gone back to where it waits is unseen there.
            Displayed = false;
            m_onClosed?.Invoke(reason);
        };

        dispatcher.OpenPopup(owner, this, options);
    }

    /// Opens `item`'s submenu as its popup, at its inline end. The stack closes another item's
    /// open submenu, which this one's owner is not inside.
    private void OpenSubMenuFor(MenuSubItem item, bool fromKeys)
    {
        Menu? sub = item.SubMenu;
        if (sub == null)
        {
            return;
        }

        if (sub.IsOpen)
        {
            if (fromKeys)
            {
                sub.FocusFirstItem();
            }

            return;
        }

        // Just outside this menu, past the padding and border on that side which hold the row in,
        // its first row level with the row.
        Thickness inset = Chrome;
        PopupOptions options = new PopupOptions
        {
            Anchor = item,
            TakesFocus = true,
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.InlineEnd;
        placement.Gap = item.IsRightToLeft ? inset.Left : inset.Right;
        placement.AlignContent = true;
        options.Placement = placement;

        sub.OpenAs(item, options);
        if (fromKeys)
        {
            sub.FocusFirstItem();
        }
    }

    /// A row was hovered. See the file comment on the safe area and on focus.
    private void OnRowHovered(MenuRow row)
    {
        Menu? open = CurrentSubMenu;
        if ((open != null) && !ReferenceEquals(open.Parent, row) && HeadingFor(open))
        {
            DeferHover(row);
            return;
        }

        m_deferredRow = null;
        if ((open != null) && !ReferenceEquals(open.Parent, row))
        {
            open.Close();
        }

        if (row.IsSelectable && row.IsTreeEnabled)
        {
            row.RequestFocus();
        }
        else if (IsFocusWithin)
        {
            RequestFocus();
        }

        if (row is MenuSubItem sub)
        {
            OpenSubMenuFor(sub, false);
        }
    }

    /// Whether the pointer, from where this menu last saw it to where it is now, is inside the
    /// triangle from there to the open submenu's near edge. See the file comment.
    private bool HeadingFor(Menu sub)
    {
        EventDispatcher? d = EventDispatcher;
        if (!m_pointerKnown || (d == null))
        {
            return false;
        }

        Node root = this;
        while (root.Parent != null)
        {
            root = root.Parent;
        }

        Float2 apex = m_pointerAt;
        Float2 p = root.ConvertToNodeSpace(d.MousePosition);
        Float2 sp = sub.Position;
        Float2 ss = sub.Size;

        // The side facing this menu.
        float edgeX = (sp.X >= (Position.X + (Size.X * 0.5f))) ? sp.X : sp.X + ss.X;
        Float2 b = new Float2(edgeX, sp.Y);
        Float2 c = new Float2(edgeX, sp.Y + ss.Y);

        float d1 = Side(apex, b, p);
        float d2 = Side(b, c, p);
        float d3 = Side(c, apex, p);
        bool negative = (d1 < 0.0f) || (d2 < 0.0f) || (d3 < 0.0f);
        bool positive = (d1 > 0.0f) || (d2 > 0.0f) || (d3 > 0.0f);
        return !(negative && positive) && ((p.X != apex.X) || (p.Y != apex.Y));

        static float Side(Float2 from, Float2 to, Float2 q) =>
            ((to.X - from.X) * (q.Y - from.Y)) - ((to.Y - from.Y) * (q.X - from.X));
    }

    /// The hover on `row` counts after a moment, if the pointer is still on it and has not
    /// reached the submenu.
    private void DeferHover(MenuRow row)
    {
        m_deferredRow = row;
        m_deferredFor = 0.0;
        if (m_deferring || (ActionManager == null))
        {
            return;
        }

        m_deferring = true;
        RunAction(new TickAction(elapsed =>
        {
            if (m_deferredRow == null)
            {
                m_deferring = false;
                return false;
            }

            m_deferredFor += elapsed.TotalSeconds;
            if (m_deferredFor < SafeAreaGrace)
            {
                return true;
            }

            MenuRow waited = m_deferredRow;
            m_deferredRow = null;
            m_deferring = false;
            if (waited.Hovered)
            {
                // Resting: no heading.
                m_pointerKnown = false;
                OnRowHovered(waited);
            }

            return false;
        }));
    }

    /// The outermost menu holding this one.
    private Menu RootMenu()
    {
        Menu root = this;
        for (Node? n = Parent; n != null; n = n.Parent)
        {
            if (n is Menu m)
            {
                root = m;
            }
        }

        return root;
    }

    /// Its width, its items' height, and the height it keeps.
    private partial struct Extent
    {
        public Extent()
        {
        }

        public float Width { get; set; }

        public float Content { get; set; }

        public float Height { get; set; }

        public bool Scrolls { get; set; }
    }
}
