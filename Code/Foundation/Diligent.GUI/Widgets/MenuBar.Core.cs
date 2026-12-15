using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// A horizontal strip of buttons, each opening a Menu below it: the classic application menu bar.
//
// THE BAR TRACKS NO CHAIN, because the popup stack does. Clicking a button opens its menu as a
// popup of that button; pressing the button again, outside the menu, closes it WITHOUT reopening,
// since the stack consumes the press before the button sees it. While a menu is open, hovering
// another button switches: opening that menu closes the other, because the other does not hold the
// new one's button, and the closed menu's notice clears the bar's state.
//
// A BARE HOVER MUST NOT DROP A MENU. Hovering only switches when a menu is ALREADY open, so moving
// the pointer across the bar with nothing open does nothing at all.
//
// THE STATE IS CLEARED BY THE MENU'S OWN CLOSE NOTICE, not by whatever closed it. A menu can close
// for reasons the bar never sees, a press outside or Escape among them, so the bar listens for the
// close rather than trying to be told by every caller.
//
// ITS KEYS ARE BINDINGS IN THE MENU KEY CONTEXT, shared with Menu itself, and an open menu
// PROPAGATES the inline arrows up to the bar, which is how Left and Right move between menus while
// one is open rather than only between buttons.
//
// RELAYOUT SNAPS TO THE DEVICE GRID. The layout rounds a node's box to device pixels, so sizing
// the bar back to the fractional width it measured would ask for a layout again on every frame;
// within a pixel of its size, it is that size.

public partial class MenuBar : UIWidget
{
    private readonly List<BarEntry> m_entries = [];

    private Menu? m_current;

    /// Its button; not owned.
    private Button? m_currentButton;

    private Node? m_markupHost;
    private float m_barHeight = 28.0f;
    private float m_hPad = 12.0f;
    private readonly Color m_barColor = new Color(0.13f, 0.15f, 0.18f, 1.0f);

    public MenuBar()
    {
        Tag = "menubar";

        // What a screen reader takes it for.
        AccessRoleName = "menubar";

        // Its own face, which a sheet's replaces.
        SetBox(NodeBox.FilledBox(m_barColor, new NodeBox()));

        // Its keys are bindings in the menu key context. See the file comment.
        KeyContext = Keys.MenuKeyContext;

        OnCommand(Keys.MenuLeftCommand, (ref CommandEvent command) => Along(false));
        OnCommand(Keys.MenuRightCommand, (ref CommandEvent command) => Along(true));
        OnCommand(Keys.MenuDownCommand, (ref CommandEvent command) =>
        {
            if (!OpenFromButton())
            {
                command.Propagate = true;
            }
        });
    }

    public int MenuCount => m_entries.Count;

    public Menu? CurrentMenu => m_current;

    /// Its height, which a sheet sets as `bar-height`.
    [GuiProperty("bar-height")]
    public float BarHeight
    {
        get => m_barHeight;
        set
        {
            m_barHeight = Diligent.Core.Math.Max(1.0f, value);
            Relayout();
        }
    }

    /// Each button's padding either side of its text, which a sheet sets as `item-padding`.
    [GuiProperty("item-padding")]
    public float ItemPadding
    {
        get => m_hPad;
        set
        {
            m_hPad = Diligent.Core.Math.Max(0.0f, value);
            Relayout();
        }
    }

    /// Markup's children are its menus, each taken as it arrives.
    public override Node ChildHost
    {
        get
        {
            m_markupHost ??= new MarkupChildHost(host =>
            {
                while (host.ChildCount != 0)
                {
                    Node? child = host.GetChildAt(0);
                    if (child == null)
                    {
                        break;
                    }

                    host.RemoveChild(child);
                    if (child is Menu menu)
                    {
                        AdoptMenu(menu, menu.Title);
                    }
                }
            });

            return m_markupHost;
        }
    }

    public Button? ButtonAt(int index) =>
        (index < m_entries.Count) ? m_entries[index].BarButton : null;

    public Menu? MenuAt(int index) =>
        (index < m_entries.Count) ? m_entries[index].BarMenu : null;

    /// F10: its first button takes focus.
    public override bool EnterFromKeyboard()
    {
        if ((m_entries.Count == 0) || !IsTreeVisible || !IsTreeEnabled)
        {
            return false;
        }

        m_entries[0].BarButton!.RequestFocus();
        return true;
    }

    /// Adds a top-level menu with its button label and gives back the empty Menu to fill.
    public Menu AddMenu(ReadOnlySpan<char> text)
    {
        Menu menu = new Menu();
        _ = AddEntry(menu, text, ownsMenu: true);
        return menu;
    }

    /// Takes `menu`, made elsewhere, under a new button titled `text`. The menu stays its maker's:
    /// ClearMenus lets go of it without ending it.
    public Menu AdoptMenu(Menu menu, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(menu);
        return AddEntry(menu, text, ownsMenu: false);
    }

    private Menu AddEntry(Menu menu, ReadOnlySpan<char> text, bool ownsMenu)
    {

        Button button = new Button { Text = text.ToString() };
        ShareTextStyle(button, false);

        // Flat bar styling; the class beats the button tag.
        button.AddClass("menubutton");

        ShareTextStyle(menu, false);
        button.SetOnClick(() => ToggleMenu(button, menu));
        button.AddEventListener(EventType.MouseEnter, e => HoverMenu(button, menu));

        // The bar's state is cleared by the menu's own notice. See the file comment.
        menu.SetOnClosed(reason => OnMenuClosed(menu));

        AddChild(button);
        m_entries.Add(new BarEntry(button, menu, ownsMenu));
        Relayout();
        return menu;
    }

