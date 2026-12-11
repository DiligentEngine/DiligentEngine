using System;
using Diligent.Core;

namespace Diligent.GUI;

// Label: text in a widget. It shapes and draws one Text, sizes itself from it, clamps its lines,
// and in rich mode treats its text as markup whose links report themselves as events.
//
// ITS TEXT IS KEPT TWICE, AS WRITTEN AND AS SHOWN, and the reason is access keys. A label with a
// `for` takes the ampersand out of what it shows and remembers where the marked letter landed, so
// changing `for` later can rebuild what shows from what was written. Without the second copy the
// ampersand would be lost the first time it was stripped.
//
// READING THE TEXT IS A TRACKED READ. The getter notifies the observable, so a binding that
// displays a label's text reruns when the text changes; that is why it is not a plain field read.
//
// OVERFLOW OTHER THAN VISIBLE CLIPS ITS OWN TEXT TOO, to the padding box, as CSS does an
// element's content. A label is unusual in that respect among widgets: its content is not a
// child, so the clip the box would apply to children has to be applied by hand here.

/// CSS's text-overflow keywords.
///
/// THE BEEF PUT THESE IN A NAMESPACE-SCOPE STATIC BLOCK IN Label.bf, where a label's own property
/// of the same name hid the free function, which is why its LabelDetail had a one-line forwarder.
/// A static class of its own needs no such hop, and the forwarder goes with it.
public static class TextOverflows
{
    /// CSS's text-overflow keyword for `overflow`.
    public static string Name(TextOverflow overflow) => overflow switch
    {
        TextOverflow.Ellipsis => "ellipsis",
        TextOverflow.EllipsisStart => "ellipsis-start",
        TextOverflow.EllipsisMiddle => "ellipsis-middle",
        _ => "clip",
    };

    /// The overflow a keyword names; clip for one it does not know.
    public static TextOverflow Named(ReadOnlySpan<char> name)
    {
        if (name.Equals("ellipsis", StringComparison.Ordinal))
        {
            return TextOverflow.Ellipsis;
        }

        if (name.Equals("ellipsis-start", StringComparison.Ordinal))
        {
            return TextOverflow.EllipsisStart;
        }

        if (name.Equals("ellipsis-middle", StringComparison.Ordinal))
        {
            return TextOverflow.EllipsisMiddle;
        }

        return TextOverflow.Clip;
    }
}

/// Text in a widget.
[GuiReflect(true)]
public partial class Label : UIWidget
{
    protected readonly Text m_text = new Text();

    /// What bindings reading the text follow.
    protected readonly Observable m_textChanged = new Observable();

    protected bool m_rich;

    /// The pointer is over one of its links.
    protected bool m_overLink;

    /// The access key's offsets, underlined while access keys show.
    protected int m_mnemonicStart;
    protected int m_mnemonicEnd;

    /// Its text as written; a field's label shows it without its ampersand.
    private string m_written = string.Empty;

    /// The field it labels, by id.
    private string m_for = string.Empty;

    private uint m_mnemonic;

    public Label()
    {
        Tag = "label";

        // What a screen reader takes it for.
        AccessRoleName = "label";

        // Its own values, which a sheet returns to.
        using (new Node.StyleWriteScope(this))
        {
            SetTextAlignment(TextHAlign.Start, TextVAlign.Middle);
        }
    }

    /// Its text: plain, or a rich text's markup when it is rich. Read, it is a read a binding
    /// records.
    [GuiProperty("", GuiPropertyFlags.Translatable, "name")]
    public string Text
    {
        get
        {
            m_textChanged.Track();
            return m_text.GetString();
        }

        set
        {
            if ((m_for.Length != 0) && !m_rich)
            {
                // A field's label: its ampersand marks its access key, taken out of what shows.
                m_written = value;
                Mnemonic mnemonic = new Mnemonic();
                Mnemonics.Parse(value, mnemonic);
                m_mnemonic = mnemonic.Key;
                SetMnemonicRange(mnemonic.Start, mnemonic.End);
                if (mnemonic.Shown == m_text.GetString())
                {
                    return;
                }

                m_text.SetString(mnemonic.Shown);
                RequestLayout();
                Invalidate();
                m_textChanged.Notify();
                return;
            }

            m_written = value;
            if (value == m_text.GetString())
            {
                return;
            }

            if (m_rich)
            {
                m_text.SetMarkup(value);
            }
            else
            {
                m_text.SetString(value);
            }

            // Its size follows its text.
            RequestLayout();
            Invalidate();
            m_textChanged.Notify();
        }
    }

