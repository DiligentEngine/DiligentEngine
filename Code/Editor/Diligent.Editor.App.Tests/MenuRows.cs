using System.Text;
using Diligent.GUI;

namespace Diligent.Editor.App.Tests;

/// A GUI menu's rows, for comparing whole menus at once.
internal static class MenuRows
{
    /// Its rows as "Label|-|Sub&gt;": an item's text, "&gt;" after a submenu's, "-" a separator;
    /// its scroll arrows are not rows.
    internal static string Labels(Menu menu)
    {
        StringBuilder text = new StringBuilder();
        bool first = true;
        for (int i = 0; i < menu.ChildCount; i++)
        {
            Node? row = menu.GetChildAt(i);
            string label;
            bool sub = false;
            if (row is MenuSeparator)
            {
                label = "-";
            }
            else if (row is MenuSubItem subItem)
            {
                label = subItem.Text;
                sub = true;
            }
            else if (row is MenuItem item)
            {
                label = item.Text;
            }
            else
            {
                continue;
            }

            if (!first)
            {
                _ = text.Append('|');
            }

            first = false;
            _ = text.Append(label);
            if (sub)
            {
                _ = text.Append('>');
            }
        }

        return text.ToString();
    }

    /// The plain item `text` in `menu`; null with none.
    internal static MenuItem? ItemNamed(Menu menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item) && (item is not MenuSubItem)
                && (item.Text == text))
            {
                return item;
            }
        }

        return null;
    }

    /// The submenu item `text` in `menu`; null with none.
    internal static MenuSubItem? SubItemNamed(Menu menu, string text)
    {
        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuSubItem item) && (item.Text == text))
            {
                return item;
            }
        }

        return null;
    }

    internal static Menu? SubMenuNamed(Menu menu, string text) => SubItemNamed(menu, text)?.SubMenu;
}
