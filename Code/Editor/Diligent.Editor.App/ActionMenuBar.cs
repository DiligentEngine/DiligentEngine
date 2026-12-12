using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

/// The menu bar GENERATED from the action registry.
/// Every action with a MenuPath ("File/Save", "Scene/Simulate/Play") lands in the menu its first
/// segment names, the rest as nested submenus. The application declares its menus' order
/// (SetMenuOrder: names, and "*" where every other menu goes), so a domain's menu (Scene), or an
/// extension's, registered later still lands before Help; without a declaration, and for the menus
/// "*" holds, the order their names first appear among the registrations (a menu holding only
/// leading items after them). Items order by MenuOrder, registration order breaking ties, with a
/// separator between order bands (hundreds), each showing its effective chord. The bar is built again
/// when the registry changes (a registration, a rebind); as a menu opens, its items' enabled and
/// checked states are asked of the registry, so they are its answer at that moment; every item
/// executes through the registry, the one funnel. A menu may carry LEADING items that are not
/// actions, a list-driven set such as File &gt; New &lt;creator&gt;, through AddLeadingItems; they come
/// first, then a separator.
public sealed class ActionMenuBar : IDisposable
{
    /// BORROWED: the window owns the bar, the context the registry; both outlive this.
    private readonly MenuBar m_bar;

    private readonly EditorActionRegistry m_actions;

    private readonly List<Leading> m_leading = [];

    /// SetMenuOrder: names, "*" for every other menu.
    private readonly List<string> m_order = [];

    /// The action items of the bar as built.
    private readonly List<ActionItem> m_items = [];

    private readonly List<KnownSubMenu> m_subMenus = [];

    /// The bar again when the registry changes.
    private Effect? m_changed;

    public ActionMenuBar(MenuBar bar, EditorActionRegistry actions)
    {
        ArgumentNullException.ThrowIfNull(bar);
        ArgumentNullException.ThrowIfNull(actions);
        m_bar = bar;
        m_actions = actions;
        m_changed = new Effect(() =>
        {
            m_actions.TrackChanges();

            // The registry is all it follows: what building the bar reads (its buttons' text) is not
            // recorded, so only a registration or a rebind builds it again.
            Observer.Untracked(Rebuild);
        });
    }

    /// The bar is left empty and the registry no longer reaches this.
    public void Dispose()
    {
        m_changed?.Dispose();
        m_changed = null;

        // The menus' opening hooks capture this, and a menu may outlive the bar's reference.
        for (int i = 0; i < m_bar.MenuCount; i++)
        {
            m_bar.MenuAt(i)?.SetOnOpening(null);
        }

        foreach (KnownSubMenu known in m_subMenus)
        {
            known.SubMenu.SetOnOpening(null);
        }

        m_bar.ClearMenus();
    }

    /// Items that are not actions, at the top of `menu` (made when absent): the list-driven sets.
    /// Made again with the bar.
    public void AddLeadingItems(string menu, System.Action<Menu> items)
    {
        m_leading.Add(new Leading
        {
            Title = menu,
            Items = items,
        });
        Rebuild();
    }

    /// The top level menus' order: these names in this order, "*" where every menu not named goes
    /// (in the order it first appears; at the end when there is no "*"). A name with no actions and
    /// no leading items makes no menu.
    public void SetMenuOrder(ReadOnlySpan<string> order)
    {
        m_order.Clear();
        foreach (string name in order)
        {
            m_order.Add(name);
        }

        Rebuild();
    }

    /// The whole bar from the registry: the menus and their items.
    public void Rebuild()
    {
        m_bar.ClearMenus();
        m_items.Clear();
        m_subMenus.Clear();

        // The menus there are, in the order their names first appear among the actions; a menu that
        // holds only leading items comes after them.
        List<string> present = [];
        foreach (EditorActionDeclaration action in m_actions.Actions)
        {
            if (action.MenuPath.Length > 0)
            {
                string top = TopLevel(action.MenuPath);
                if (!present.Contains(top))
                {
                    present.Add(top);
                }
            }
        }

        foreach (Leading leading in m_leading)
        {
            if (!present.Contains(leading.Title))
            {
                present.Add(leading.Title);
            }
        }

        // Then laid out by the declared order; a name declared twice is one menu.
        List<string> titles = [];
        bool restPlaced = false;
        foreach (string entry in m_order)
        {
            if (entry == "*")
            {
                PlaceUndeclared(present, titles);
                restPlaced = true;
            }
            else if (present.Contains(entry) && !titles.Contains(entry))
            {
                titles.Add(entry);
            }
        }

        if (!restPlaced)
        {
            PlaceUndeclared(present, titles);
        }

        foreach (string title in titles)
        {
            Fill(title, m_bar.AddMenu(title));
        }
    }

