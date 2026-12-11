using System;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// An item that owns a nested menu, and a menu's scroll arrow.
//
// A SUBMENU ITEM NEVER CLOSES THE CHAIN ITSELF. Hovering or clicking it ASKS the owning menu to
// open the submenu, through a callback the menu wires when the item is added, because only the
// menu knows which submenu is open and what closing it would mean for the rest of the chain.
//
// A CLICK OPENS IT AND NEVER CLOSES IT, which differs from every other toggle in the GUI. A menu
// item's click is a commitment to go deeper; clicking it again while its submenu is open would
// shut the thing the pointer is on its way to.
//
// THE ARROW KEY THAT GOES IN IS THE INLINE-END ONE, not Right. It arrives as the `menu.right` or
// `menu.left` command from the keymap, and the item compares the command against its own direction:
// in right-to-left, Left goes in and Right goes back out. A command that does not match is
// propagated so the menu above can act on it.
//
// IT IS LIT WHILE ITS SUBMENU IS OPEN as well as while focused, because focus has gone INTO the
// submenu by then and the parent row would otherwise look unselected while its child is showing.
//
// THE SCROLL ARROW IS A HOVER, NOT A PRESS. The pointer resting on it scrolls at a steady speed,
// as Windows's and macOS's menus do, so the tick starts on the pointer entering and ends when it
// leaves. It is hidden from a screen reader entirely: a reader's keys move through the items and
// scroll the menu as they go, so the arrows are furniture it should not announce.
//
// AN ARROW AT THE END OF ITS TRAVEL IS DIMMED RATHER THAN REMOVED, so the menu's height does not
// change as it scrolls.

/// An item that owns a nested Menu, shown to its inline end on hover or click.
public partial class MenuSubItem : MenuItem
{
    /// Not owned: the Menu holds it.
    private Menu? m_subMenu;

    private System.Action<bool>? m_onOpen;
    private readonly Color m_arrowColor = new Color(0.80f, 0.84f, 0.90f, 1.0f);

    public MenuSubItem()
    {
        Tag = "menusubmenu";

        // The arrow toward where its submenu opens. See the file comment.
        OnCommand(Keys.MenuRightCommand, (ref CommandEvent command) =>
            Across(true, ref command));
        OnCommand(Keys.MenuLeftCommand, (ref CommandEvent command) =>
            Across(false, ref command));
    }

    public Menu? SubMenu
    {
        get => m_subMenu;
        set => m_subMenu = value;
    }

    public Color ArrowColor => m_arrowColor;

    /// Lit while its submenu is open too, focus having gone into it.
    public override bool IsLit => base.IsLit || ((m_subMenu != null) && m_subMenu.IsOpen);

    /// The inline-end arrow goes in; the other is propagated. See the file comment.
    public void Across(bool right, ref CommandEvent e)
    {
        if (right != IsRightToLeft)
        {
            OnActivate();
        }
        else
        {
            e.Propagate = true;
        }
    }

    /// The menu installs this to open the submenu; true from the keys, when its first item then
    /// takes focus.
    public void SetOnOpenSubMenu(System.Action<bool>? callback) => m_onOpen = callback;

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);

        // An arrow in the inline-end pad, pointing toward where the submenu opens.
        Rect b = LocalBounds;
        bool rtl = IsRightToLeft;
        const float ArrowWidth = 5.0f;
        const float ArrowHeight = 8.0f;
        float ax = b.X + b.Width - ArrowWidth - 6.0f;
        float ay = b.Y + ((b.Height - ArrowHeight) * 0.5f);

        PathBuilder pb = new PathBuilder();
        pb.MoveTo(Rect.MirroredX(ax, b, rtl), ay);
        pb.LineTo(Rect.MirroredX(ax, b, rtl), ay + ArrowHeight);
        pb.LineTo(Rect.MirroredX(ax + ArrowWidth, b, rtl), ay + (ArrowHeight * 0.5f));
        pb.Close();

        ctx.VG.FillPath(pb.ToPath(), m_arrowColor);
    }

    /// A click opens it, and never closes it. See the file comment.
    protected override void Activate() => m_onOpen?.Invoke(false);

    /// Return, Space or the inline-end arrow open it and go in.
    protected override bool OnActivate()
    {
        m_onOpen?.Invoke(true);
        return true;
    }
}

/// A menu's scroll arrow, at its top or bottom while its items do not fit the window.
public partial class MenuScrollArrow : UIWidget
{
    /// Points a second.
    private const float Speed = 360.0f;

    private readonly bool m_up;
    private bool m_live = true;
    private bool m_ticking;
    private Color m_face = new Color(0.16f, 0.17f, 0.21f, 1.0f);
    private Color m_arrow = new Color(0.80f, 0.84f, 0.90f, 1.0f);
    private System.Action<float>? m_onScroll;

    public MenuScrollArrow(bool up)
    {
        m_up = up;
        Tag = "menuscroll";
        TabFocusable = false;

        // A screen reader's keys scroll the menu as they move. See the file comment.
        AccessHidden = true;
    }

    /// Whether it can scroll further its way; dimmed at the end rather than removed.
    public bool Live
    {
        get => m_live;
        set
        {
            if (value == m_live)
            {
                return;
            }

            m_live = value;
            Invalidate();
        }
    }

    public void SetOnScroll(System.Action<float>? scroll) => m_onScroll = scroll;

    public void SetColors(Color face, Color arrow)
    {
        m_face = face;
        m_arrow = arrow;
        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        ctx.VG.FillRect(
            new Rectangle(localBounds.X, localBounds.Y, localBounds.Width, localBounds.Height),
            m_face);

        float cx = localBounds.X + (localBounds.Width * 0.5f);
        float cy = localBounds.Y + (localBounds.Height * 0.5f);
        const float W = 5.0f;
        const float H = 3.0f;

        PathBuilder pb = new PathBuilder();
        pb.MoveTo(cx - W, m_up ? cy + H : cy - H);
        pb.LineTo(cx + W, m_up ? cy + H : cy - H);
        pb.LineTo(cx, m_up ? cy - H : cy + H);
        pb.Close();

        Color arrow = m_arrow;
        arrow.A *= m_live ? 1.0f : 0.35f;
        ctx.VG.FillPath(pb.ToPath(), arrow);
    }

    /// The pointer resting on it scrolls. See the file comment.
    protected override void OnPointerStateChange()
    {
        base.OnPointerStateChange();
        if (!Hovered || m_ticking)
        {
            return;
        }

        m_ticking = true;
        RunAction(new TickAction(elapsed =>
        {
            if (!Hovered)
            {
                m_ticking = false;
                return false;
            }

            m_onScroll?.Invoke((m_up ? -Speed : Speed) * (float)elapsed.TotalSeconds);
            return true;
        }));
    }
}
