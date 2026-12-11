using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// TabBar: a strip of tabs, Godot's TabBar split from the container that shows pages (TabView),
// each tab a real element as zed's and eepp's are: the button core with its text and icon parts
// and a close part. A press selects a tab (`:checked` styles it); the arrows, Home and End move
// along the strip, Ctrl+Tab and Ctrl+Shift+Tab (and Ctrl+Page Down and Up) cycle round it.
// Closing is a request: the close part or a middle click reports `tabclose` (a TabEvent), and the
// tab goes unless a listener takes the event; which tabs show their close part is the bar's
// policy (never, the selected one, the hovered and selected ones, all). With `reorderable`, a tab
// dragged across a neighbour's midpoint changes places with it. In a strip of a `group` a tab
// moved past the drag threshold, any way, is a drag at once (type `gui/tab`) that the group's
// strips take, its own too (a reorder when it is `reorderable`), a mark showing where it would
// land; between tab views its page goes with it. Tabs past the strip's end scroll it (the wheel
// turns it, a selected tab is scrolled to), and a button at its end lists them all (shown while
// they overflow, or always: `list-display`); with `close-all`, a part past it asks to close every
// closable tab.
//
// A change the user makes reports `change`; code's report only to bindings, as a button's do.
//
// THE CROSS IS TabBarDetail.DrawCross, where the Beef had a free function in a `static {}` block.
// C# has no free functions and both close parts are in this file, so it is a detail method rather
// than another name on the public surface.

/// Which tabs show their close part.
public enum TabCloseDisplay : byte
{
    /// None: tabs close from code alone.
    Never,

    /// The selected tab's.
    Selected,

    /// The selected tab's and the hovered one's.
    Hover,

    /// Every closable tab's.
    Always,
}

/// When the strip's list button shows.
public enum TabListDisplay : byte
{
    /// While the tabs overflow the strip.
    Overflow,

    /// Always (a strip whose button does more than list: docking's).
    Always,
}

/// A tab's close part (`tab > close`): a cross in its text colour.
[GuiReflect]
public partial class TabCloseButton : ButtonBase
{
    public TabCloseButton()
    {
        Tag = "close";

        // The keyboard closes from the tab, not a stop of its own.
        TabFocusable = false;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(10.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        TabBarDetail.DrawCross(ctx, ContentBounds, TextColor);
    }

    // A press on it is its own: the tab under it neither selects nor starts a drag.
    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (e.Button == MouseButton.Left)
        {
            e.Handled = true;
        }
    }
}

/// One tab: the button core's text and icon, and a close part.
[GuiReflect(true)]
public partial class Tab : ButtonBase
{
    /// Points a press moves before it reorders.
    private const float DragThreshold = 4.0f;

    private readonly TabCloseButton m_close;

    // What it shows (a TabView's page), not owned.
    private Node? m_page;

    private bool m_closable = true;
    private bool m_selected;

    // A left press on it, not yet released.
    private bool m_pressing;

    // That press moved far enough to reorder.
    private bool m_dragging;

    private float m_pressX;

    // The bar told it was torn out, told again when the drag ends.
    private TabBar? m_tornFrom;

    public Tab()
    {
        Tag = "tab";

        // What a screen reader takes it for.
        AccessRoleName = "tab";

        m_close = new TabCloseButton
        {
            Displayed = false,
        };

        m_close.SetOnClick(() =>
        {
            TabBar? bar = Bar;
            bar?.RequestClose(bar.IndexOf(this));
        });

        // After its icon and text.
        AddChild(m_close);

        // Torn out (by the pointer or `drag.pick`): its bar hears it, and again when the drag ends.
        _ = AddEventListener(EventType.DragStart, e =>
        {
            TabBar? bar = Bar;
            if ((bar == null) || !ReferenceEquals(TabBar.DraggedTab(((DragEvent)e).Payload), this))
            {
                return;
            }

            m_tornFrom = bar;
            bar.TellTorn(this, true);
        });
    }

    /// It can be closed (its close part shown as the bar's policy says, a middle click).
    [GuiProperty("closable")]
    public bool Closable
    {
        get => m_closable;
        set
        {
            m_closable = value;
            UpdateClose();
        }
    }

    public bool IsSelected => m_selected;

    public override bool IsCurrentInGroup => m_selected;

    public TabCloseButton ClosePart => m_close;

    /// The bar it is in (null when it is in none).
    public TabBar? Bar
    {
        get
        {
            Node? strip = Parent;
            return (strip != null) ? (strip.Parent as TabBar) : null;
        }
    }