    /// Its menus, none. An open one closes first.
    ///
    /// ENDED, NOT ONLY REMOVED: the buttons the bar made, and the menus it made, are disposed. A
    /// removed node lives on until nothing holds it, and what a menu's items capture (an action, a
    /// creator) with it; an editor rebuilding its menus as a plugin's code unloads needs the old
    /// ones gone now, or that code stays loaded.
    public void ClearMenus()
    {
        m_current?.Close();

        foreach (BarEntry e in m_entries)
        {
            e.BarButton!.Dispose();

            // One made elsewhere may outlive the bar, so it tells it nothing now and is left to
            // its maker.
            e.BarMenu!.SetOnClosed(null);
            if (e.OwnsMenu)
            {
                e.BarMenu.Dispose();
            }
        }

        m_entries.Clear();
        m_current = null;
        m_currentButton = null;
        Relayout();
    }

    /// Its buttons sit where Relayout puts them, left to right; right to left, mirrored.
    ///
    /// BOTH OVERRIDES WERE MISSING: with no OnLayout a right-to-left bar ran its buttons from the
    /// left like any other, and with no OnSizeChange a bar resized after its buttons were placed
    /// left them where they were. A DirectionTests case found the first.
    public override void OnLayout()
    {
        LayoutChildren();
        if (!IsRightToLeft)
        {
            return;
        }

        foreach (BarEntry e in m_entries)
        {
            Button button = e.BarButton!;
            button.Position = new Diligent.Core.Float2(
                Size.X - button.Position.X - button.Size.X, button.Position.Y);
        }
    }

    public override void OnSizeChange() => Relayout();

    /// Its buttons and their menus take its font.
    protected override void OnTextStyleChange()
    {
        foreach (BarEntry e in m_entries)
        {
            ShareTextStyle(e.BarButton!, false);
            if (e.BarMenu != null)
            {
                ShareTextStyle(e.BarMenu, false);
            }
        }

        Relayout();
    }

    private void ToggleMenu(Button button, Menu menu)
    {
        if (ReferenceEquals(m_current, menu))
        {
            // Close reaches OnMenuClosed, which clears the bar state.
            menu.Close();
        }
        else
        {
            OpenMenu(button, menu);
        }
    }

    private void HoverMenu(Button button, Menu menu)
    {
        // Only switch when a menu is already open. See the file comment.
        if ((m_current != null) && !ReferenceEquals(m_current, menu))
        {
            OpenMenu(button, menu);
        }
    }

    private void OpenMenu(Button button, Menu menu)
    {
        EventDispatcher? d = EventDispatcher;
        bool fromKeys = (d != null) && d.IsUsingKeyboard;

        menu.OpenBelow(button, button);
        if (fromKeys)
        {
            menu.FocusFirstItem();
        }

        // Opening closed any previous menu, whose OnMenuClosed cleared the state and deselected
        // its button; now the new one is recorded.
        m_current = menu;
        m_currentButton = button;
        button.AddClass("selected");
    }

    /// Down on a focused button with no menu open opens its menu and goes in.
    private bool OpenFromButton()
    {
        int at = FocusedEntry();
        if ((at < 0) || (m_current != null) || !m_entries[at].BarButton!.IsFocused)
        {
            return false;
        }

        BarEntry e = m_entries[at];
        OpenMenu(e.BarButton!, e.BarMenu!);
        e.BarMenu!.FocusFirstItem();
        return true;
    }

    /// The entry whose button holds the focus, its open menu included, or -1.
    private int FocusedEntry()
    {
        for (int i = 0; i < m_entries.Count; i++)
        {
            if (m_entries[i].BarButton!.IsFocusWithin)
            {
                return i;
            }
        }

        return -1;
    }

    private void Along(bool right)
    {
        int at = FocusedEntry();
        if ((at < 0) || (m_entries.Count == 0))
        {
            return;
        }

        int count = m_entries.Count;
        bool onward = right != IsRightToLeft;
        int next = (at + (onward ? 1 : -1) + count) % count;
        BarEntry e = m_entries[next];

        if (m_current != null)
        {
            // The open one closes: it does not hold this button.
            OpenMenu(e.BarButton!, e.BarMenu!);
            e.BarMenu!.FocusFirstItem();
        }
        else
        {
            e.BarButton!.RequestFocus();
        }
    }

    private void OnMenuClosed(Menu menu)
    {
        if (!ReferenceEquals(m_current, menu))
        {
            return;
        }

        m_currentButton?.RemoveClass("selected");
        m_current = null;
        m_currentButton = null;
    }

    private void Relayout()
    {
        float x = 0.0f;
        foreach (BarEntry e in m_entries)
        {
            float w = ((e.BarButton!.TextPart != null)
                ? e.BarButton.TextPart.MeasureText().X
                : 0.0f) + (m_hPad * 2.0f);

            e.BarButton.Position = new Float2(x, 0.0f);
            e.BarButton.Size = new Float2(w, m_barHeight);
            x += w;
        }

        // Within a device pixel of its size it IS that size. See the file comment.
        float pixel = 1.0f / Diligent.Core.Math.Max(PixelScale, 0.01f);
        if ((Diligent.Core.Math.Abs(Size.X - x) >= pixel)
            || (Diligent.Core.Math.Abs(Size.Y - m_barHeight) >= pixel))
        {
            Size = new Float2(x, m_barHeight);
        }
    }

    private partial struct BarEntry
    {
        public BarEntry(Button button, Menu menu, bool ownsMenu)
        {
            BarButton = button;
            BarMenu = menu;
            OwnsMenu = ownsMenu;
        }

        /// Its child.
        public Button? BarButton { get; }

        /// Held by the bar.
        public Menu? BarMenu { get; }

        /// Whether the bar made the menu (AddMenu), and so ends it as it clears.
        public bool OwnsMenu { get; }
    }
}