    /// Its text's colour, as markup, bindings and tweens name it.
    [GuiProperty]
    public new Color TextColor
    {
        get => base.TextColor;
        set => base.TextColor = value;
    }

    /// A rich label's text is markup: runs in their own colours, sizes, faces and effects,
    /// underlines, inline icons and links, with a click on a link reported as a link event
    /// carrying its id.
    [GuiProperty]
    public bool Rich
    {
        get => m_rich;
        set
        {
            if (value == m_rich)
            {
                return;
            }

            m_rich = value;
            string text = m_text.GetString();
            if (value)
            {
                m_text.SetMarkup(text);
            }
            else
            {
                m_text.SetString(text);
            }

            RequestLayout();
            Invalidate();
        }
    }

    /// The field it labels, by id, as HTML's `for`: its text's ampersand marks an access key, and
    /// Alt with it, or the key alone in an open menu's scope, focuses that field. Empty means
    /// none, and its text shows as written.
    public string For
    {
        get => m_for;
        set
        {
            if (value == m_for)
            {
                return;
            }

            m_for = value;
            m_mnemonic = 0;
            SetMnemonicRange(0, 0);
            string written = m_written;

            // Shown again from what was written.
            m_text.SetString(string.Empty);
            Text = written;
        }
    }

    public override uint Mnemonic => (m_for.Length != 0) ? m_mnemonic : 0;

    /// CSS's text-overflow: what shows where a line passes the label's width. Not inherited.
    public TextOverflow TextOverflow
    {
        get => m_text.Overflow;
        set
        {
            m_text.Overflow = value;
            Invalidate();
        }
    }

    /// TextOverflow by its keyword, which is a sheet's `text-overflow`.
    [GuiProperty("text-overflow")]
    public string TextOverflowName
    {
        get => TextOverflows.Name(TextOverflow);
        set => TextOverflow = TextOverflows.Named(ParseUtil.Trim(value));
    }

    /// CSS's line-clamp: the most lines it shows, the last ending in an ellipsis when its
    /// text-overflow has one; 0 means all. Not inherited.
    [GuiProperty("line-clamp")]
    public int LineClamp
    {
        get => (int)m_text.MaxLines;
        set
        {
            m_text.MaxLines = (uint)Diligent.Core.Math.Max(0, value);
            RequestLayout();
            Invalidate();
        }
    }

    /// Over a rich text's link the pointer shows the hand, as a browser's does.
    public override Cursor CursorNow => m_overLink ? Cursor.Pointer : base.CursorNow;

    /// Its box and, unless it clips it, its text where it is laid out, which may pass the box.
    public override Rect InkBounds
    {
        get
        {
            Rect ink = base.InkBounds;
            if (ClipsChildren || !m_text.HasFont || m_text.IsEmpty)
            {
                return ink;
            }

            Rect bounds = ContentBounds;
            TextLayout layout = m_text.LayoutFor(bounds);
            Float2 origin = m_text.Origin(bounds);
            return Rect.Union(ink, new Rect(origin.X, origin.Y,
                Diligent.Core.Math.Max(layout.Width, bounds.Width), layout.Height));
        }
    }

    /// The offsets of its text an access key is: underlined while access keys show, with start
    /// equal to end for none. Its button sets it, having taken the ampersand out.
    public void SetMnemonicRange(int start, int end)
    {
        m_mnemonicStart = start;
        m_mnemonicEnd = end;
        if (end <= start)
        {
            m_text.SetUnderline(0, 0);
        }

        Invalidate();
    }

    /// The natural size of the text, for layout.
    public Float2 MeasureText() => m_text.Measure();

    /// The size wrapped text occupies at `maxWidth`: widest line by total height.
    public Float2 MeasureWrapped(float maxWidth) => m_text.MeasureWrapped(maxWidth);

    /// What it lays out and draws. A method, because the type is named Text.
    public Text GetTextLayout() => m_text;

    /// Its text's size: shaped, on one line, or wrapped to the width available where its
    /// white-space wraps, which is its longest word when no width is given, clamped to its lines.
    public override Float2 MeasureContent(Float2 available)
    {
        SyncServices();
        if (!m_text.HasFont || m_text.IsEmpty)
        {
            return new Float2(0.0f, m_text.HasFont ? m_text.LineHeight : 0.0f);
        }

        return m_text.MeasureWrapped(available.X);
    }

