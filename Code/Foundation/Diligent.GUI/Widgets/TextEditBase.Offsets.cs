using System;
using Diligent.Core;

namespace Diligent.GUI;

// Mapping between what the model holds and what the widget shows, and the hooks a widget built on
// this must give.
//
// TWO COORDINATE SYSTEMS, AND EVERY LAYOUT QUESTION IS ASKED IN THE SHOWN ONE. The model's offsets
// index the value; the layout's index the text on screen, which is the value only when it is
// neither masked nor being composed into. DisplayOffset and ModelOffset convert, and the caret
// places below convert on the way in and out so the model can ask "one place left" of a layout
// that is laying out something else entirely.
//
// A MASK MAPS PER GRAPHEME, NOT PER CHARACTER. One mask mark stands for one grapheme, so an emoji
// or a combining pair is one dot and not two, and the conversion counts graphemes rather than
// dividing lengths. The mask may itself be more than one character, which is why both directions
// multiply and divide by its length.
//
// A COMPOSITION SPLICES OVER THE SELECTION, so an offset before the selection is unchanged, one
// after it shifts by the difference between the composition and what it replaces, and one INSIDE
// it collapses to the selection's start, since the text it pointed at is not being shown.
//
// WITH NOTHING SHAPED THE CARET STILL MOVES, by graphemes through the bytes. A widget with no font
// yet has an empty layout, and a caret that could not move until a font arrived would make the
// field dead on its first frame.

public abstract partial class TextEditBase
{
    /// The layout it edits in, of the shown text.
    protected abstract TextLayout EditLayout();

    /// Where that layout's origin is in the widget, scrolled, for `content`.
    protected abstract Float2 TextOrigin(Rect content);

    /// Scrolls by the least that shows the caret.
    protected abstract void KeepCaretInView();

    /// Where its placeholder draws in `content`.
    protected virtual Rect PlaceholderBounds(Rect content) => content;

    /// Where its text goes: its content box, less any part of its own beside the text, such as a
    /// number field's arrows.
    protected virtual Rect EditBounds() => ContentBounds;

    /// The line holding display offset `offset`.
    protected static LaidOutLine LineAt(TextLayout layout, int offset) =>
        (layout.Lines.Count == 0) ? default : layout.Lines[layout.LineOf(offset)];

    /// A model offset as the shown text's. See the file comment.
    protected int DisplayOffset(int offset)
    {
        if (IsMasked)
        {
            return TextSegmentation.GraphemeCount(m_model.Text.AsSpan(0, offset)) * m_mask.Length;
        }

        if (!Composing)
        {
            return offset;
        }

        TextRange cut = m_model.Selection;
        if (offset <= cut.Start)
        {
            return offset;
        }

        if (offset >= cut.End)
        {
            return offset - (cut.End - cut.Start) + m_composition.Length;
        }

        // Inside what the composition replaces: it is not shown.
        return cut.Start;
    }

    /// A shown offset as the model's. See the file comment.
    protected int ModelOffset(int display)
    {
        if (IsMasked)
        {
            string text = m_model.Text;
            int at = 0;
            for (int n = display / m_mask.Length; (n > 0) && (at < text.Length); n--)
            {
                at = TextSegmentation.NextGrapheme(text, at);
            }

            return at;
        }

        if (!Composing)
        {
            return display;
        }

        TextRange cut = m_model.Selection;
        if (display <= cut.Start)
        {
            return display;
        }

        if (display <= cut.Start + m_composition.Length)
        {
            return cut.Start;
        }

        return display - m_composition.Length + (cut.End - cut.Start);
    }

    /// Where the caret shows: in a composition, at its cursor, counted in characters.
    protected int DisplayCaret()
    {
        if (!Composing)
        {
            return DisplayOffset(Caret);
        }

        string composition = m_composition;
        int at = 0;
        for (int n = 0; (n < m_compositionCursor) && (at < composition.Length); n++)
        {
            // The Beef stepped UTF-8 boundaries; this port's strings are UTF-16, so the
            // helper lost its Utf8 prefix and steps those instead. The cursor is a count of
            // characters either way, which is what an IME reports.
            at = TextSegmentationDetail.NextBoundary(composition, at);
        }

        return SelectionStart + at;
    }

    private bool CaretUpstream => !Composing && m_model.IsCaretUpstream;

    // Where carets stand in what it shows: the layout's, offsets mapped through the mask or the
    // composition.
    private sealed partial class ShownCaretPlaces : ITextCaretPlaces
    {
        /// Its widget, which owns it.
        private readonly TextEditBase m_edit;

        public ShownCaretPlaces(TextEditBase edit) => m_edit = edit;

        public bool OffsetVisually(int offset, bool upstream, int step, out int outOffset,
            out bool outUpstream)
        {
            TextLayout layout = m_edit.EditLayout();
            if (layout.GlyphRuns.Count == 0)
            {
                // Nothing shaped, as with no font yet: by a grapheme, as the bytes go. See the
                // file comment.
                string text = m_edit.m_model.Text;
                outOffset = (step < 0)
                    ? TextSegmentation.PrevGrapheme(text, offset)
                    : TextSegmentation.NextGrapheme(text, offset);
                outUpstream = false;
                return true;
            }

            if (!layout.OffsetVisually(m_edit.DisplayOffset(offset), upstream, step,
                out int display, out outUpstream))
            {
                // There is none that way: it stays.
                outOffset = offset;
                return false;
            }

            outOffset = m_edit.ModelOffset(display);
            return true;
        }

        public bool IsRightToLeftAt(int offset)
        {
            TextLayout layout = m_edit.EditLayout();
            return (layout.Lines.Count != 0)
                && layout.Lines[layout.LineOf(m_edit.DisplayOffset(offset))].RightToLeft;
        }
    }
}