    /// What each action item of `menu` shows that the registry answers at the moment: enabled (and
    /// why not), and checked for a checkable one.
    public void Refresh(Menu menu)
    {
        foreach (ActionItem item in m_items)
        {
            if (item.Holder != menu)
            {
                continue;
            }

            item.Row.Enabled = m_actions.IsEnabled(item.Action.Id);

            // Why it is disabled, when it says.
            StringBuilder why = new StringBuilder();
            m_actions.DisabledReason(item.Action.Id, why);
            item.Row.Tooltip = why.ToString();
            if (item.Row.Checkable)
            {
                item.Row.SetCheckedSilently(m_actions.IsChecked(item.Action.Id));
            }
        }
    }

    private static string TopLevel(string path)
    {
        int slash = path.IndexOf('/', StringComparison.Ordinal);
        return (slash >= 0) ? path[..slash] : path;
    }

    private static string Rest(string path)
    {
        int slash = path.IndexOf('/', StringComparison.Ordinal);
        return (slash >= 0) ? path[(slash + 1)..] : string.Empty;
    }

    /// The present menus the declared order does not name, in the order they first appear.
    private void PlaceUndeclared(List<string> present, List<string> titles)
    {
        foreach (string name in present)
        {
            bool declared = false;
            foreach (string entry in m_order)
            {
                if (entry == name)
                {
                    declared = true;
                    break;
                }
            }

            if (!declared && !titles.Contains(name))
            {
                titles.Add(name);
            }
        }
    }

    /// The items of one top level menu.
    private void Fill(string title, Menu menu)
    {
        bool any = false;
        foreach (Leading leading in m_leading)
        {
            if (leading.Title == title)
            {
                leading.Items?.Invoke(menu);
                any = menu.ItemCount > 0;
            }
        }

        // This menu's actions in MenuOrder, registration order breaking ties, nested by the rest of
        // their path.
        List<(EditorActionDeclaration Action, int Index)> ordered = [];
        for (int i = 0; i < m_actions.Actions.Count; i++)
        {
            EditorActionDeclaration action = m_actions.Actions[i];
            if ((action.MenuPath.Length > 0) && (TopLevel(action.MenuPath) == title))
            {
                ordered.Add((action, i));
            }
        }

        ordered.Sort((a, b) => (a.Action.MenuOrder != b.Action.MenuOrder)
            ? a.Action.MenuOrder.CompareTo(b.Action.MenuOrder)
            : a.Index.CompareTo(b.Index));
        if (any && (ordered.Count > 0))
        {
            menu.AddSeparator();
        }

        int band = 0;
        bool first = true;
        foreach ((EditorActionDeclaration action, int _) in ordered)
        {
            int thisBand = action.MenuOrder / 100;
            if (!first && (thisBand != band))
            {
                menu.AddSeparator();
            }

            band = thisBand;
            first = false;
            AddItem(menu, Rest(action.MenuPath), action);
        }

        Watch(menu);
    }

    /// As it opens, its items' states are the registry's answer.
    private void Watch(Menu menu) => menu.SetOnOpening(Refresh);

    /// `path` is the part after the top level menu: "Save", or "Simulate/Play" (a submenu
    /// "Simulate" holding "Play", found when present, made when not).
    private void AddItem(Menu menu, string path, EditorActionDeclaration action)
    {
        string head = TopLevel(path);
        string tail = Rest(path);
        if (tail.Length == 0)
        {
            // Captures the registry, not this: the item needs nothing of the bar to run.
            EditorActionRegistry registry = m_actions;
            MenuItem item = menu.AddItem(head, () => _ = registry.Execute(action.Id));
            item.Shortcut = m_actions.Shortcut(action.Id).ToString();
            if (action.Checked != null)
            {
                item.Checkable = true;
                item.SetCheckedSilently(m_actions.IsChecked(action.Id));
            }

            item.Enabled = m_actions.IsEnabled(action.Id);
            m_items.Add(new ActionItem(menu, item, action));
            return;
        }

        Menu? submenu = null;
        foreach (KnownSubMenu known in m_subMenus)
        {
            if ((known.Parent == menu) && (known.Title == head))
            {
                submenu = known.SubMenu;
                break;
            }
        }

        if (submenu == null)
        {
            submenu = menu.AddSubMenu(head);
            m_subMenus.Add(new KnownSubMenu(menu, head, submenu));
            Watch(submenu);
        }

        AddItem(submenu, tail, action);
    }

    private sealed class Leading
    {
        /// The menu's title.
        public string Title = string.Empty;

        public System.Action<Menu>? Items;
    }

    /// An action's item, and the menu (or submenu) it is in. Borrowed: the bar's menus hold them.
    private readonly struct ActionItem
    {
        public ActionItem(Menu holder, MenuItem row, EditorActionDeclaration action)
        {
            Holder = holder;
            Row = row;
            Action = action;
        }

        public Menu Holder { get; }

        public MenuItem Row { get; }

        /// The registry's.
        public EditorActionDeclaration Action { get; }
    }

    /// A submenu made from a path segment, so the actions after it under the same segment find it.
    private readonly struct KnownSubMenu
    {
        public KnownSubMenu(Menu parent, string title, Menu subMenu)
        {
            Parent = parent;
            Title = title;
            SubMenu = subMenu;
        }

        public Menu Parent { get; }

        public string Title { get; }

        public Menu SubMenu { get; }
    }
}
