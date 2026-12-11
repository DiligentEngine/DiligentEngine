using System;
using System.Collections.Generic;
using Diligent.Core;
using CoreMath = Diligent.Core.Math;
using GuiText = Diligent.GUI.Text;

namespace Diligent.GUI;

/// The editor's completion list (`codecompletion`): the service's completions filtered by the word
/// typed, best first, one selected. It never takes the focus, and a press in it leaves the focus
/// in the editor; a click picks a row.
[GuiReflect]
public partial class CodeCompletionList : UIWidget
{
    public const int RowsShown = 10;
    public const float MinWidth = 200.0f;
    public const float MaxWidth = 560.0f;

    private const float Pad = 6.0f;

    private readonly List<CodeCompletionItem> m_items = [];
    private readonly List<Shown> m_shown = [];

    // By shown index, made as each is first drawn or measured (null until then).
    private readonly List<Row?> m_rows = [];

    // One wide letter: the kind's column.
    private readonly GuiText m_measure = new GuiText();

    private string m_prefix = string.Empty;
    private int m_selected;
    private System.Action<GuiText>? m_styleText;
    private System.Action<int>? m_onPicked;
    private System.Action<int>? m_onSelected;

    public CodeCompletionList()
    {
        Tag = "codecompletion";
        KeepsFocus = true;
        ClipChildren = true;
        using (new StyleWriteScope(this))
        {
            EditLayoutStyle(s => s.OverflowY = Overflow.Auto);
        }
    }

    public int ItemCount => m_items.Count;

    public string Prefix => m_prefix;

    public int ShownCount => m_shown.Count;

    /// The selected completion; null when none shows.
    public CodeCompletionItem? SelectedItem =>
        (m_selected < m_shown.Count) ? ShownItem(m_selected) : null;

    public int Selected
    {
        get => m_selected;
        set
        {
            if (m_shown.Count == 0)
            {
                return;
            }

            int index = System.Math.Min(value, m_shown.Count - 1);
            if (index == m_selected)
            {
                return;
            }

            m_selected = index;
            ScrollToSelected();
            Invalidate();
            m_onSelected?.Invoke(m_selected);
        }
    }

    /// The page a Page Up or Down moves.
    public static int PageRows => RowsShown - 1;

    /// How far across a row its label begins: the editor lines it up with the word.
    public float LabelInset => Chrome.Left + Pad + m_measure.LayoutFor(default).Width + Pad;

    public float RowHeight
    {
        get
        {
            float line = m_measure.LineHeight;
            return ((line > 0.0f) ? line : 16.0f) + 4.0f;
        }
    }

    /// The service's completions, filtered by the word typed. The items move to the list (`items`
    /// is left empty).
    public void SetItems(List<CodeCompletionItem> items, ReadOnlySpan<char> prefix)
    {
        ArgumentNullException.ThrowIfNull(items);

        m_items.Clear();
        m_items.AddRange(items);
        items.Clear();
        _ = Filter(prefix);
    }

    /// Shows those `prefix` matches, best first (in the service's order while it is empty), the
    /// first selected; how many.
    public int Filter(ReadOnlySpan<char> prefix)
    {
        m_prefix = new string(prefix);
        m_shown.Clear();
        for (int i = 0; i < m_items.Count; i++)
        {
            int score = Coding.CodeFuzzyMatch(prefix, m_items[i].Label);
            if (score >= 0)
            {
                m_shown.Add(new Shown((uint)i, score));
            }
        }

        if (prefix.Length != 0)
        {
            // Stable: at a tie of score and length, the service's order.
            for (int i = 1; i < m_shown.Count; i++)
            {
                Shown key = m_shown[i];
                int j = i;
                while ((j > 0) && Before(key, m_shown[j - 1]))
                {
                    m_shown[j] = m_shown[j - 1];
                    j--;
                }

                m_shown[j] = key;
            }
        }

        m_rows.Clear();
        m_selected = 0;
        ScrollOffset = default;
        RequestLayout();
        Invalidate();
        return m_shown.Count;
    }

    public CodeCompletionItem ShownItem(int index) => m_items[(int)m_shown[index].Item];

    /// Up and Down (`wrap`: past an end to the other), the pages (stopping at the ends).
    public void MoveSelection(int delta, bool wrap)
    {
        if (m_shown.Count == 0)
        {
            return;
        }

        long count = m_shown.Count;
        long to = m_selected + delta;
        if (wrap && ((delta == 1) || (delta == -1)))
        {
            to = ((to % count) + count) % count;
        }

        Selected = (int)System.Math.Clamp(to, 0L, count - 1);
    }

