using System;
using Diligent.Core;
using Diligent.VG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// The tool bar. Its buttons name commands (the core's command model, as menus and shortcuts do): a
// command's label, icon, checked state and availability reach them, so one command greys its
// button, its menu item and its keys at once. A tool button shows its icon (its text too when
// asked, or when it has no icon); its tooltip is its label, the keys that run it here, and, while
// its command is disabled, why.
//
// The bar lays its items out in a row (or a column) itself, so it knows what each wants whether or
// not it shows: what does not fit goes into an overflow menu at the end, the items of lowest
// overflow priority first, then from the end. An item that cannot be a menu row (a field, a combo)
// never goes; a separator shows only between items that show. A spacer (any item that grows) takes
// what is left. The bar is one focus group: Tab enters it once, the arrows move along it. It shows
// and hides its items itself (visibility); an application takes one out with Displayed = false.

/// A tool button: an icon (and its text where asked) for a command or a click.
[GuiReflect(true)]
public partial class ToolButton : Button
{
    private string m_shortcut = string.Empty;
    private string m_reason = string.Empty;
    private int m_priority;
    private bool m_showsText;
    private bool m_iconFromCommand;

    public ToolButton() => Tag = "toolbutton";

    /// Whether its text shows beside its icon (`shows-text`); without an icon it always does.
    [GuiProperty("shows-text")]
    public bool ShowsText
    {
        get => m_showsText;
        set
        {
            m_showsText = value;
            UpdateParts();
        }
    }

    /// Which items leave a full bar first (`overflow-priority`): the lowest, then the last.
    [GuiProperty("overflow-priority")]
    public int OverflowPriority
    {
        get => m_priority;
        set
        {
            m_priority = value;
            Parent?.RequestLayout();
        }
    }

    /// What it is called: its text, else its command's label (its tooltip's first line, and its
    /// row in the overflow menu).
    public string Label => Text;

    /// The keys that run its command where it is ("Ctrl+S"); empty with none.
    public string Shortcut => m_shortcut;

    /// Why its command is disabled, while it is; empty otherwise.
    public string DisabledReason => m_reason;

    /// Its own tooltip where it has one; else its label, its keys and why it is disabled.
    public override string TooltipText
    {
        get
        {
            string own = base.TooltipText;
            if (own.Length != 0)
            {
                return own;
            }

            // Its label as it is now.
            return BuildTip();
        }
    }

    public override void OnBoundCommandText(ReadOnlySpan<char> label, ReadOnlySpan<char> icon,
        ReadOnlySpan<char> shortcut)
    {
        base.OnBoundCommandText(label, icon, shortcut);
        m_shortcut = new string(shortcut);

        // Its command's icon where it has none of its own.
        if ((icon.Length != 0) && ((IconPart == null) || m_iconFromCommand))
        {
            Icon = new string(icon);
            m_iconFromCommand = true;
            UpdateParts();
        }
    }

    public override void OnBoundCommandState(BoundCommandState state)
    {
        base.OnBoundCommandState(state);
        m_reason = state.Reason;
    }

    // A part came or went (its icon, its text): whether its text shows follows.
    public override void OnChildrenChanged()
    {
        base.OnChildrenChanged();
        UpdateParts();
    }

    private void UpdateParts()
    {
        Label? text = TextPart;
        if (text != null)
        {
            text.Displayed = m_showsText || (IconPart == null);
        }
    }

    private string BuildTip()
    {
        System.Text.StringBuilder tip = new System.Text.StringBuilder(Label);
        if (m_shortcut.Length != 0)
        {
            _ = tip.Append(" (").Append(m_shortcut).Append(')');
        }

        if (m_reason.Length != 0)
        {
            _ = tip.Append('\n').Append(m_reason);
        }

        return tip.ToString();
    }
}

/// The arrow a menu button draws at its end: a part (`arrow`), hit as its button.
[GuiReflect]
public partial class ToolMenuArrow : UIWidget
{
    private bool m_divided;

    public ToolMenuArrow()
    {
        Tag = "arrow";
        HitTestVisible = false;
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.Shrink = 0.0f);
        }
    }

    /// Whether a line sets it apart (a split button's: the arrow is a button of its own).
    public bool Divided
    {
        get => m_divided;
        set
        {
            m_divided = value;
            Invalidate();
        }
    }

    public override Float2 MeasureContent(Float2 available) =>
        new Float2(m_divided ? 14.0f : 10.0f, 10.0f);

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Color color = TextColor;
        float cx = localBounds.X + (localBounds.Width * (m_divided ? 0.6f : 0.5f));
        float cy = localBounds.Y + (localBounds.Height * 0.5f);
        PathBuilder arrow = new PathBuilder();
        arrow.MoveTo(cx - 3.5f, cy - 1.5f);
        arrow.LineTo(cx + 3.5f, cy - 1.5f);
        arrow.LineTo(cx, cy + 2.5f);
        arrow.Close();
        ctx.VG.FillPath(arrow.ToPath(), color);
        if (m_divided)
        {
            Color line = color;
            line.A *= 0.4f;
            float x = IsRightToLeft
                ? (localBounds.X + localBounds.Width - 1.0f)
                : localBounds.X;
            ctx.VG.FillRect(
                new Rect(
                    x,
                    localBounds.Y + 2.0f,
                    1.0f,
                    CoreMath.Max(0.0f, localBounds.Height - 4.0f)).ToRectangle(),
                line);
        }
    }
}