    /// Its text's first baseline, where it draws it in the content box.
    public override float BaselineAt(Float2 size)
    {
        Thickness c = Chrome;
        return m_text.FirstBaseline(new Rect(c.Left, c.Top,
            Diligent.Core.Math.Max(0.0f, size.X - c.TotalHorizontal),
            Diligent.Core.Math.Max(0.0f, size.Y - c.TotalVertical)));
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        SyncServices();

        // An access key underlined while access keys show.
        if (m_mnemonicEnd > m_mnemonicStart)
        {
            bool shown = AreMnemonicsShown;
            m_text.SetUnderline(shown ? m_mnemonicStart : 0, shown ? m_mnemonicEnd : 0);
        }

        // See the file comment: a label clips its own text by hand.
        bool clip = ClipsChildren;
        if (clip)
        {
            ctx.PushClip(Box.PaddingRect(LocalBounds));
        }

        // Aligned within the padding-inset bounds.
        m_text.Draw(ctx, ContentBounds);

        if (clip)
        {
            ctx.PopClip();
        }
    }

    // Markup: a label takes text, rich and for.
    public override bool SetMarkupAttribute(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        if (name.Equals("text", StringComparison.Ordinal))
        {
            Text = new string(value);
            return true;
        }

        if (name.Equals("rich", StringComparison.Ordinal))
        {
            Rich = value.Equals("true", StringComparison.Ordinal);
            return true;
        }

        if (name.Equals("for", StringComparison.Ordinal))
        {
            For = new string(value);
            return true;
        }

        return base.SetMarkupAttribute(name, value);
    }

    /// The GUI's fonts and resources, which a rich text's own faces and icons need.
    protected void SyncServices()
    {
        if (!m_rich)
        {
            return;
        }

        m_text.FontService = FontService;
        m_text.SetResourceProvider(ResourceProvider);
    }

    // Its text draws in its text style: its own, a sheet's, or what it inherits.
    protected override void OnTextStyleChange()
    {
        TextStyle style = GetTextStyle();
        m_text.Font = Font;
        m_text.SetFontSelection(FontService, style.FontFamily, style.Selection);
        m_text.Color = base.TextColor;
        m_text.SetAlignment(TextAlignH, TextAlignV);
        m_text.Direction = TextDirectionFor();
        m_text.WhiteSpace = style.WhiteSpace;
        m_text.SetLineHeight(style.LineHeightPixels);
        m_text.LetterSpacing = style.LetterSpacing;
        m_text.BreakWords = style.BreakWords;
    }

    protected override void OnMouseMove(MouseEvent e) =>
        m_overLink = m_rich
            && (m_text.LinkAt(ContentBounds, ConvertToNodeSpace(e.Position)).Length != 0);

    protected override void OnMouseLeave(MouseEvent e) => m_overLink = false;

    // A click on a rich text's link reports it.
    protected override void OnMouseClick(MouseEvent e)
    {
        if (!m_rich)
        {
            return;
        }

        string link = m_text.LinkAt(ContentBounds, ConvertToNodeSpace(e.Position));
        if (link.Length == 0)
        {
            return;
        }

        e.Handled = true;
        SendEvent(new LinkEvent(this, link));
    }

    // Its access key focuses the field it labels; a label is not a stop of its own.
    protected override bool OnActivate()
    {
        if (m_for.Length == 0)
        {
            return false;
        }

        Node top = this;
        while (top.Parent != null)
        {
            top = top.Parent;
        }

        Node? field = FindLabelled(top);
        if ((field == null) || !field.IsTreeEnabled || !field.TabFocusable)
        {
            return false;
        }

        field.RequestFocus();
        return true;
    }

    // The widget under `node` whose id is the one it labels, and not itself.
    private Node? FindLabelled(Node node)
    {
        if ((node is UIWidget w) && (w != this) && (w.Id == m_for))
        {
            return node;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? found = FindLabelled(node.GetChildAt(i)!);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }
}

/// A label whose text is markup, which is Label with rich on, for markup's RichText element.
[GuiReflect(true)]
public partial class RichText : Label
{
    public RichText()
    {
        Tag = "richtext";
        Rich = true;
    }
}
