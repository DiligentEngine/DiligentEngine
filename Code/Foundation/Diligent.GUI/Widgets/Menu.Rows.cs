using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// The rows a menu holds: a divider, an activatable item, and the base they share.
//
// A ROW IS LIT WHEN FOCUSED, NOT WHEN HOVERED, and that is a deliberate choice rather than an
// oversight. The pointer moves the FOCUS to the row it enters, so the pointer and the keys share
// one highlight; two rows lit at once, the keys' and the pointer's, was ambiguous about what
// Return would do.
//
// AN ITEM TAKES TYPED TEXT WHILE IT IS FOCUSED, which is what WantsTextInput says, because the
// menu's type-ahead and access keys read the text its focused item receives. A menu with no
// focused item would otherwise have nowhere for typing to land.
//
// THE GUTTER AND THE RIGHT PAD ARE COLUMNS, not padding. The gutter holds the check mark or the
// icon and the right pad holds the shortcut's end or a submenu arrow, so every row's text starts
// at the same place whether or not that row has a check.
//
// THE LABEL KEEPS OUT OF THE SHORTCUT'S COLUMN. Squeezed, it ends in an ellipsis BEFORE the
// shortcut rather than running under it, which is why the label's rectangle is narrowed by the
// shortcut's measured width plus the gap rather than simply sharing the inner rect.
//
// THE CHECK MARK IS PLACED MIRRORED BUT DRAWN UNMIRRORED. A tick is a tick in Arabic too; only
// which side of the row it sits on changes.
//
// AN ITEM'S WIDTH MAY CHANGE AFTER IT IS BUILT, when a shortcut is filled in as a menu opens or
// when a font arrives, so the menu installs a callback rather than measuring once. That is also
// why the text style hook ends by reporting it.
//
// ACTIVATION NEEDS NO HOLD ON ITS ANCESTORS, where the Beef took a reference to every one of them.
// The order still matters: the user's action runs, then the event ROUTES through the ancestors, and
// the action may have closed the menu in between. The Beef had to hold them because closing the
// menu deleted them and the route would have walked freed memory; here the collector frees nothing
// the route can still reach, and a node taken out of the tree simply has a null parent, so the
// route is shorter rather than unsafe.

/// A row in a menu: its preferred height, and a hover hook the owning menu wires.
public abstract partial class MenuRow : UIWidget
{
    private System.Action? m_onHovered;

    public abstract float RowHeight { get; }

    /// Whether keyboard navigation and activation consider it.
    public virtual bool IsSelectable => false;

    /// Called whenever the pointer enters it; the menu wires this.
    public void SetOnHovered(System.Action? callback) => m_onHovered = callback;

    protected override void OnMouseEnter(MouseEvent e) => m_onHovered?.Invoke();
}

/// A divider line, which nothing can pick.
[GuiReflect(true)]
public partial class MenuSeparator : MenuRow
{
    private readonly float m_height = 9.0f;
    private Color m_line = new Color(0.32f, 0.34f, 0.40f, 1.0f);

    public MenuSeparator()
    {
        Tag = "menuseparator";

        // What a screen reader takes it for.
        AccessRoleName = "separator";
    }

    public override float RowHeight => m_height;

    public Color LineColor
    {
        get => m_line;
        set
        {
            m_line = value;
            Invalidate();
        }
    }

    /// Theming part: the line.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);
        outParts.Add("line");
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        Rect b = LocalBounds;
        float y = b.Y + (b.Height * 0.5f);
        GetPartStyle("line").Draw(ctx,
            new Rect(b.X + 8.0f, y, Diligent.Core.Math.Max(0.0f, b.Width - 16.0f), 1.0f),
            NodeBox.FilledBox(m_line, new NodeBox()));
    }
}

/// An activatable row: text, and an optional check mark, icon or shortcut.
[GuiReflect(true)]
public partial class MenuItem : MenuRow
{
    /// The inline-start column, holding the check or the icon.
    protected const float Gutter = 22.0f;

    /// The inline-end column, holding the shortcut's end or a submenu arrow.
    protected const float RightPad = 14.0f;

    /// Between a label and its shortcut.
    protected const float ShortcutGap = 24.0f;

    private readonly Text m_text = new Text();
    private readonly Text m_shortcut = new Text();

    /// Its access key.
    private uint m_mnemonic;
    private int m_mnemonicStart;
    private int m_mnemonicEnd;

    private Drawable? m_icon;
    private bool m_checkable;
    private bool m_checked;
    private float m_rowHeight = 26.0f;
    private Color m_highlight = new Color(0.24f, 0.40f, 0.62f, 1.0f);
    private readonly Color m_checkColor = new Color(0.88f, 0.90f, 0.94f, 1.0f);

    private System.Action? m_onPicked;
    private System.Action? m_onActivated;
    private System.Action<bool>? m_onToggled;
    private System.Action? m_onWidthChanged;

