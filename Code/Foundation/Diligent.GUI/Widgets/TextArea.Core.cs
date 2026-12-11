using System;
using Diligent.Core;

namespace Diligent.GUI;

// The multiline text field, over the same editing model and keys as TextField. Its text wraps at
// its width, its spaces and line breaks as typed; Return breaks a line; up and down move by the
// lines it SHOWS, keeping the column they started from, and page up and down by as many as fit.
//
// VERTICAL MOVEMENT FOLLOWS THE SHOWN LINES, NOT THE MODEL'S. A wrapped paragraph is one line to
// the model and several on screen, and Down must go to the next line the user can see. That is
// what ShownLines is: the model asks it, through ITextLines, rather than counting newlines itself.
//
// A WRAPPED LINE'S END IS ITS NEXT LINE'S START, so End has to stop BEFORE the space the line
// broke at rather than after it. Asking the layout for the offset at a huge x gives that stopping
// point; taking the next line's start would put the caret on the following line.
//
// IT DECLARES TWO KEY CONTEXTS, `textinput multiline`, so the multiline keys are bound in the
// second and everything a single-line field binds still works through the first. Ctrl+Return
// submits it, which is why Return itself is free to break a line.
//
// ITS HINT DOES NOT WRAP AS ITS TEXT DOES. The shown text is pre-wrap, keeping the spaces and
// breaks as typed, while the placeholder is normal: a hint is a sentence, not a transcript.
//
// SCROLLING MOVES BY THE LEAST THAT SHOWS THE CARET'S LINE, and never past what the text needs, so
// a short document cannot be scrolled into blank space. The wheel goes on to what holds it at
// either end, which is what makes a text area inside a scrolling page feel right.

public partial class TextArea : TextEditBase
{
    private readonly ShownLines m_lines;
    private int m_rows = 3;
    private float m_scrollY;

    public TextArea()
    {
        m_lines = new ShownLines(this);

        Tag = "textarea";

        // What a screen reader takes it for.
        AccessRoleName = "textarea";

        // Two contexts. See the file comment.
        KeyContext = "textinput multiline";

        // Its spaces and breaks as typed; its hint a sentence. See the file comment.
        ShownText.WhiteSpace = TextWhiteSpace.PreWrap;
        HintText.WhiteSpace = TextWhiteSpace.Normal;

        Model.Multiline = true;
        Model.SetLines(m_lines);

        OnCommand(TextEditingKeys.TextSubmitCommand, (ref CommandEvent e) => Submit());
    }

    /// How many lines tall it is when nothing sizes it.
    [GuiProperty("rows")]
    public int Rows
    {
        get => m_rows;
        set
        {
            m_rows = Diligent.Core.Math.Max(1, value);
            RequestLayout();
        }
    }

    /// How far its text is scrolled down, to keep the caret in view.
    public float ScrollY => m_scrollY;

    /// A text area's usual width, `rows` lines tall.
    public override Float2 MeasureContent(Float2 available)
    {
        float line = (ShownText.Font != null) ? ShownText.LineHeight : 20.0f;
        return new Float2(240.0f, line * m_rows);
    }

    /// The size its text takes wrapped at `width`, the widest line by the total height, at least
    /// a line tall: what a box that grows with what is typed measures.
    public Float2 MeasureText(float width)
    {
        float line = (ShownText.Font != null) ? ShownText.LineHeight : 20.0f;
        if ((Text.Length == 0) || (ShownText.Font == null))
        {
            return new Float2(0.0f, line);
        }

        Float2 size = ShownText.MeasureWrapped(width);
        return new Float2(size.X, Diligent.Core.Math.Max(size.Y, line));
    }

    /// Its first line's baseline.
    public override float BaselineAt(Float2 size)
    {
        Thickness c = Chrome;
        TextLayout layout = ShownText.LayoutFor(new Rect(0.0f, 0.0f,
            Diligent.Core.Math.Max(0.0f, size.X - c.TotalHorizontal), 0.0f));

        float first = (layout.Lines.Count == 0) ? 0.0f : layout.Lines[0].Baseline;
        return c.Top + first - m_scrollY;
    }

    protected override TextLayout EditLayout() =>
        ShownText.LayoutFor(new Rect(0.0f, 0.0f, ContentBounds.Width, 0.0f));

    protected override Float2 TextOrigin(Rect content) =>
        new Float2(content.X, content.Y - m_scrollY);

    /// Scrolls by the least that shows the caret's line, and no further than the text needs. See
    /// the file comment.
    protected override void KeepCaretInView()
    {
        float view = ContentBounds.Height;
        TextLayout layout = EditLayout();
        LaidOutLine line = LineAt(layout, DisplayCaret());

        float before = m_scrollY;
        if (((line.Top + line.Height) - m_scrollY) > view)
        {
            m_scrollY = line.Top + line.Height - view;
        }

        if (line.Top < m_scrollY)
        {
            m_scrollY = line.Top;
        }

        m_scrollY = Diligent.Core.Math.Max(0.0f,
            Diligent.Core.Math.Min(m_scrollY, layout.Height - view));

        if (m_scrollY != before)
        {
            Invalidate();
        }
    }

    /// The wheel scrolls it a few lines a notch; at an end it goes on to what holds it.
    protected override void OnMouseWheel(WheelEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        float view = ContentBounds.Height;
        float most = Diligent.Core.Math.Max(0.0f, EditLayout().Height - view);
        float before = m_scrollY;

        m_scrollY = Diligent.Core.Math.Max(0.0f, Diligent.Core.Math.Min(most,
            m_scrollY - (e.Delta.Y * ShownText.LineHeight * 3.0f)));

        if (m_scrollY != before)
        {
            e.Handled = true;
            Invalidate();
        }
    }

    /// The lines it shows, which vertical movement and a line's ends follow. See the file comment.
    private partial class ShownLines : ITextLines
    {
        /// Its area, which owns it.
        private readonly TextArea m_area;

        public ShownLines(TextArea area) => m_area = area;

        public int LinesPerPage
        {
            get
            {
                float line = m_area.ShownText.LineHeight;
                return (line > 0.0f)
                    ? Diligent.Core.Math.Max(1, (int)(m_area.ContentBounds.Height / line))
                    : 1;
            }
        }

        public TextRange LineAt(int offset)
        {
            TextLayout layout = m_area.EditLayout();
            if (layout.Lines.Count == 0)
            {
                return default;
            }

            int index = layout.LineOf(m_area.DisplayOffset(offset));
            LaidOutLine line = layout.Lines[index];

            // A wrapped line's end is its next line's start. See the file comment.
            int end = layout.OffsetOnLine(index, 1.0e9f);
            return new TextRange(m_area.ModelOffset(line.Start),
                m_area.ModelOffset(Diligent.Core.Math.Max(line.Start, end)));
        }

        public int OffsetByLines(int offset, int lines, ref float goalX)
        {
            TextLayout layout = m_area.EditLayout();
            if (layout.Lines.Count == 0)
            {
                return 0;
            }

            int display = m_area.DisplayOffset(offset);
            if (goalX < 0.0f)
            {
                goalX = layout.CaretX(display);
            }

            int target = layout.LineOf(display) + lines;
            if (target < 0)
            {
                return 0;
            }

            if (target >= layout.Lines.Count)
            {
                return m_area.Model.Text.Length;
            }

            return m_area.ModelOffset(layout.OffsetOnLine(target, goalX));
        }
    }
}
