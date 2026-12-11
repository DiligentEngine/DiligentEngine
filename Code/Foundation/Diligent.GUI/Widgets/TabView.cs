using System;

namespace Diligent.GUI;

// TabView: a TabBar over the pages its tabs show, Godot's TabContainer. Its pages are its children
// (markup's `tabpage` with a title, or AddPage), each with a tab in the bar that follows its
// title, icon and `closable`. Only the selected page is shown; the others stay alive, as they are
// (Godot's way), unless a page builds itself the first time it is shown (a content factory). A
// close request reports `tabclose` at the view, and unless a listener takes it, the page and its
// tab go. Ctrl+Tab and Ctrl+Shift+Tab cycle the pages with the focus anywhere inside the view.

/// One page of a TabView: its tab's title, icon and closable, and what it holds.
[GuiReflect(true)]
public partial class TabPage : Panel
{
    private string m_title = string.Empty;
    private string m_icon = string.Empty;
    private string m_tabClasses = string.Empty;
    private bool m_closable = true;

    // Owned by the view's bar.
    private Tab? m_tab;

    private System.Action<TabPage>? m_factory;

    public TabPage()
    {
        Tag = "tabpage";

        // What a screen reader takes it for.
        AccessRoleName = "tabpanel";

        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.Grow = 1.0f);
        }
    }

    /// Its tab's text.
    [GuiProperty("title", GuiPropertyFlags.None, "name")]
    public string Title
    {
        get => m_title;
        set
        {
            m_title = value ?? string.Empty;
            if (m_tab != null)
            {
                m_tab.Text = m_title;
            }
        }
    }

    /// Its tab's icon, by path (loaded through the GUI's resource provider).
    [GuiProperty("icon")]
    public string Icon
    {
        get => m_icon;
        set
        {
            m_icon = value ?? string.Empty;
            if (m_tab != null)
            {
                m_tab.Icon = m_icon;
            }
        }
    }

    /// Its tab can be closed.
    [GuiProperty("closable")]
    public bool Closable
    {
        get => m_closable;
        set
        {
            m_closable = value;
            if (m_tab != null)
            {
                m_tab.Closable = value;
            }
        }
    }

    /// The classes its tab carries, space-separated (a document's unsaved mark, say): the tab's
    /// own, replacing the ones set before.
    [GuiProperty("tab-class")]
    public string TabClasses
    {
        get => m_tabClasses;
        set
        {
            string classes = value ?? string.Empty;
            if (m_tab != null)
            {
                m_tab.RemoveClasses(m_tabClasses);
                m_tab.AddClasses(classes);
            }

            m_tabClasses = classes;
        }
    }

    /// Its tab (null while it is in no view).
    public Tab? Tab => m_tab;

    /// Builds what it holds the first time it is shown (a heavy page left unbuilt until wanted).
    public void SetContentFactory(System.Action<TabPage>? factory) => m_factory = factory;

    // Its tab, which then takes its title, icon, closable and classes.
    internal void Attach(Tab? tab)
    {
        m_tab = tab;
        if (tab == null)
        {
            return;
        }

        tab.Text = m_title;
        if (m_icon.Length != 0)
        {
            tab.Icon = m_icon;
        }

        tab.Closable = m_closable;
        tab.AddClasses(m_tabClasses);
    }

    internal void Realize()
    {
        if (m_factory == null)
        {
            return;
        }

        System.Action<TabPage> factory = m_factory;
        m_factory = null;
        factory(this);
    }
}

// What holds the pages: it tells its view when they change.
[GuiReflect]
public partial class TabPageHost : Panel
{
    // Its parent, which owns it.
    private readonly TabView m_view;

    public TabPageHost(TabView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        m_view = view;
        Tag = "tabpages";
        ClipChildren = true;
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Grow = 1.0f;
                s.MinHeight = LayoutLength.Px(0.0f);
            });
        }
    }

    public override void OnChildrenChanged() => m_view.SyncPages();
}

[GuiReflect(true)]
public partial class TabView : UIWidget
{
    private readonly TabBar m_bar;
    private readonly TabPageHost m_host;

    private System.Action<int>? m_onPageMoved;
    private System.Action<int>? m_onSelected;

