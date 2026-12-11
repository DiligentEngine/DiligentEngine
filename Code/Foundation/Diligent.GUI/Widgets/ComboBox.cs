using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.VG;

namespace Diligent.GUI;

// ComboBox: a control that shows the current selection and, when clicked, drops down a list of
// choices. Modeled on eepp's UIDropDownList (role only), built by composition: the dropdown is a
// ListBox opened as an auto popup: it stays the combo box's child while open, in the top layer,
// placed below it (above when there is more room there, shrunk to the room), so a press outside
// or Escape closes it. Picking an item sets the selection and closes the dropdown.
//
// The keyboard and the pad: Return, Space, a pad's South or Alt+Down open it with the list focused
// on the current item, where the arrows move and Return picks; closed, Up and Down step the
// selection (given back past the first and the last, so focus moves on), and a letter or a digit
// selects the next item starting with it.
//
// With nothing selected (-1: none yet, or the values it stands for differ, a property grid's
// mixed state) it shows its placeholder in the placeholder's colour.

[GuiReflect(true)]
public partial class ComboBox : UIWidget
{
    private readonly List<string> m_items = [];
    private readonly Text m_text = new Text();

    /// What bindings reading the selection follow.
    private readonly Observable m_selectedChanged = new Observable();

    // Its child while open; kept here while closed.
    private ListBox? m_dropdown;

    private int m_selected = -1;
    private float m_itemHeight = 24.0f;
    private readonly float m_dropdownMaxHeight = 160.0f;
    private Color m_boxColor = new Color(0.18f, 0.20f, 0.25f, 1.0f);
    private Color m_arrowColor = new Color(0.75f, 0.80f, 0.86f, 1.0f);

    // A text field's.
    private Color m_placeholderColor = new Color(0.55f, 0.58f, 0.62f, 1.0f);

    private string m_placeholder = string.Empty;
    private System.Action<int>? m_onChanged;

    public ComboBox()
    {
        Tag = "combobox";

        // What a screen reader takes it for.
        AccessRoleName = "combobox";

        TabFocusable = true;
        m_text.SetAlignment(TextHAlign.Start, TextVAlign.Middle);
    }

    /// A screen reader may press it.
    public override bool AccessActivates => true;

    public int ItemCount => m_items.Count;