    /// What it shows (a TabView's page), not owned.
    public Node? Page
    {
        get => m_page;
        set => m_page = value;
    }

    public override uint WidgetStateFlags => m_selected ? WidgetStates.Checked : WidgetStates.None;

    /// The drag a tab torn out of its strip is: its value a weak reference to it, which resolves
    /// while it lives.
    public void FillTabPayload(DragPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        payload.Type = "gui/tab";
        payload.Value = TakeElementRef();
        payload.Label = Text;
        payload.Allowed = Events.DropEffectsMove;
    }

    // In a reorderable strip of no group its press reorders it: a drag from what holds it is not
    // offered. In a group's strip the press is the drag's, which it gives.
    public override bool OwnsPressDrag(Float2 local)
    {
        TabBar? bar = Bar;
        return (bar != null) && bar.Reorderable && (bar.Group.Length == 0);
    }

    /// A torn tab's ghost: its title in a `dragpreview.tab`, its own size (held where it was
    /// grabbed, so it does not jump beside the pointer).
    public override Node CreateDragPreview(DragPayload payload)
    {
        Node ghost = base.CreateDragPreview(payload);
        if (ghost is UIWidget widget)
        {
            widget.AddClass("tab");
            Float2 size = Size;
            using (new StyleWriteScope(widget))
            {
                widget.EditLayoutStyle(s =>
                {
                    s.Width = LayoutLength.Px(size.X);
                    s.Height = LayoutLength.Px(size.Y);
                });
            }
        }

        return ghost;
    }

    // A drag resting on it selects it (Godot's switch on drag hover).
    protected override bool OnDragHoverOpen(Float2 local)
    {
        TabBar? bar = Bar;
        if ((bar == null) || m_selected)
        {
            return false;
        }

        bar.SelectByUser(bar.IndexOf(this));
        return true;
    }

    /// In a strip of a group: the pointer's drag past the threshold, held where it was pressed,
    /// or picked up from the keyboard (`drag.pick`).
    protected override bool OnDragRequested(DragRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        TabBar? bar = Bar;
        if ((bar == null) || (bar.Group.Length == 0))
        {
            return false;
        }

        FillTabPayload(request.Payload);
        if (!request.FromKeyboard)
        {
            // Its ghost held where the press took it.
            request.GrabOffset = request.Press;
            request.HasGrabOffset = true;
        }

        return true;
    }

    protected override bool OnActivate()
    {
        TabBar? bar = Bar;
        bar?.SelectByUser(bar.IndexOf(this));
        return true;
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        TabBar? bar = Bar;
        if (bar == null)
        {
            return;
        }

        if (e.Button == MouseButton.Middle)
        {
            // A middle click closes it (as a browser's tabs do), where its policy shows a close.
            if (m_closable && (bar.CloseDisplay != TabCloseDisplay.Never))
            {
                bar.RequestClose(bar.IndexOf(this));
            }

            e.Handled = true;
            return;
        }

        if (e.Button != MouseButton.Left)
        {
            return;
        }

        e.Handled = true;
        RequestFocus();
        bar.SelectByUser(bar.IndexOf(this));
        m_pressing = true;
        m_dragging = false;
        m_pressX = e.Position.X;
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        TabBar? bar = Bar;

        // A group's strip: the dispatcher's drag past its threshold (OnDragRequested), not this.
        if (!m_pressing || (bar == null) || !bar.Reorderable || (bar.Group.Length != 0))
        {
            return;
        }

        if (!m_dragging && (MathF.Abs(e.Position.X - m_pressX) < DragThreshold))
        {
            return;
        }

        if (!m_dragging)
        {
            m_dragging = true;
            AddClass("dragging");
        }

        bar.DragTab(this, e.Position);
    }

    protected override void OnMouseUp(MouseEvent e)
    {
        base.OnMouseUp(e);
        EndDrag();
    }

    protected override void OnPointerCancel(MouseEvent e)
    {
        base.OnPointerCancel(e);
        EndDrag();
    }

    protected override void OnPointerCaptureLost() => EndDrag();

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        TabBar? bar = Bar;
        if ((bar == null) || (e.Modifiers != 0))
        {
            return;
        }

        int at = bar.IndexOf(this);
        int to;
        switch ((KeyCode)e.KeyCode)
        {
            // Along the strip as it runs: right to left, Left goes on to the next tab.
            case KeyCode.Left:
            case KeyCode.Right:
                to = at + InlineStep((KeyCode)e.KeyCode);
                break;

            case KeyCode.Home:
                to = 0;
                break;

            case KeyCode.End:
                to = bar.TabCount - 1;
                break;

            default:
                return;
        }