    public TabView()
    {
        Tag = "tabview";
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.AlignItems = Align.Stretch;
            });
        }

        m_bar = new TabBar();
        using (new StyleWriteScope(m_bar))
        {
            // The strip keeps its height over pages taller than the view: a flex item shrinks in
            // proportion to its basis, so a tall page would otherwise take the strip with it.
            m_bar.EditLayoutStyle(s => s.Shrink = 0.0f);
        }

        AddChild(m_bar);
        m_host = new TabPageHost(this);
        AddChild(m_host);

        m_bar.SetOnSelectionChanged(index => ShowSelected());
        m_bar.SetOnSelected(index =>
        {
            m_onSelected?.Invoke(index);
            SendEvent(new Event(EventType.Changed, this));
        });

        m_bar.SetOnTabMoved((from, to) =>
        {
            // The pages keep the tabs' order (a script's children read as the strip does).
            Node? page = m_bar.GetTab(to)!.Page;
            if (page != null)
            {
                m_host.SetChildIndex(page, to);
            }

            m_onPageMoved?.Invoke(to);
        });

        m_bar.SetOnTabRemoved(tab =>
        {
            // Code removed the tab from the bar: its page goes with it.
            Node? page = tab.Page;
            if ((page != null) && ReferenceEquals(page.Parent, m_host))
            {
                m_host.RemoveChild(page);
            }
        });

        m_bar.SetCloseHandler(RequestClose);

        // A tab dropped here from another view brings its page.
        m_bar.SetPageAdopter((page, index) =>
            m_host.AddChildAt(page, Diligent.Core.Math.Max(0, index)));
    }

    public int PageCount => m_bar.TabCount;

    [GuiProperty("selected", GuiPropertyFlags.TwoWay)]
    public int SelectedIndex
    {
        get => m_bar.SelectedIndex;
        set => m_bar.SelectedIndex = value;
    }

    public Node? SelectedPage => GetPage(m_bar.SelectedIndex);

    [GuiProperty("close-display")]
    public string CloseDisplayName
    {
        get => m_bar.CloseDisplayName;
        set => m_bar.CloseDisplayName = value;
    }

    [GuiProperty("list-display")]
    public string ListDisplayName
    {
        get => m_bar.ListDisplayName;
        set => m_bar.ListDisplayName = value;
    }

    [GuiProperty("close-all")]
    public bool ShowsCloseAll
    {
        get => m_bar.ShowsCloseAll;
        set => m_bar.ShowsCloseAll = value;
    }

    [GuiProperty("reorderable")]
    public bool Reorderable
    {
        get => m_bar.Reorderable;
        set => m_bar.Reorderable = value;
    }

    [GuiProperty("group")]
    public string Group
    {
        get => m_bar.Group;
        set => m_bar.Group = value;
    }

    public TabBar Bar => m_bar;

    /// Markup's children are its pages.
    public override Node ChildHost => m_host;

    /// Adds a page titled `title` at the end and returns it to fill.
    public TabPage AddPage(ReadOnlySpan<char> title)
    {
        TabPage page = new TabPage
        {
            Title = title.ToString(),
        };

        m_host.AddChild(page);
        return page;
    }

    /// Adds a page made elsewhere (any node: one not a TabPage has an empty tab).
    public void AddPage(Node page) => m_host.AddChild(page);

    public void RemovePage(int index)
    {
        Node? page = GetPage(index);
        if (page != null)
        {
            m_host.RemoveChild(page);
        }
    }

    /// A page by its tab's index (the tabs' order, which a drag changes).
    public Node? GetPage(int index)
    {
        Tab? tab = m_bar.GetTab(index);
        return (tab != null) ? tab.Page : null;
    }

    /// The user selected a page (the `change` event's).
    public void SetOnSelected(System.Action<int>? callback) => m_onSelected = callback;

    /// The user dragged a page's tab to another place in the strip; `to` is where it is now.
    public void SetOnPageMoved(System.Action<int>? callback) => m_onPageMoved = callback;

    /// Asks to close a page, as its tab's close part does: `tabclose` is reported here, and unless
    /// a listener takes it, the page goes.
    public void RequestClose(int index)
    {
        Tab? tab = m_bar.GetTab(index);
        if ((tab == null) || !tab.Closable)
        {
            return;
        }

        TabEvent request = new TabEvent(EventType.TabClose, this, index);
        SendEvent(request);
        if (!request.Handled)
        {
            RemovePage(index);
        }
    }

    // The pages changed: a tab for each new one (in the pages' order), none for one gone.
    internal void SyncPages()
    {
        for (int i = m_bar.TabCount; i-- > 0;)
        {
            Tab tab = m_bar.GetTab(i)!;
            Node? page = tab.Page;
            if ((page != null) && ReferenceEquals(page.Parent, m_host))
            {
                continue;
            }

            if (page is TabPage tp)
            {
                tp.Attach(null);
            }

            tab.Page = null;
            m_bar.RemoveTab(i);
        }

        for (int i = 0; i < m_host.ChildCount; i++)
        {
            Node? page = m_host.GetChildAt(i);
            if ((page == null) || (TabOf(page) != null))
            {
                continue;
            }

            Tab tab = m_bar.InsertTab(i, default);
            tab.Page = page;
            if (page is TabPage tp)
            {
                tp.Attach(tab);
            }
        }

        ShowSelected();
    }

    // A torn-out tab of its group dropped anywhere over the view (not only its strip) goes last;
    // over the strip, the strip places it.
    protected override void OnDragQuery(DropQuery query) =>
        _ = m_bar.OfferTab(query, m_bar.TabCount);

    protected override void OnDragLeave(DragEvent e) => m_bar.ClearTabMark();

    protected override void OnDrop(DragEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        m_bar.DropTab(e.Payload);
    }

    // Its bar writes in its font (and the bar's tabs).
    protected override void OnTextStyleChange() => ShareTextStyle(m_bar, false);

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        int step = TabBar.CycleStep(e);
        if (step == 0)
        {
            return;
        }

        m_bar.CycleSelection(step);
        e.Handled = true;
    }

    private Tab? TabOf(Node page)
    {
        for (int i = 0; i < m_bar.TabCount; i++)
        {
            if (ReferenceEquals(m_bar.GetTab(i)!.Page, page))
            {
                return m_bar.GetTab(i);
            }
        }

        return null;
    }

    // The selected tab's page alone is shown (built now if it builds itself).
    private void ShowSelected()
    {
        Tab? selected = m_bar.SelectedTab;
        for (int i = 0; i < m_host.ChildCount; i++)
        {
            Node? page = m_host.GetChildAt(i);
            if (page == null)
            {
                continue;
            }

            bool shown = (selected != null) && ReferenceEquals(selected.Page, page);
            if (shown && (page is TabPage tp))
            {
                tp.Realize();
            }

            page.Displayed = shown;
        }
    }
}