/// A tool button with a menu: a drop-down (a click opens its menu) or, split, a button whose arrow
/// opens its menu while the rest runs its command. Markup's children are its menu's.
[GuiReflect(true)]
public partial class ToolMenuButton : ToolButton
{
    private readonly ToolMenuArrow m_arrow;

    private Menu? m_menu;
    private bool m_split;

    public ToolMenuButton()
    {
        Tag = "toolmenubutton";
        m_arrow = new ToolMenuArrow();
        AddChild(m_arrow);
    }

    /// Split (`split`): the arrow opens the menu and the rest runs the button's command or click.
    [GuiProperty("split")]
    public bool IsSplit
    {
        get => m_split;
        set
        {
            m_split = value;
            m_arrow.Divided = value;
        }
    }

    /// Its menu (made when first asked for).
    public Menu Menu
    {
        get
        {
            if (m_menu == null)
            {
                m_menu = new Menu();
                m_menu.SetAutoWidth(true);
            }

            return m_menu;
        }
    }

    public Node ArrowPart => m_arrow;

    public override Node ChildHost => Menu.ChildHost;

    /// Its menu while it is open, else null.
    public Menu? GetOpenMenu() => ((m_menu != null) && m_menu.IsOpen) ? m_menu : null;

    /// Opens its menu below `anchor` (itself, or the overflow button it went into).
    public void OpenMenu(Node anchor)
    {
        Menu menu = Menu;
        ShareTextStyle(menu, false);
        menu.OpenBelow(this, anchor);
    }

    public void OpenMenu() => OpenMenu(this);

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_split || OnArrow(e.Position))
        {
            e.Handled = true;
            OpenMenu();
            return;
        }

        base.OnMouseClick(e);
    }

    // Return, Space, South: a drop-down opens; a split button runs, and Down opens it.
    protected override bool OnActivate()
    {
        if (!m_split)
        {
            OpenMenu();
            return true;
        }

        return base.OnActivate();
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Modifiers == 0) && ((KeyCode)e.KeyCode == KeyCode.Down))
        {
            OpenMenu();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private bool OnArrow(Float2 world)
    {
        Float2 p = m_arrow.ConvertToNodeSpace(world);
        Float2 size = m_arrow.Size;

        // The arrow's whole end of the button, padding and all.
        const float slack = 4.0f;
        return (p.X >= -slack) && (p.X <= size.X + slack);
    }
}

/// The button at a full bar's end listing what did not fit (`overflow`).
[GuiReflect]
public partial class ToolBarOverflow : Button
{
    private bool m_vertical;

    public ToolBarOverflow()
    {
        Tag = "overflow";
        TabFocusable = true;
    }

    /// Its chevrons point down in a column (the bar sets it).
    internal bool VerticalInternal
    {
        get => m_vertical;
        set => m_vertical = value;
    }

    public override Float2 MeasureContent(Float2 available) => new Float2(12.0f, 12.0f);

    // Two chevrons toward the bar's end (down in a column).
    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        Rect c = ContentBounds;
        Color color = TextColor;
        float cx = c.X + (c.Width * 0.5f);
        float cy = c.Y + (c.Height * 0.5f);
        bool column = m_vertical;
        float dir = column ? 1.0f : (IsRightToLeft ? -1.0f : 1.0f);
        PathBuilder chevrons = new PathBuilder();
        for (int i = 0; i < 2; i++)
        {
            float o = ((i * 4.0f) - 2.0f) * dir;
            if (column)
            {
                chevrons.MoveTo(cx - 3.5f, cy + o - 1.5f);
                chevrons.LineTo(cx, cy + o + 1.5f);
                chevrons.LineTo(cx + 3.5f, cy + o - 1.5f);
            }
            else
            {
                chevrons.MoveTo(cx + o - (1.5f * dir), cy - 3.5f);
                chevrons.LineTo(cx + o + (1.5f * dir), cy);
                chevrons.LineTo(cx + o - (1.5f * dir), cy + 3.5f);
            }
        }

        ctx.VG.StrokePath(
            chevrons.ToPath(),
            color,
            new StrokeStyle(1.25f, VGLineCap.Round, VGLineJoin.Round));
    }
}
