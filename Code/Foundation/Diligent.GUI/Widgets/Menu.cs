namespace Diligent.GUI;

// === Row base ===============================================================
// A row in a menu. Reports its preferred height and, on hover, notifies the owning menu
// (which uses it to open/close submenus). Selectable rows are the ones keyboard navigation
// and activation consider.
public abstract partial class MenuRow
{
}

public partial class MenuSeparator
{
}

public partial class MenuItem
{
}

// === Submenu item ==========================================================
// An item that owns a nested Menu, shown to its right on hover or click. It never closes the
// chain itself; hovering/clicking it asks the owning menu to open the submenu (wired by the
// menu when the item is added).
public partial class MenuSubItem
{
}

// A menu's scroll arrow: at its top or its bottom while its items do not fit the window; the
// pointer resting on it scrolls them at a steady speed (Windows's and macOS's menus).
public partial class MenuScrollArrow
{
}

[GuiReflect(true)]
public partial class Menu
{
    // Its width, its items' height, and the height it keeps: taller than the window holds (less
    // a margin), it keeps to the window and scrolls its items between two arrows, rather than
    // running off the window's edge.
    private partial struct Extent
    {
    }
}