        // The arrows stop at the ends (navigation then leaves the strip); Home and End always
        // land.
        Tab? target = bar.GetTab(to);
        if (target == null)
        {
            return;
        }

        bar.SelectByUser(to);
        target.RequestFocus();
        e.Handled = true;
    }

    protected override void OnDragEnd(DragResult result)
    {
        TabBar? from = m_tornFrom;
        m_tornFrom = null;
        if (from != null)
        {
            from.TellTorn(this, false);
            from.TellDragEnded(this, result);
        }
    }

    protected override void OnPointerStateChange()
    {
        base.OnPointerStateChange();

        // The hover policy shows it while hovered.
        UpdateClose();
    }

    internal void SetSelectedState(bool selected)
    {
        if (selected == m_selected)
        {
            return;
        }

        m_selected = selected;
        MarkStyleStateDirty(StateChecked);
        UpdateClose();
        Invalidate();
    }

    internal void UpdateClose()
    {
        TabBar? bar = Bar;
        TabCloseDisplay display = (bar != null) ? bar.CloseDisplay : TabCloseDisplay.Never;

        // Shown or not by the policy, the part keeps its room while the tab is closable, so a
        // hovered tab does not grow.
        m_close.Displayed = m_closable && (display != TabCloseDisplay.Never);
        bool shown = (display == TabCloseDisplay.Always)
            || ((display == TabCloseDisplay.Selected) && m_selected)
            || ((display == TabCloseDisplay.Hover) && (m_selected || Hovered));

        m_close.Visible = shown;

        // Its closability may be what changed.
        bar?.UpdateCloseAll();
    }

    private void EndDrag()
    {
        m_pressing = false;
        if (m_dragging)
        {
            m_dragging = false;
            RemoveClass("dragging");
        }
    }
}

// The row the tabs are in: it scrolls across, its bar hidden.
[GuiReflect]
public partial class TabStrip : Panel
{
    // Its parent, which owns it.
    private readonly TabBar m_bar;

    public TabStrip(TabBar bar)
    {
        ArgumentNullException.ThrowIfNull(bar);

        m_bar = bar;
        Tag = "tabstrip";

        // What a screen reader takes it for.
        AccessRoleName = "tablist";

        // One Tab stop, the selected tab; the arrows move between tabs.
        FocusGroup = true;

        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Stretch;
                s.ColumnGap = 2.0f;
                s.Grow = 1.0f;

                // Narrower than its tabs: it scrolls.
                s.MinWidth = LayoutLength.Px(0.0f);
                s.OverflowX = Overflow.Scroll;
                s.BarWidth = ScrollbarWidth.None;
            });
        }
    }

    public override void OnChildrenChanged() => m_bar.TabsChanged();
}

// The button at the strip's end that lists every tab (shown while they overflow, or always).
[GuiReflect]
public partial class TabListButton : ButtonBase
{
    public TabListButton()
    {
        Tag = "tablist";

        // The arrows and Ctrl+Tab reach every tab already.
        TabFocusable = false;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(12.0f, 12.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        Disclosure.Draw(ctx, ContentBounds, true, TextColor, IsRightToLeft);
    }
}

// The button past the list button that closes every closable tab (`closeall`, with `close-all`;
// shown while one is closable).
[GuiReflect]
public partial class TabCloseAllButton : ButtonBase
{
    public TabCloseAllButton()
    {
        Tag = "closeall";

        // The keyboard closes tab by tab.
        TabFocusable = false;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(10.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        base.OnDraw(ctx, localBounds);
        TabBarDetail.DrawCross(ctx, ContentBounds, TextColor);
    }
}

[GuiReflect(true)]
public partial class TabBar : UIWidget
{
    private readonly TabStrip m_strip;
    private readonly TabListButton m_list;
    private readonly TabCloseAllButton m_closeAllPart;

    // The tabs as they were (to tell which left), not owned.
    private readonly List<Tab> m_known = [];

    // What bindings reading the selection follow.
    private readonly Observable m_selectedChanged = new Observable();

    private Menu? m_menu;

    // A child of the strip, which owns it.
    private Tab? m_selected;

    private TabCloseDisplay m_closeDisplay = TabCloseDisplay.Never;
    private TabListDisplay m_listDisplay = TabListDisplay.Overflow;
    private bool m_closeAll;
    private bool m_reorderable;

    // A selection asked for before its tab was there.
    private int m_pendingSelect = -1;

    // Where the selected tab is (removed, the one after it takes its place).
    private int m_selectedAt;

