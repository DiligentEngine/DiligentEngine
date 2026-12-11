using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;

namespace Diligent.GUI;

// ListBox: a scrollable, single-selection list of text items. Modeled on eepp's UIListBox (role
// only). Built by composition on the existing pieces: it scrolls itself (`overflow-y: auto`), its
// content one ListBoxItem (a selectable Label) per entry, stacked by index. Clicking a row selects
// it; when focused, Up and Down move the selection and scroll it into view. Scrolling brings the
// scrollbar, the wheel and the clipping for free. Virtualized item rendering (for very large
// lists) is a follow-up: here every item is a real row widget.

// One selectable row. Internal to the ListBox; a Label tagged "listboxitem", so a sheet can style
// its rows (`listboxitem:hover`) apart from the labels around the list.
public partial class ListBoxItem : Label
{
    private readonly PartStyle m_selectionStyle = new PartStyle();

    private int m_index = -1;
    private bool m_selected;
    private Color m_highlight = new Color(0.24f, 0.40f, 0.62f, 1.0f);
    private System.Action<int>? m_onPicked;

    public ListBoxItem()
    {
        Tag = "listboxitem";

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(this))
        {
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }
    }

    public int Index
    {
        get => m_index;
        set => m_index = value;
    }

    public bool SelectedRow
    {
        get => m_selected;
        set
        {
            if (value == m_selected)
            {
                return;
            }

            m_selected = value;
            Invalidate();
        }
    }

    public Color HighlightColor
    {
        get => m_highlight;
        set
        {
            m_highlight = value;
            Invalidate();
        }
    }

    public void SetOnPicked(System.Action<int>? callback) => m_onPicked = callback;

    /// The list's listbox::selection style, which a selected row draws under its text (a copy is
    /// taken).
    public void SetSelectionStyle(PartStyle style)
    {
        m_selectionStyle.Set(style);
        Invalidate();
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        if (m_selected)
        {
            m_selectionStyle.Draw(ctx, LocalBounds,
                NodeBox.FilledBox(m_highlight, new NodeBox()));
        }

        base.OnDraw(ctx, localBounds);
    }

    protected override void OnMouseClick(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        e.Handled = true;
        m_onPicked?.Invoke(m_index);
    }
}

// A list of selectable rows, and the bar-separated item text a sheet or markup writes.
//
// SPLITITEMS AND JOINITEMS LIVE HERE AND ItemView CALLS THEM, which looks backwards, since
// ItemView is the base class. It is where the Beef put them, and the reason holds: the
// bar-separated text is an AUTHORING convenience for simple lists, not part of the model
// abstraction, so the base class borrows the parser rather than owning it.
//
// AN EMPTY ITEM IS KEPT EXCEPT AT THE END. `a||b` is three items, the middle one blank, because a
// writer who typed two bars meant a blank row; but `a|b|` is two, since a trailing bar reads as a
// separator someone stopped after rather than a blank row they wanted.
[GuiReflect(true)]
public partial class ListBox : UIWidget
{
    // Non-owning (its children).
    private readonly List<ListBoxItem> m_items = [];

    private float m_itemHeight = 24.0f;
    private int m_selected = -1;
    private Color m_panelColor = new Color(0.13f, 0.14f, 0.17f, 1.0f);
    private Color m_highlightColor = new Color(0.24f, 0.40f, 0.62f, 1.0f);
    private System.Action<int>? m_onChanged;
    private System.Action<int>? m_onActivated;