    public void SetOnPicked(System.Action<int>? callback) => m_onPicked = callback;

    public void SetOnSelected(System.Action<int>? callback) => m_onSelected = callback;

    public override void CollectStyleParts(List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(outParts);

        outParts.Add("selected");
        outParts.Add("match");
        outParts.Add("detail");
        for (int i = 0; i < (int)CodeCompletionKind.Count; i++)
        {
            outParts.Add(Coding.CodeCompletionKindName((CodeCompletionKind)i));
        }
    }

    public override Float2 MeasureContent(Float2 available)
    {
        // As wide as its widest rows (of the first few), within bounds; as tall as ten rows.
        float widest = 0.0f;
        int measured = System.Math.Min(m_shown.Count, 50);
        for (int i = 0; i < measured; i++)
        {
            widest = CoreMath.Max(widest, RowFor(i).Width);
        }

        float rows = System.Math.Min(m_shown.Count, RowsShown);
        return new Float2(CoreMath.Clamp(widest, MinWidth, MaxWidth), rows * RowHeight);
    }

    public override void OnLayout()
    {
        // Not the base's: it has no children; what it scrolls over is its rows.
        Rect content = ContentBounds;
        SetScrollExtent(new Float2(content.Width, m_shown.Count * RowHeight));
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        base.OnDraw(ctx, localBounds);
        if (m_shown.Count == 0)
        {
            return;
        }

        Rect content = ContentBounds;
        float rh = RowHeight;
        float top = ScrollShift.Y;
        int first = (int)CoreMath.Max(0.0f, top / rh);
        int last = System.Math.Min(
            m_shown.Count - 1, (int)CoreMath.Max(0.0f, (top + content.Height) / rh));
        PartStyle selected = GetPartStyle("selected");
        Color selectedColor = selected.HasBackground
            ? selected.Box.BackgroundColor
            : new Color(0.17f, 0.24f, 0.36f, 1.0f);
        selectedColor.A *= selected.Opacity;
        ctx.PushClip(content);
        for (int i = first; i <= last; i++)
        {
            float y = content.Y + (i * rh) - top;
            if (i == m_selected)
            {
                ctx.VG.FillRect(
                    new Rect(content.X, y, content.Width, rh).ToRectangle(), selectedColor);
            }

            Row row = RowFor(i);
            DrawAt(ctx, row.Mark, content.X + Pad, y, rh);
            DrawAt(ctx, row.Label, content.X + Pad + row.MarkWidth + Pad, y, rh);

            // The detail at the end, where it clears the label.
            float labelEnd = content.X + Pad + row.MarkWidth + Pad + row.LabelWidth;
            float detailX = content.X + content.Width - Pad - row.DetailWidth;
            if ((row.DetailWidth > 0.0f) && (detailX >= labelEnd + (Pad * 2.0f)))
            {
                DrawAt(ctx, row.Detail, detailX, y, rh);
            }
        }

        ctx.PopClip();
    }

    protected override void OnTextStyleChange()
    {
        m_styleText = text =>
        {
            text.Font = Font;
            text.SetFontSelection(
                FontService, GetTextStyle().FontFamily, GetTextStyle().Selection);
            text.Color = TextColor;
            text.WhiteSpace = TextWhiteSpace.Pre;
            text.Direction = new ParagraphDirection(Diligent.Fonts.TextDirection.LeftToRight, false);
        };

        m_styleText(m_measure);
        m_measure.SetString("M");
        m_rows.Clear();
        RequestLayout();
        Invalidate();
    }

    protected override void OnPartStyleChange(ReadOnlySpan<char> part)
    {
        base.OnPartStyleChange(part);
        m_rows.Clear();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if ((e.Button != MouseButton.Left) || (m_shown.Count == 0))
        {
            return;
        }

        e.Handled = true;
        Float2 local = ConvertToNodeSpace(e.Position);
        float row = (local.Y - ContentBounds.Y + ScrollShift.Y) / RowHeight;
        if ((row < 0.0f) || ((int)row >= m_shown.Count))
        {
            return;
        }

        Selected = (int)row;
        m_onPicked?.Invoke(m_selected);
    }

    // A row's text at `x`, in the middle of its row at `y`, `rh` tall.
    private static void DrawAt(DrawContext ctx, GuiText text, float x, float y, float rh)
    {
        TextLayout layout = text.LayoutFor(default);
        text.DrawLayout(ctx, layout, new Float2(x, y + ((rh - layout.Height) * 0.5f)));
    }