    /// Its text and its shortcut are its command's.
    private bool m_textFromCommand;
    private bool m_shortcutFromCommand;

    public MenuItem()
    {
        Tag = "menuitem";

        // What a screen reader takes it for.
        AccessRoleName = "menuitem";

        // The keyboard and the pad walk the items; a disabled one is skipped.
        TabFocusable = true;

        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Middle);
        m_shortcut.SetAlignment(TextHAlign.End, TextVAlign.Middle);
    }

    /// A screen reader may press it.
    public override bool AccessActivates => true;

    /// Its text as it shows, with the ampersand taken out; set, an ampersand marks its access
    /// key and a doubled one is a literal ampersand.
    [GuiProperty("", GuiPropertyFlags.Translatable, "name")]
    public string Text
    {
        get => m_text.GetString();
        set
        {
            Mnemonic mnemonic = new Mnemonic();
            Mnemonics.Parse(value, mnemonic);
            m_mnemonic = mnemonic.Key;
            m_mnemonicStart = mnemonic.Start;
            m_mnemonicEnd = mnemonic.End;
            m_text.SetString(mnemonic.Shown);
            Invalidate();
            WidthMayHaveChanged();
        }
    }

    public override uint Mnemonic => m_mnemonic;

    /// Focused, it takes typed text for its menu. See the file comment.
    public override bool WantsTextInput => IsTreeEnabled;

    public string Shortcut
    {
        get => m_shortcut.GetString();
        set
        {
            m_shortcut.SetString(value);
            Invalidate();
            WidthMayHaveChanged();
        }
    }

    public Drawable? Icon => m_icon;

    public Color HighlightColor
    {
        get => m_highlight;
        set => m_highlight = value;
    }

    /// A leading check mark.
    [GuiProperty("checkable")]
    public bool Checkable
    {
        get => m_checkable;
        set
        {
            m_checkable = value;
            Invalidate();
        }
    }

    /// Set, it calls the toggle callback when it changes.
    [GuiProperty("checked")]
    public bool Checked
    {
        get => m_checked;
        set
        {
            if (m_checked == value)
            {
                return;
            }

            m_checked = value;
            MarkStyleStateDirty(StateChecked);
            Invalidate();
            m_onToggled?.Invoke(m_checked);
        }
    }

    public override uint WidgetStateFlags =>
        (m_checkable && m_checked) ? WidgetStates.Checked : WidgetStates.None;

    public override float RowHeight => m_rowHeight;

    public override bool IsSelectable => true;

    /// Preferred width for auto-sizing: the gutter, the text, the shortcut column and the pad.
    public float PreferredWidth
    {
        get
        {
            float textW = m_text.Measure().X;
            float shortcutW = (m_shortcut.GetString().Length > 0)
                ? m_shortcut.Measure().X + ShortcutGap
                : 0.0f;

            return Gutter + textW + shortcutW + RightPad;
        }
    }

    /// Lit when focused, or when a submenu item's submenu is open. See the file comment.
    public virtual bool IsLit => IsFocused;

    /// Its icon; null means none.
    public void SetIcon(Drawable? icon)
    {
        m_icon = icon;
        Invalidate();
    }

    public void SetRowHeight(float height) =>
        m_rowHeight = Diligent.Core.Math.Max(1.0f, height);

    /// Sets the checked state without the callback, for initialisation.
    public void SetCheckedSilently(bool on)
    {
        if (on != m_checked)
        {
            MarkStyleStateDirty(StateChecked);
        }

        m_checked = on;
        Invalidate();
    }

    public override void OnBoundCommandState(BoundCommandState state)
    {
        Enabled = state.Available;
        if (m_checkable)
        {
            SetCheckedSilently(state.Checked);
        }
    }

    public void SetOnToggled(System.Action<bool>? callback) => m_onToggled = callback;

    /// An item bound to a command shows its label where it has no text of its own, its keys where
    /// it has no shortcut of its own, and its icon.
    public override void OnBoundCommandText(ReadOnlySpan<char> label, ReadOnlySpan<char> icon,
        ReadOnlySpan<char> shortcut)
    {
        if ((Text.Length == 0) || m_textFromCommand)
        {
            Text = label.ToString();
            m_textFromCommand = true;
        }

        if ((Shortcut.Length == 0) || m_shortcutFromCommand)
        {
            Shortcut = shortcut.ToString();
            m_shortcutFromCommand = true;
        }

        if (icon.Length != 0)
        {
            ResourceProvider? resources = ResourceProvider;
            if (resources != null)
            {
                // An SVG drawn as paths, at any size.
                Drawable? picture = Pictures.PictureDrawable(resources, icon);
                if (picture != null)
                {
                    SetIcon(picture);
                }
            }
        }
    }

    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (name.Equals("text", StringComparison.Ordinal))
        {
            Text = value.ToString();
        }
        else if (name.Equals("shortcut", StringComparison.Ordinal))
        {
            Shortcut = value.ToString();
        }
        else
        {
            return base.SetMarkupAttribute(name, value);
        }

        return true;
    }

    /// The user's action, run before the menu closes.
    public void SetOnPicked(System.Action? callback) => m_onPicked = callback;

    /// The menu installs this: its text, shortcut or text style changed, so its width may have.
    /// See the file comment.
    public void SetOnWidthChanged(System.Action? callback) => m_onWidthChanged = callback;

    /// The menu installs this to close the whole chain after activation.
    public void SetOnActivated(System.Action? callback) => m_onActivated = callback;

    /// Theming part: the lit row's background. Its text goes through the style hook.
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);
        outParts.Add("highlight");
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect b = LocalBounds;
        if (IsLit)
        {
            GetPartStyle("highlight").Draw(ctx, b,
                NodeBox.FilledBox(m_highlight, new NodeBox()));
        }

        // The gutter at the inline start, the pad at the end.
        bool rtl = IsRightToLeft;

        // The gutter: a check mark where checked, else an icon where set.
        if (m_checkable && m_checked)
        {
            DrawCheck(ctx, b, rtl);
        }
        else if (m_icon != null)
        {
            float s = Diligent.Core.Math.Max(0.0f, Gutter - 8.0f);
            m_icon.Draw(ctx, Rect.MirroredIn(
                new Rect(b.X + 4.0f, b.Y + ((b.Height - s) * 0.5f), s, s), b, rtl));
        }

        // Text and shortcut share the inner rect, their opposite alignments following the
        // direction.
        Rect inner = Rect.MirroredIn(
            new Rect(b.X + Gutter, b.Y,
                Diligent.Core.Math.Max(0.0f, b.Width - Gutter - RightPad), b.Height),
            b, rtl);

        if (m_mnemonicEnd > m_mnemonicStart)
        {
            // Its access key underlined while access keys show.
            bool shown = AreMnemonicsShown;
            m_text.SetUnderline(shown ? m_mnemonicStart : 0, shown ? m_mnemonicEnd : 0);
        }

        // The label keeps out of the shortcut's column. See the file comment.
        Rect label = inner;
        if (m_shortcut.GetString().Length > 0)
        {
            float column = Diligent.Core.Math.Min(inner.Width,
                m_shortcut.Measure().X + ShortcutGap);
            label.Width = Diligent.Core.Math.Max(0.0f, inner.Width - column);
            if (rtl)
            {
                label.X = inner.X + column;
            }
        }

        m_text.Draw(ctx, label);
        if (m_shortcut.GetString().Length > 0)
        {
            m_shortcut.Draw(ctx, inner);
        }
    }

    /// Its label and shortcut draw in its text style.
    protected override void OnTextStyleChange()
    {
        UINode.TextStyle style = GetTextStyle();

        m_text.Font = Font;
        m_text.SetFontSelection(FontService, style.FontFamily, style.Selection);
        m_shortcut.Font = Font;
        m_shortcut.SetFontSelection(FontService, style.FontFamily, style.Selection);

        m_text.Direction = TextDirectionFor();
        m_shortcut.Direction = TextDirectionFor();
        m_text.Color = TextColor;
        m_shortcut.Color = TextColor;

        // A font that arrives widens it.
        WidthMayHaveChanged();
    }

    /// Its menu measures again.
    protected void WidthMayHaveChanged() => m_onWidthChanged?.Invoke();

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        Activate();
    }

    /// Return, Space and a pad's South, as a click.
    protected override bool OnActivate()
    {
        Activate();
        return true;
    }

    /// Runs the item: toggles where checkable, fires the user's action, then closes the chain.
    protected virtual void Activate()
    {
        if (HasCommand)
        {
            // A bound command decides its own checked state.
            RunBoundCommand();
        }
        else if (m_checkable)
        {
            Checked = !m_checked;
        }

        m_onPicked?.Invoke();

        // It BUBBLES, through the menu to what opened it, so one listener hears a whole menu's
        // items and the event's id says which.
        RouteEvent(new ItemEvent(EventType.ItemActivate, this, -1, new ModelIndex()));

        m_onActivated?.Invoke();
    }

    /// A check mark stroked inside the gutter. See the file comment: placed mirrored, drawn
    /// unmirrored.
    private void DrawCheck(DrawContext ctx, Rect b, bool rtl)
    {
        float cx = Rect.MirroredX(b.X + (Gutter * 0.5f), b, rtl);
        float cy = b.Y + (b.Height * 0.5f);

        PathBuilder pb = new PathBuilder();
        pb.MoveTo(cx - 4.0f, cy);
        pb.LineTo(cx - 1.0f, cy + 3.5f);
        pb.LineTo(cx + 5.0f, cy - 4.0f);

        ctx.VG.StrokePath(pb.ToPath(), m_checkColor, new StrokeStyle(1.6f));
    }
}