    /// The items as one text, `|` between them (markup's and a sheet's `items`).
    [GuiProperty("items")]
    public string ItemsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            ListBox.JoinItems(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_items),
                text);

            return text.ToString();
        }

        set
        {
            m_items.Clear();
            m_dropdown?.Clear();

            List<string> items = [];
            ListBox.SplitItems(value, items);
            foreach (string item in items)
            {
                AddItem(item);
            }

            // The old selection is gone with its item: none shows.
            if (m_selected != -1)
            {
                m_selected = -1;
                ShowSelection();
                m_selectedChanged.Notify();
                Invalidate();
            }
        }
    }

    /// The selected item's index, or -1 (markup's and a sheet's `selected`; a read a binding
    /// follows). Set, it selects `index`, or none with -1.
    [GuiProperty("selected", GuiPropertyFlags.TwoWay)]
    public int SelectedIndex
    {
        get
        {
            m_selectedChanged.Track();
            return m_selected;
        }

        set
        {
            if ((value < -1) || (value >= m_items.Count))
            {
                return;
            }

            if (value == m_selected)
            {
                return;
            }

            m_selected = value;
            ShowSelection();
            Invalidate();
            m_selectedChanged.Notify();
            m_onChanged?.Invoke(value);
        }
    }

    public ReadOnlySpan<char> SelectedText =>
        ((m_selected >= 0) && (m_selected < m_items.Count)) ? m_items[m_selected] : default;

    public bool IsOpen
    {
        get
        {
            EventDispatcher? dispatcher = (m_dropdown != null) ? m_dropdown.EventDispatcher : null;
            return (dispatcher != null) && dispatcher.IsPopupOpen(m_dropdown!);
        }
    }

    /// The dropdown list (built on first open).
    public ListBox? Dropdown => m_dropdown;

    /// What shows while nothing is selected (`placeholder`).
    [GuiProperty("placeholder", GuiPropertyFlags.Translatable)]
    public string Placeholder
    {
        get => m_placeholder;
        set
        {
            m_placeholder = value ?? string.Empty;
            ShowSelection();
        }
    }

    public Color PlaceholderColor
    {
        get => m_placeholderColor;
        set
        {
            m_placeholderColor = value;
            ShowSelection();
        }
    }

    // Typed text (through the keyboard layout and an IME): the next item after the selection
    // starting with its first character, round the end.
    public override bool WantsTextInput => IsTreeEnabled && (m_items.Count != 0);

    public void AddItem(ReadOnlySpan<char> text)
    {
        m_items.Add(text.ToString());
        m_dropdown?.AddItem(text);

        // As wide as its widest item.
        RequestLayout();
    }

    /// The user picked `index` (the keys, type-ahead, the dropdown): as SelectedIndex's setter,
    /// and a `change` event when it changed, as a slider's or a field's.
    public void SelectByUser(int index)
    {
        int was = m_selected;
        SelectedIndex = index;
        if (m_selected != was)
        {
            SendEvent(new Event(EventType.Changed, this));
        }
    }

    public void SetOnSelectionChanged(System.Action<int>? callback) => m_onChanged = callback;

    public void SetItemHeight(float height) => m_itemHeight = height;

    /// Its widest item and the arrow beside it, one line of its font tall.
    public override Float2 MeasureContent(Float2 available)
    {
        float widest = 0.0f;
        CachedFont? font = Font;
        if (font != null)
        {
            foreach (string item in m_items)
            {
                widest = Diligent.Core.Math.Max(widest, font.Font.MeasureString(item));
            }
        }

        return new Float2(widest + 24.0f,
            (font != null) ? font.Font.Metrics.LineHeight : 20.0f);
    }

    /// The selection's baseline, where it draws it.
    public override float BaselineAt(Float2 size)
    {
        Thickness c = Chrome;
        return m_text.FirstBaseline(new Rect(
            c.Left,
            c.Top,
            Diligent.Core.Math.Max(0.0f, size.X - c.TotalHorizontal - 16.0f),
            Diligent.Core.Math.Max(0.0f, size.Y - c.TotalVertical)));
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // A visible box so it reads as a control even unstyled; a sheet's fill (a theme's) replaces
        // it.
        if (!BoxFills)
        {
            ctx.VG.FillRect(
                new Rectangle(localBounds.X, localBounds.Y, localBounds.Width, localBounds.Height),
                m_boxColor);
        }

        Rect b = ContentBounds;

        // The arrow at the inline end.
        bool rtl = IsRightToLeft;

        // The selection's text, leaving room for the arrow.
        m_text.Draw(ctx, Rect.MirroredIn(
            new Rect(b.X, b.Y, Diligent.Core.Math.Max(0.0f, b.Width - 16.0f), b.Height), b, rtl));

        // A small down-arrow.
        float aw = 8.0f;
        float ah = 5.0f;
        float ax = Rect.MirroredIn(
            new Rect((b.X + b.Width) - aw - 4.0f, 0.0f, aw, 0.0f), b, rtl).X;

        float ay = b.Y + ((b.Height - ah) * 0.5f);
        PathBuilder pb = new PathBuilder();
        pb.MoveTo(ax, ay);
        pb.LineTo(ax + aw, ay);
        pb.LineTo(ax + (aw * 0.5f), ay + ah);
        pb.Close();
        ctx.VG.FillPath(pb.ToPath(), m_arrowColor);
    }

    // Its selection draws in its text style; the arrow is the text's colour; the dropdown takes
    // its font.
    protected override void OnTextStyleChange()
    {
        TextStyle style = GetTextStyle();
        m_text.Font = Font;
        m_text.SetFontSelection(FontService, style.FontFamily, style.Selection);
        m_text.Direction = TextDirectionFor();
        ShowSelection();
        m_arrowColor = TextColor;
        if (m_dropdown != null)
        {
            ShareTextStyle(m_dropdown, false);
        }
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        if (IsOpen)
        {
            CloseDropdown();
        }
        else
        {
            OpenDropdown();
        }
    }

    protected override bool OnActivate()
    {
        OpenDropdown();
        return IsOpen;
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!ReferenceEquals(e.Target, this) || (m_items.Count == 0))
        {
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Down) && (e.Modifiers == Events.KeyModAlt))
        {
            e.Handled = true;
            OpenDropdown();
            return;
        }

        if (e.Modifiers != 0)
        {
            return;
        }

        int last = m_items.Count - 1;
        if ((key == KeyCode.Down) && (m_selected < last))
        {
            SelectByUser(m_selected + 1);
            e.Handled = true;
        }
        else if ((key == KeyCode.Up) && (m_selected > 0))
        {
            SelectByUser(m_selected - 1);
            e.Handled = true;
        }
        else if (Events.KeyTypesText(key))
        {
            // Its text arrives next, for type-ahead.
            e.Handled = true;
        }
    }

    protected override void OnTextInput(TextInputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!ReferenceEquals(e.Target, this) || (m_items.Count == 0) || (e.Text.Length == 0))
        {
            return;
        }

        int end = 0;
        _ = TextUtil.DecodeCodepoint(e.Text, ref end);
        ReadOnlySpan<char> typed = e.Text.AsSpan(0, end);
        e.Handled = true;

        int count = m_items.Count;
        for (int n = 1; n <= count; n++)
        {
            int i = ((m_selected + n + count) % count);
            if (Mnemonics.StartsWithIgnoringCase(m_items[i], typed))
            {
                SelectByUser(i);
                break;
            }
        }
    }

    // The selected item in the text's colour, or the placeholder in its own.
    private void ShowSelection()
    {
        bool none = (m_selected < 0) || (m_selected >= m_items.Count);
        m_text.SetString(none ? m_placeholder : m_items[m_selected]);
        m_text.Color = none ? m_placeholderColor : TextColor;
        Invalidate();
    }

    private void BuildDropdown()
    {
        if (m_dropdown != null)
        {
            return;
        }

        m_dropdown = new ListBox();
        ShareTextStyle(m_dropdown, false);
        m_dropdown.ItemHeight = m_itemHeight;
        foreach (string item in m_items)
        {
            m_dropdown.AddItem(item);
        }

        m_dropdown.SetOnItemActivated(OnPicked);
    }

    private void OpenDropdown()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher == null) || (m_items.Count == 0))
        {
            return;
        }

        BuildDropdown();

        // As wide as the combo box; as tall as its rows with its own padding and border (a sheet's
        // popup surface), measured by the layout rather than pinned, up to the most it shows.
        float width = Size.X;
        float most = m_dropdownMaxHeight;
        m_dropdown!.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(width);
            s.Height = new LayoutLength();
            s.MaxHeight = LayoutLength.Px(most);
        });

        if (m_selected >= 0)
        {
            // The current item lit, in view.
            m_dropdown.SelectedIndex = m_selected;
        }

        PopupOptions options = new PopupOptions
        {
            Anchor = this,

            // The list: the arrows move, Return picks; focus back on close.
            TakesFocus = true,

            // Measured each pass: its rows, its padding and border.
            FitContent = true,
        };

        // A struct: copied, changed, assigned back.
        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        options.Placement = placement;

        dispatcher.OpenPopup(this, m_dropdown, options);
    }

    private void CloseDropdown()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher != null) && (m_dropdown != null))
        {
            _ = dispatcher.ClosePopup(m_dropdown);
        }
    }

    private void OnPicked(int index)
    {
        SelectByUser(index);
        CloseDropdown();
    }
}