    // The rich text tag that colours what follows `c`.
    private static string ColorTag(Color c)
    {
        const string hex = "0123456789abcdef";
        float[] channels = [c.R, c.G, c.B, c.A];
        System.Text.StringBuilder outText = new System.Text.StringBuilder("[color=#");
        for (int k = 0; k < 4; k++)
        {
            uint v = (uint)((CoreMath.Clamp(channels[k], 0.0f, 1.0f) * 255.0f) + 0.5f);
            _ = outText.Append(hex[(int)(v >> 4)]);
            _ = outText.Append(hex[(int)(v & 15)]);
        }

        return outText.Append(']').ToString();
    }

    // Whether `a` shows before `b`: the higher score, the shorter label at a tie.
    private bool Before(Shown a, Shown b)
    {
        if (a.Score != b.Score)
        {
            return a.Score > b.Score;
        }

        return m_items[(int)a.Item].Label.Length < m_items[(int)b.Item].Label.Length;
    }

    private Color PartText(ReadOnlySpan<char> part, Color fallback)
    {
        PartStyle style = GetPartStyle(part);
        return style.HasColor ? style.TextColor : fallback;
    }

    // Its shown row `index`, made as it is first drawn or measured.
    private Row RowFor(int index)
    {
        while (m_rows.Count < m_shown.Count)
        {
            m_rows.Add(null);
        }

        if (m_rows[index] != null)
        {
            return m_rows[index]!;
        }

        Row row = new Row();
        m_rows[index] = row;
        CodeCompletionItem item = ShownItem(index);
        if (m_styleText != null)
        {
            m_styleText(row.Mark);
            m_styleText(row.Label);
            m_styleText(row.Detail);
        }

        row.Mark.Color = PartText(Coding.CodeCompletionKindName(item.Kind), TextColor);
        row.Mark.SetString(Coding.CodeCompletionKindMark(item.Kind));

        // The label, its matched letters in the match part's colour ("[[" a "[").
        List<uint> matched = [];
        _ = Coding.CodeFuzzyMatch(m_prefix, item.Label, matched);
        string open = ColorTag(PartText("match", TextColor));
        System.Text.StringBuilder markup = new System.Text.StringBuilder();
        string label = item.Label;
        int next = 0;
        for (int i = 0; i < label.Length; i++)
        {
            bool hit = (next < matched.Count) && (matched[next] == (uint)i);
            if (hit)
            {
                _ = markup.Append(open);
                next++;
            }

            _ = (label[i] == '[') ? markup.Append("[[") : markup.Append(label[i]);
            if (hit)
            {
                _ = markup.Append("[/color]");
            }
        }

        row.Label.SetMarkup(markup.ToString());
        row.Detail.Color = PartText("detail", TextColor);
        row.Detail.SetString(item.Detail);
        row.MarkWidth = CoreMath.Max(
            row.Mark.LayoutFor(default).Width, m_measure.LayoutFor(default).Width);
        row.LabelWidth = row.Label.LayoutFor(default).Width;
        row.DetailWidth = (item.Detail.Length == 0)
            ? 0.0f
            : row.Detail.LayoutFor(default).Width;
        row.Width = Pad + row.MarkWidth + Pad + row.LabelWidth
            + ((row.DetailWidth > 0.0f) ? ((Pad * 3.0f) + row.DetailWidth) : 0.0f) + Pad;
        return row;
    }

    private void ScrollToSelected()
    {
        float rh = RowHeight;
        float top = m_selected * rh;
        float view = ContentBounds.Height;
        Float2 offset = ScrollOffset;
        if (top < offset.Y)
        {
            ScrollOffset = new Float2(offset.X, top);
        }
        else if (top + rh > offset.Y + view)
        {
            ScrollOffset = new Float2(offset.X, top + rh - view);
        }
    }

    private readonly struct Shown
    {
        public Shown(uint item, int score)
        {
            Item = item;
            Score = score;
        }

        public uint Item { get; }

        public int Score { get; }
    }

    private sealed class Row
    {
        public GuiText Mark { get; } = new GuiText();

        public GuiText Label { get; } = new GuiText();

        public GuiText Detail { get; } = new GuiText();

        public float MarkWidth { get; set; }

        public float LabelWidth { get; set; }

        public float DetailWidth { get; set; }

        /// The whole row's, padded.
        public float Width { get; set; }
    }
}