    public ListBox()
    {
        Tag = "listbox";

        // What a screen reader takes it for.
        AccessRoleName = "list";

        TabFocusable = true;

        // Its rows stacked in a column, as wide as the list, scrolling when they overflow it. Its
        // own values, which a sheet returns to.
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.OverflowY = Overflow.Auto);
            TextColor = new Color(0.88f, 0.90f, 0.94f, 1.0f);
        }
    }

    public float ItemHeight
    {
        get => m_itemHeight;
        set
        {
            m_itemHeight = Diligent.Core.Math.Max(1.0f, value);
            foreach (ListBoxItem item in m_items)
            {
                item.EditLayoutStyle(s => s.Height = LayoutLength.Px(m_itemHeight));
            }
        }
    }

    public int ItemCount => m_items.Count;

    /// The items as one text, `|` between them (markup's and a sheet's `items`).
    [GuiProperty("items")]
    public string ItemsText
    {
        get
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < m_items.Count; i++)
            {
                if (i > 0)
                {
                    text.Append('|');
                }

                text.Append(m_items[i].Text);
            }

            return text.ToString();
        }

        set
        {
            Clear();
            List<string> items = [];
            SplitItems(value, items);
            foreach (string item in items)
            {
                AddItem(item);
            }
        }
    }

    public int SelectedIndex
    {
        get => m_selected;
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

            if (m_selected >= 0)
            {
                m_items[m_selected].SelectedRow = false;
            }

            m_selected = value;
            if (m_selected >= 0)
            {
                m_items[m_selected].SelectedRow = true;
                ScrollToItem(m_selected);
            }

            m_onChanged?.Invoke(m_selected);
        }
    }

    /// `text` split on `|`, each part trimmed. See the class comment on empty items.
    public static void SplitItems(ReadOnlySpan<char> text, List<string> outItems)
    {
        ArgumentNullException.ThrowIfNull(outItems);

        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if ((i == text.Length) || (text[i] == '|'))
            {
                ReadOnlySpan<char> item = ParseUtil.Trim(text[start..i]);
                if ((item.Length != 0) || (i < text.Length))
                {
                    outItems.Add(item.ToString());
                }

                start = i + 1;
            }
        }
    }

    /// `items` as one text, `|` between them, appended to `outText`.
    public static void JoinItems(ReadOnlySpan<string> items, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        for (int i = 0; i < items.Length; i++)
        {
            if (i > 0)
            {
                outText.Append('|');
            }

            outText.Append(items[i]);
        }
    }

    public void AddItem(ReadOnlySpan<char> text)
    {
        ListBoxItem item = new ListBoxItem
        {
            Text = text.ToString(),
        };

        ShareTextStyle(item);
        item.HighlightColor = m_highlightColor;
        item.SetSelectionStyle(GetPartStyle("selection"));

        // Its own values, which a sheet returns to.
        using (new StyleWriteScope(item))
        {
            item.Padding = new Thickness(8.0f, 0.0f, 8.0f, 0.0f);
            item.Index = m_items.Count;
            item.SetOnPicked(index =>
            {
                SelectedIndex = index;
                m_onActivated?.Invoke(index);
            });

            item.EditLayoutStyle(s => s.Height = LayoutLength.Px(m_itemHeight));
            AddChild(item);
            m_items.Add(item);
        }
    }

    public void Clear()
    {
        // First: each removal is told to OnChildrenChanged.
        m_items.Clear();
        m_selected = -1;
        RemoveAllChildren();
    }

    public ReadOnlySpan<char> GetItem(int index) =>
        (index < m_items.Count) ? m_items[index].Text : default;

    public void SetOnSelectionChanged(System.Action<int>? callback) => m_onChanged = callback;

    /// An item chosen, not just selected: clicked, or Return, Space or a pad's South on the list.
    public void SetOnItemActivated(System.Action<int>? callback) => m_onActivated = callback;

    // Theming: listbox::selection = the row-selection highlight (its text style reaches the rows).
    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("selection");
    }

    // Opaque so the list (and a dropdown built on it) paints over whatever is behind it, unless a
    // sheet gives it a fill of its own (a theme's).
    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!BoxFills)
        {
            ctx.VG.FillRect(
                new Rectangle(localBounds.X, localBounds.Y, localBounds.Width, localBounds.Height),
                m_panelColor);
        }

        base.OnDraw(ctx, localBounds);
    }

    /// A row taken out other than by Clear (a script destroying it) leaves the list: the rows
    /// after it close up, and the selection follows its row or clears with it. The row being
    /// removed is still alive here, so every entry can be asked where it is.
    public override void OnChildrenChanged()
    {
        base.OnChildrenChanged();

        int kept = 0;
        int selected = -1;
        for (int i = 0; i < m_items.Count; i++)
        {
            ListBoxItem item = m_items[i];
            if (!ReferenceEquals(item.Parent, this))
            {
                continue;
            }

            if (i == m_selected)
            {
                selected = kept;
            }

            item.Index = kept;
            m_items[kept++] = item;
        }

        if (kept == m_items.Count)
        {
            return;
        }

        m_items.RemoveRange(kept, m_items.Count - kept);
        m_selected = selected;
    }

    // Its rows draw the selection in listbox::selection's style.
    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        if (part.Equals("selection", StringComparison.Ordinal))
        {
            PartStyle style = GetPartStyle("selection");
            foreach (ListBoxItem item in m_items)
            {
                item.SetSelectionStyle(style);
            }
        }
    }

    // Its items show its font and colour (a sheet's inheritance gives them the same).
    protected override void OnTextStyleChange()
    {
        foreach (ListBoxItem item in m_items)
        {
            ShareTextStyle(item);
        }
    }

    protected override bool OnActivate()
    {
        if ((m_selected < 0) || (m_onActivated == null))
        {
            return false;
        }

        m_onActivated(m_selected);
        return true;
    }

    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!ReferenceEquals(e.Target, this))
        {
            return;
        }

        switch ((KeyCode)e.KeyCode)
        {
            // An arrow at the list's end is given back (focus moves on).
            case KeyCode.Down:
                if ((m_items.Count != 0) && (m_selected < (m_items.Count - 1)))
                {
                    SelectedIndex = m_selected + 1;
                    e.Handled = true;
                }

                break;

            case KeyCode.Up:
                if ((m_items.Count != 0) && (m_selected > 0))
                {
                    SelectedIndex = m_selected - 1;
                    e.Handled = true;
                }

                break;

            case KeyCode.Home:
                if (m_items.Count != 0)
                {
                    SelectedIndex = 0;
                }

                e.Handled = true;
                break;

            case KeyCode.End:
                if (m_items.Count != 0)
                {
                    SelectedIndex = m_items.Count - 1;
                }

                e.Handled = true;
                break;

            default:
                break;
        }
    }

    // Scrolls by the least that shows row `index` (from its index: the rows may not be laid out
    // yet).
    private void ScrollToItem(int index)
    {
        float top = index * m_itemHeight;
        float bottom = top + m_itemHeight;
        float viewH = ContentBounds.Height;
        Float2 off = ScrollOffset;
        if (top < off.Y)
        {
            ScrollOffset = new Float2(off.X, top);
        }
        else if (bottom > (off.Y + viewH))
        {
            ScrollOffset = new Float2(off.X, bottom - viewH);
        }
    }
}