    private string m_group = string.Empty;
    private int m_dropIndex = -1;
    private System.Action<int>? m_onSelected;
    private System.Action<int>? m_onSelectionChanged;
    private System.Action<int, int>? m_onMoved;
    private System.Action<Tab>? m_onRemoved;
    private System.Action<int>? m_closeHandler;
    private System.Action<Node, int>? m_pageAdopter;
    private System.Action<DropQuery, Tab, int>? m_onTabOffered;
    private System.Action<Tab, int>? m_tabTaker;
    private System.Action<Tab, bool>? m_onTabTorn;
    private System.Action<Tab, DragResult>? m_onTabDragEnded;

    public TabBar()
    {
        Tag = "tabbar";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Row;
                s.AlignItems = Align.Stretch;
            });
        }

        m_strip = new TabStrip(this);
        AddChild(m_strip);
        m_list = new TabListButton
        {
            Displayed = false,
        };

        m_list.SetOnClick(OpenTabList);
        AddChild(m_list);
        m_closeAllPart = new TabCloseAllButton
        {
            Displayed = false,
        };

        m_closeAllPart.SetOnClick(CloseAll);
        AddChild(m_closeAllPart);
    }

    public int TabCount => m_strip.ChildCount;

    /// The selected tab's index (-1: none), a read a binding records. Set from code: no events.
    /// An index past the tabs waits for them (markup's `selected` is read before its tabs are
    /// made).
    [GuiProperty("selected", GuiPropertyFlags.TwoWay)]
    public int SelectedIndex
    {
        get
        {
            m_selectedChanged.Track();
            return IndexOf(m_selected);
        }

        set
        {
            m_pendingSelect = (value >= TabCount) ? value : -1;
            if (m_pendingSelect < 0)
            {
                Select(GetTab(value), false);
            }
        }
    }

    public Tab? SelectedTab => m_selected;

    /// Which tabs show their close part.
    public TabCloseDisplay CloseDisplay
    {
        get => m_closeDisplay;
        set
        {
            m_closeDisplay = value;
            for (int i = 0; i < TabCount; i++)
            {
                GetTab(i)!.UpdateClose();
            }
        }
    }

    /// "never", "selected", "hover" or "always" (markup's and a sheet's `close-display`).
    [GuiProperty("close-display")]
    public string CloseDisplayName
    {
        get => TabBarDetail.CloseDisplayNames[(int)m_closeDisplay];
        set
        {
            TabCloseDisplay display = TabCloseDisplay.Never;
            ReadOnlySpan<char> trimmed = ParseUtil.Trim(value);
            for (int i = 0; i < 4; i++)
            {
                if (trimmed.Equals(TabBarDetail.CloseDisplayNames[i], StringComparison.Ordinal))
                {
                    display = (TabCloseDisplay)i;
                }
            }

            CloseDisplay = display;
        }
    }

    /// A part past the list button closes every closable tab (markup's and a sheet's
    /// `close-all`), shown while one is closable.
    [GuiProperty("close-all")]
    public bool ShowsCloseAll
    {
        get => m_closeAll;
        set
        {
            m_closeAll = value;
            UpdateCloseAll();
        }
    }

    public Node CloseAllPart => m_closeAllPart;

    /// A tab dragged across a neighbour's midpoint changes places with it (in a group's strip,
    /// dropped back into the strip at a new place).
    [GuiProperty("reorderable")]
    public bool Reorderable
    {
        get => m_reorderable;
        set => m_reorderable = value;
    }

    /// Strips of one group take each other's tabs (torn out and dropped); empty: none.
    [GuiProperty("group")]
    public string Group
    {
        get => m_group;
        set => m_group = value ?? string.Empty;
    }

    /// Where a tab dropped here would go, while a drag of one is over the strip (-1: none).
    public int DropIndex => m_dropIndex;

    public Node Strip => m_strip;

    public Node ListButton => m_list;

    /// When the list button shows: while the tabs overflow (the default) or always.
    public TabListDisplay ListDisplay
    {
        get => m_listDisplay;
        set
        {
            m_listDisplay = value;
            RequestLayout();
        }
    }

    /// "overflow" or "always" (markup's and a sheet's `list-display`).
    [GuiProperty("list-display")]
    public string ListDisplayName
    {
        get => (m_listDisplay == TabListDisplay.Always) ? "always" : "overflow";
        set => ListDisplay = ParseUtil.Trim(value).Equals("always", StringComparison.Ordinal)
            ? TabListDisplay.Always
            : TabListDisplay.Overflow;
    }

    /// The menu of every tab, while it is open (null otherwise).
    public Menu? TabListMenu => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Markup's children are its tabs.
    public override Node ChildHost => m_strip;

    /// Adds a tab with `text` at `index` (past the end: last); the first tab is selected.
    public Tab InsertTab(int index, ReadOnlySpan<char> text)
    {
        Tab tab = new Tab
        {
            Text = text.ToString(),
        };

        _ = m_strip.AddChildAt(tab,
            (index < 0) ? m_strip.ChildCount : Diligent.Core.Math.Min(index, m_strip.ChildCount));

        // Placed after it was added, before the selection perhaps.
        m_selectedAt = Diligent.Core.Math.Max(0, IndexOf(m_selected));
        return tab;
    }

    public Tab AddTab(ReadOnlySpan<char> text) => InsertTab(-1, text);

    /// Removes a tab; were it selected, the one after it is (else the one before).
    public void RemoveTab(int index)
    {
        Tab? tab = GetTab(index);
        if (tab != null)
        {
            m_strip.RemoveChild(tab);
        }
    }

    public Tab? GetTab(int index) =>
        ((index >= 0) && (index < TabCount)) ? (m_strip.GetChildAt(index) as Tab) : null;

    public int IndexOf(Tab? tab)
    {
        int at = (tab != null) ? m_strip.GetChildIndex(tab) : Node.InvalidIndex;
        return (at == Node.InvalidIndex) ? -1 : at;
    }

    /// Moves a tab to `to` (code's: reports only to the moved callback).
    public void MoveTab(int from, int to)
    {
        Tab? tab = GetTab(from);
        if ((tab == null) || (to < 0) || (to >= TabCount) || (to == from))
        {
            return;
        }

        m_strip.SetChildIndex(tab, to);
        m_selectedAt = Diligent.Core.Math.Max(0, IndexOf(m_selected));
        m_onMoved?.Invoke(from, to);
    }

    /// Selects as the user does: reports `change` when it changes.
    public void SelectByUser(int index) => Select(GetTab(index), true);

    /// Moves the selection by `step` round the strip (Ctrl+Tab's), as the user does.
    public void CycleSelection(int step)
    {
        int count = TabCount;
        if (count == 0)
        {
            return;
        }

        int from = Diligent.Core.Math.Max(0, IndexOf(m_selected));
        SelectByUser((((from + step) % count) + count) % count);
        if ((m_selected != null) && IsFocusWithin)
        {
            m_selected.RequestFocus();
        }
    }

    /// Asks to close every closable tab, last first, each as its close part does (what the
    /// close-all part does). By place, not by tab: an owner may make its tabs again after each
    /// close (docking does), and those before the one closed keep their places.
    public void CloseAll()
    {
        for (int i = TabCount; i-- > 0;)
        {
            if ((i < TabCount) && GetTab(i)!.Closable)
            {
                RequestClose(i);
            }
        }
    }

    /// Asks to close a tab, as its close part does: `tabclose` is reported, and unless a listener
    /// takes it, the tab goes. (A TabView takes the request over.)
    public void RequestClose(int index)
    {
        Tab? tab = GetTab(index);
        if ((tab == null) || !tab.Closable)
        {
            return;
        }

        if (m_closeHandler != null)
        {
            m_closeHandler(index);
            return;
        }

        TabEvent request = new TabEvent(EventType.TabClose, this, index);
        SendEvent(request);
        if (!request.Handled)
        {
            RemoveTab(index);
        }
    }

    /// Whether it takes a dragged tab (a torn-out tab of its group), and puts the mark at
    /// `index`; what a TabView asks for a drop anywhere over it.
    public bool OfferTab(DropQuery query, int index)
    {
        ArgumentNullException.ThrowIfNull(query);

        Tab? tab = DraggedTab(query.Payload);
        TabBar? from = tab?.Bar;
        if ((from == null) || (m_group.Length == 0)
            || !string.Equals(from.Group, Group, StringComparison.Ordinal)
            || (ReferenceEquals(from, this) && !m_reorderable))
        {
            return false;
        }

        query.Accept(DropEffect.Move);
        query.Place = index;
        if (m_onTabOffered != null)
        {
            m_onTabOffered(query, tab!, index);
            if (query.Refused)
            {
                SetDropIndex(-1);

                // Answered: the walk ends with the reason.
                return true;
            }

            if (query.Effect == DropEffect.None)
            {
                SetDropIndex(-1);

                // Passed on: what holds the strip is asked.
                return false;
            }
        }

        SetDropIndex(index);
        return true;
    }

    /// Clears the mark (the drag left).
    public void ClearTabMark() => SetDropIndex(-1);

    /// Takes the dragged tab at the marked place.
    public void DropTab(DragPayload payload)
    {
        Tab? tab = DraggedTab(payload);
        TabBar? from = tab?.Bar;
        int index = m_dropIndex;
        SetDropIndex(-1);
        if ((from == null) || (index < 0))
        {
            return;
        }

        if (m_tabTaker != null)
        {
            m_tabTaker(tab!, index);
            return;
        }

        if (ReferenceEquals(from, this))
        {
            // Within the strip: before the tab at `index` (its own place counted out).
            int at = IndexOf(tab);
            MoveTab(at, (index > at) ? (index - 1) : index);
            SelectByUser(IndexOf(tab));
            return;
        }

        Node? page = tab!.Page;
        if ((page != null) && (m_pageAdopter != null))
        {
            // Between tab views: the page moves, and its view makes its tab here. Its old view
            // lets the tab go with it.
            page.RemoveFromParent();
            m_pageAdopter(page, index);
            SelectByUser(Diligent.Core.Math.Min(index, TabCount - 1));
            return;
        }

        // Between bars: the tab itself moves.
        _ = m_strip.AddChildAt(tab, Diligent.Core.Math.Min(index, TabCount));
        SelectByUser(IndexOf(tab));
    }

    /// Takes the page of a tab dropped here from another view (a TabView's): the page goes to it
    /// at an index, and its tab comes with it.
    public void SetPageAdopter(System.Action<Node, int>? adopter) => m_pageAdopter = adopter;

    /// Asked when a tab of its group is offered at `index` (accepted already): it may refuse it,
    /// saying why, pass it on (its effect set back to none: what holds the strip is asked), or say
    /// what the drop would do (the query's Reason). An owner that keeps where tabs are elsewhere
    /// (docking) answers with its own rules.
    public void SetOnTabOffered(System.Action<DropQuery, Tab, int>? offered) =>
        m_onTabOffered = offered;

    /// Takes a dropped tab over: the bar moves nothing, the taker does (`index` counted with every
    /// tab where it is, the dropped one too when it is this bar's).
    public void SetTabTaker(System.Action<Tab, int>? taker) => m_tabTaker = taker;

    /// A tab of its own was torn out as a drag (`torn`), or that drag ended, dropped or not (the
    /// tab may be in another bar by then): an owner may hide or dim it meanwhile. A tab not
    /// displayed is no place for a drop.
    public void SetOnTabTorn(System.Action<Tab, bool>? torn) => m_onTabTorn = torn;

    /// How the drag of a tab torn out of it ended (after it hears the tab is no longer torn): an
    /// owner that does something with a tab let go outside every window (docking floats it).
    public void SetOnTabDragEnded(System.Action<Tab, DragResult>? ended) =>
        m_onTabDragEnded = ended;

    /// The user selected a tab (the `change` event's).
    public void SetOnSelected(System.Action<int>? callback) => m_onSelected = callback;

    /// Each change of the selection, the user's or code's (what shows a tab's page follows it).
    public void SetOnSelectionChanged(System.Action<int>? callback) =>
        m_onSelectionChanged = callback;

    /// A tab moved, by a drag or MoveTab.
    public void SetOnTabMoved(System.Action<int, int>? callback) => m_onMoved = callback;

    /// A tab left the bar (closed, or removed by code).
    public void SetOnTabRemoved(System.Action<Tab>? callback) => m_onRemoved = callback;

    /// Takes close requests over (a TabView's): the bar then neither reports nor closes.
    public void SetCloseHandler(System.Action<int>? handler) => m_closeHandler = handler;

    /// Lists every tab in a menu below the list button; picking one selects it.
    public void OpenTabList()
    {
        m_menu = new Menu();
        ShareTextStyle(m_menu, false);
        m_menu.SetAutoWidth(true);
        for (int i = 0; i < TabCount; i++)
        {
            int at = i;
            _ = m_menu.AddCheckItem(GetTab(i)!.Text, ReferenceEquals(GetTab(i), m_selected),
                on => SelectByUser(at));
        }

        m_menu.OpenBelow(this, m_list);
    }

    // The list button shows while the tabs overflow the strip (or always).
    public override void OnLayout()
    {
        LayoutChildren();
        bool shown = (m_listDisplay == TabListDisplay.Always) || (m_strip.ScrollRange.X > 0.5f);
        if (shown == m_list.Displayed)
        {
            return;
        }

        m_list.Displayed = shown;
        LayoutChildren();
        if (m_selected != null)
        {
            m_strip.ScrollIntoView(m_selected);
        }
    }

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("drop-indicator");
    }

    /// The dragged tab a payload carries (a `gui/tab` drag), while it lives; else null.
    internal static Tab? DraggedTab(DragPayload payload)
    {
        if (!string.Equals(payload.Type, "gui/tab", StringComparison.Ordinal)
            || (payload.Value is not Node.ElementRef weak))
        {
            return null;
        }

        return (weak.Table != null)
            ? (weak.Table.Resolve(weak.Slot, weak.Generation) as Tab)
            : null;
    }

    // Ctrl+Tab and Ctrl+Page Down: on; Ctrl+Shift+Tab and Ctrl+Page Up: back (0: neither).
    internal static int CycleStep(KeyEvent e)
    {
        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Tab) && (e.Modifiers == Events.KeyModCtrl))
        {
            return 1;
        }

        if ((key == KeyCode.Tab) && (e.Modifiers == (Events.KeyModCtrl | Events.KeyModShift)))
        {
            return -1;
        }

        if ((e.Modifiers == Events.KeyModCtrl)
            && ((key == KeyCode.PageDown) || (key == KeyCode.PageUp)))
        {
            return (key == KeyCode.PageDown) ? 1 : -1;
        }

        return 0;
    }

    // The close-all part shows while it is asked for and a tab is closable.
    internal void UpdateCloseAll()
    {
        bool any = false;
        for (int i = 0; (i < TabCount) && !any; i++)
        {
            any = GetTab(i)!.Closable;
        }

        m_closeAllPart.Displayed = m_closeAll && any;
    }

    // A tab of its own torn out, or back (Tab's, which tells it).
    internal void TellTorn(Tab tab, bool torn) => m_onTabTorn?.Invoke(tab, torn);

    internal void TellDragEnded(Tab tab, DragResult result) =>
        m_onTabDragEnded?.Invoke(tab, result);

    // The strip's tabs changed: new ones take its font, a removed selection moves on, and each
    // that left is reported (a removed tab is still alive here: the strip holds it across this
    // call).
    internal void TabsChanged()
    {
        List<Tab> gone = [];
        foreach (Tab known in m_known)
        {
            if (IndexOf(known) < 0)
            {
                gone.Add(known);
            }
        }

        m_known.Clear();
        for (int i = 0; i < TabCount; i++)
        {
            Tab tab = GetTab(i)!;
            m_known.Add(tab);
            ShareTextStyle(tab, false);
            tab.UpdateClose();
        }

        UpdateCloseAll();
        if ((m_selected != null) && (IndexOf(m_selected) < 0))
        {
            m_selected.SetSelectedState(false);
            m_selected = null;
            int next = Diligent.Core.Math.Min(m_selectedAt, TabCount - 1);
            if (next >= 0)
            {
                Select(GetTab(next), false);
            }
            else
            {
                m_selectedChanged.Notify();
                m_onSelectionChanged?.Invoke(-1);
            }
        }
        else if ((m_pendingSelect >= 0) && (m_pendingSelect < TabCount))
        {
            int pending = m_pendingSelect;
            m_pendingSelect = -1;
            Select(GetTab(pending), false);
        }
        else if ((m_selected == null) && (TabCount > 0) && (m_pendingSelect < 0))
        {
            // None asked for yet (one asked for waits: its page is not shown, nor built, on the
            // way).
            Select(GetTab(0), false);
        }
        else if (m_selected != null)
        {
            // A tab added before it moved it.
            m_selectedAt = IndexOf(m_selected);
        }

        if (m_onRemoved != null)
        {
            foreach (Tab tab in gone)
            {
                m_onRemoved(tab);
            }
        }
    }

    // A drag of `tab` with the pointer at `world`: past a neighbour's midpoint, they change
    // places.
    internal void DragTab(Tab tab, Float2 world)
    {
        ArgumentNullException.ThrowIfNull(tab);

        // In the tab's space, which moves with it.
        float x = tab.ConvertToNodeSpace(world).X;
        int at = IndexOf(tab);
        Tab? next = GetTab(at + 1);
        Tab? previous = GetTab(at - 1);

        float Midpoint(Tab other) => other.Position.X - tab.Position.X + (other.Size.X * 0.5f);

        // (Until the strip lays out again the two keep their old places, and the test after a
        // move is against the new neighbour's, so a tab never changes back on the same move.)
        // The next tab is toward the inline end: the left in right to left.
        float way = IsRightToLeft ? -1.0f : 1.0f;
        if ((next != null) && ((way * x) > (way * Midpoint(next))))
        {
            MoveTab(at, at + 1);
        }
        else if ((previous != null) && ((way * x) < (way * Midpoint(previous))))
        {
            MoveTab(at, at - 1);
        }
    }

    // Its tabs and its menu write in its font.
    protected override void OnTextStyleChange()
    {
        for (int i = 0; i < TabCount; i++)
        {
            ShareTextStyle(GetTab(i)!, false);
        }
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        int step = CycleStep(e);
        if (step == 0)
        {
            return;
        }

        CycleSelection(step);
        e.Handled = true;
    }

    // A torn-out tab of its group: taken, the mark where it would land.
    protected override void OnDragQuery(DropQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        _ = OfferTab(query, InsertionIndex(query.Local));
    }

    protected override void OnDragLeave(DragEvent e) => SetDropIndex(-1);

    protected override void OnDrop(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        DropTab(e.Payload);
    }

    // The mark between the tabs where a dropped tab would land.
    public override void OnDrawAbove(DrawContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (m_dropIndex < 0)
        {
            return;
        }

        PartStyle part = GetPartStyle("drop-indicator");
        Color color = part.HasBackground
            ? part.Box.BackgroundColor
            : new Color(0.31f, 0.61f, 1.0f, 1.0f);

        // At the inline start of the tab it would go before, else past the last one's end.
        bool rtl = IsRightToLeft;
        float x = 0.0f;
        Tab? at = GetTab(m_dropIndex);
        Tab? last = GetTab(TabCount - 1);
        if (at != null)
        {
            Rect r = at.ScreenBounds;
            x = ConvertToNodeSpace(new Float2(rtl ? (r.X + r.Width) : r.X, 0.0f)).X;
        }
        else if (last != null)
        {
            Rect r = last.ScreenBounds;
            x = ConvertToNodeSpace(new Float2(rtl ? r.X : (r.X + r.Width), 0.0f)).X;
        }

        ctx.VG.FillRect(new Rectangle(x - 1.0f, 0.0f, 2.0f, Size.Y), color);
    }

    private void Select(Tab? tab, bool byUser)
    {
        if (ReferenceEquals(tab, m_selected))
        {
            return;
        }

        m_selected?.SetSelectedState(false);
        m_selected = tab;
        if (tab != null)
        {
            m_selectedAt = IndexOf(tab);
            tab.SetSelectedState(true);
            m_strip.ScrollIntoView(tab);
        }

        m_selectedChanged.Notify();
        int index = IndexOf(tab);
        m_onSelectionChanged?.Invoke(index);
        if (!byUser)
        {
            return;
        }

        m_onSelected?.Invoke(index);
        SendEvent(new Event(EventType.Changed, this));
    }

    private void SetDropIndex(int index)
    {
        if (index == m_dropIndex)
        {
            return;
        }

        m_dropIndex = index;
        Invalidate();
    }

    // Where a tab dropped at `local` (the bar's space) would go: before the first tab whose
    // middle lies past it toward the inline end.
    private int InsertionIndex(Float2 local)
    {
        Float2 world = ConvertToWorldSpace(local);
        float way = IsRightToLeft ? -1.0f : 1.0f;
        for (int i = 0; i < TabCount; i++)
        {
            Tab tab = GetTab(i)!;
            if (!tab.Displayed)
            {
                // Hidden (torn out): counted, but no place of its own.
                continue;
            }

            Rect r = tab.ScreenBounds;
            if ((way * world.X) < (way * (r.X + (r.Width * 0.5f))))
            {
                return i;
            }
        }

        return TabCount;
    }
}

/// What TabBar.cs keeps out of the public surface.
internal static partial class TabBarDetail
{
    /// By TabCloseDisplay.
    public static readonly string[] CloseDisplayNames = ["never", "selected", "hover", "always"];

    /// A cross in `color` filling `area` (the close parts').
    public static void DrawCross(DrawContext ctx, Rect area, Color color)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        float s = Diligent.Core.Math.Min(area.Width, area.Height) * 0.5f;
        float cx = area.X + (area.Width * 0.5f);
        float cy = area.Y + (area.Height * 0.5f);
        PathBuilder cross = new PathBuilder();
        cross.MoveTo(cx - s, cy - s);
        cross.LineTo(cx + s, cy + s);
        cross.MoveTo(cx + s, cy - s);
        cross.LineTo(cx - s, cy + s);
        ctx.VG.StrokePath(cross.ToPath(), color,
            new StrokeStyle(1.5f, VGLineCap.Round, VGLineJoin.Round));
    }
}
