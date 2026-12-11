using System;
using Diligent.Core;

namespace Diligent.GUI;

// The pointer, the IME, focus, and the drawing of the caret and selection.
//
// ONLY THE PRIMARY BUTTON PLACES THE CARET. A right press keeps the selection, because that is
// what a context menu is about to act on; moving the caret first would throw away what the reader
// is right-clicking.
//
// A DOUBLE PRESS SELECTS THE WORD AND A TRIPLE SELECTS EVERYTHING, with the dispatcher doing the
// counting. A masked field has no words to select, so a double press there selects everything too:
// a password is one word.
//
// IT OWNS EVERY PRESS DRAG, unconditionally, which is what makes drag-select work inside a
// scroller: without it the press would be offered to whatever holds the field and become a scroll.
//
// A KEY THAT TYPES IS SWALLOWED. Space and the letter and digit keys are marked handled so they
// neither activate the focus nor move it, and the TEXT they produce arrives separately through
// OnTextInput, after the keyboard layout and any IME. Tab is the exception that proves the rule: no
// platform sends it as text, so a field that captures Tab inserts the tab itself.
//
// TEXT INPUT CLEARS THE COMPOSITION, because that is how an IME commits: the composition it was
// showing arrives as the committed text.
//
// AN UNFINISHED COMPOSITION GOES WITH THE FOCUS. Losing focus clears it and re-syncs, so the
// field never shows half-typed IME text it can no longer finish.
//
// THE CARET BLINKS FROM A TICK THAT ENDS ITSELF. Focus gained starts one action; the action
// returns false once the widget is no longer focused, so nothing has to be cancelled on the way
// out, and it goes with the widget if the widget goes.
//
// THE CLIP IS ONE CARET WIDTH WIDER THAN THE CONTENT, so a caret at the very end of a full line
// still has somewhere to draw instead of being clipped away.
//
// A SELECTION RANGE RUNNING PAST A LINE THAT ENDS AT A REAL BREAK TAKES THE BREAK IN, drawn as a
// few pixels past the line's end. That is what makes a multi-line selection look continuous rather
// than stopping at each line's last glyph.

public abstract partial class TextEditBase
{
    /// It owns every press drag. See the file comment.
    public override bool OwnsPressDrag(Float2 local) => true;

    public override void OnSizeChange() => ShowCaret();

    /// Where it types, from where a composition starts, for the IME's candidates.
    public override bool GetTextInputArea(out Rect outArea, out float outCaretX)
    {
        TextLayout layout = EditLayout();
        Float2 origin = TextOrigin(EditBounds());
        int start = DisplayOffset(SelectionStart);
        int end = start + (Composing ? m_composition.Length : 0);
        LaidOutLine line = LineAt(layout, DisplayCaret());
        float left = origin.X + layout.CaretX(start);
        float right = origin.X + layout.CaretX(end);
        outArea = new Rect(left, origin.Y + line.Top,
            Diligent.Core.Math.Max(1.0f, right - left), line.Height);
        outCaretX = origin.X + layout.CaretX(DisplayCaret(), CaretUpstream);
        return true;
    }

    public override bool GetFocusArea(out Rect outArea)
    {
        TextLayout layout = EditLayout();
        Float2 origin = TextOrigin(EditBounds());
        int caret = DisplayCaret();
        LaidOutLine line = LineAt(layout, caret);
        float h = (line.Height > 0.0f) ? line.Height : m_text.LineHeight;
        outArea = new Rect(origin.X + layout.CaretX(caret, CaretUpstream),
            origin.Y + line.Top, CaretWidth, h);
        return true;
    }

    public override void OnDraw(DrawContext ctx, Rect localBounds)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        Rect content = EditBounds();

        // One caret width wider. See the file comment.
        ctx.PushClip(new Rect(content.X, content.Y, content.Width + CaretWidth,
            content.Height));

        if ((m_model.Text.Length == 0) && (m_placeholder.Length > 0) && !Composing)
        {
            m_hintText.Draw(ctx, PlaceholderBounds(content));
        }
        else
        {
            TextLayout layout = EditLayout();
            Float2 origin = TextOrigin(content);

            // The selection sits behind the text; a composition replaces it.
            if (IsFocused && HasSelection && !Composing)
            {
                DrawRange(ctx, layout, origin, DisplayOffset(SelectionStart),
                    DisplayOffset(SelectionEnd), false);
            }

            m_text.DrawLayout(ctx, layout, origin);

            if (Composing)
            {
                // The composition underlined, as IMEs show text not yet committed.
                int start = DisplayOffset(SelectionStart);
                DrawRange(ctx, layout, origin, start, start + m_composition.Length, true);
            }
        }

        if (IsFocused && m_caretVisible && (!HasSelection || Composing))
        {
            TextLayout layout = EditLayout();
            Float2 origin = TextOrigin(content);
            int caret = DisplayCaret();
            LaidOutLine line = LineAt(layout, caret);
            float h = (line.Height > 0.0f) ? line.Height : m_text.LineHeight;
            GetPartStyle("caret").Draw(ctx,
                new Rect(origin.X + layout.CaretX(caret, CaretUpstream), origin.Y + line.Top,
                    CaretWidth, h),
                NodeBox.FilledBox(m_caretColor, new NodeBox()));
        }

        ctx.PopClip();
    }

    /// Its value and placeholder draw in its font, its value and caret in its colour.
    ///
    /// THE MASK FOLLOWS THE FONT: a bullet, or a middle dot where the font has no bullet. That is
    /// why the mask is not a constant, and why a masked field re-syncs here: the mark it shows per
    /// grapheme may have just changed width.
    protected override void OnTextStyleChange()
    {
        UINode.TextStyle style = GetTextStyle();

        m_text.Font = Font;
        m_text.SetFontSelection(FontService, style.FontFamily, style.Selection);
        m_hintText.Font = Font;
        m_hintText.SetFontSelection(FontService, style.FontFamily, style.Selection);

        m_text.Direction = TextDirectionFor();
        m_hintText.Direction = TextDirectionFor();

        // Across, as its `text-align` says; down, as the editor places its lines.
        m_text.SetAlignment(TextAlignH, m_text.VAlign);
        m_hintText.SetAlignment(TextAlignH, m_hintText.VAlign);

        m_text.Color = TextColor;
        m_text.LetterSpacing = style.LetterSpacing;
        m_text.BreakWords = style.BreakWords;
        m_text.SetLineHeight(style.LineHeightPixels);
        m_hintText.SetLineHeight(style.LineHeightPixels);
        m_caretColor = TextColor;

        m_mask = TextLayout.FontDraws(Font, Bullet) ? Bullet : MiddleDot;
        if (IsMasked)
        {
            Synced();
        }

        KeepCaretInView();
    }

    protected override void OnMouseDown(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        RequestFocus();
        e.Handled = true;

        // See the file comment on the primary button.
        if (e.Button != MouseButton.Left)
        {
            return;
        }

        bool shift = (e.Modifiers & Events.KeyModShift) != 0;
        int pos = OffsetAtPoint(ConvertToNodeSpace(e.Position), out bool upstream);

        // A double press selects the word, a triple everything.
        if ((e.ClickCount >= 2) && !shift)
        {
            if ((e.ClickCount == 2) && !IsMasked)
            {
                m_model.SelectWordAt(pos);
            }
            else
            {
                // A password is one word.
                m_model.SelectAll();
            }

            m_selecting = false;
            CaretMoved();
            return;
        }

        // Shift extends from the anchor.
        m_model.SetCaret(pos, shift, upstream);

        // Begin a drag-select; the pointer is captured.
        m_selecting = true;
        CaretMoved();
    }

    protected override void OnMouseMove(MouseEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!m_selecting)
        {
            return;
        }

        int pos = OffsetAtPoint(ConvertToNodeSpace(e.Position), out bool upstream);
        m_model.SetCaret(pos, true, upstream);
        CaretMoved();
    }

    protected override void OnMouseUp(MouseEvent e) => m_selecting = false;

    protected override void OnPointerCancel(MouseEvent e) => m_selecting = false;

    protected override void OnFocusGained()
    {
        ResetBlink();
        if (!m_blinking && (ActionManager != null))
        {
            // The tick ends itself when focus goes. See the file comment.
            m_blinking = true;
            RunAction(new TickAction(elapsed =>
            {
                if (!IsFocused)
                {
                    m_blinking = false;
                    return false;
                }

                Update(elapsed.TotalSeconds);
                return true;
            }));
        }
    }

    protected override void OnFocusLost()
    {
        m_caretVisible = false;
        m_selecting = false;
        if (m_composition.Length != 0)
        {
            // An unfinished composition goes with the focus.
            m_composition = string.Empty;
            Synced();
        }

        Commit();

        // Unfocused: back to the start of its line.
        KeepCaretInView();
        Invalidate();
    }

    protected override void OnTextInput(TextInputEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || (e.Text.Length == 0))
        {
            return;
        }

        e.Handled = true;

        // A composition commits as this text.
        m_composition = string.Empty;
        if (m_model.Insert(e.Text))
        {
            Edited();
        }
        else
        {
            Synced();
        }
    }

    /// An IME's composition so far: shown in place of the selection, the caret within it.
    protected override void OnComposition(CompositionEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || IsReadOnly || IsMasked)
        {
            return;
        }

        e.Handled = true;
        m_composition = e.Text;
        m_compositionCursor = Diligent.Core.Math.Max(0, e.Cursor);
        Synced();
        ResetBlink();
    }

    /// The editing keys reach it as commands, through the keymap. See the file comment on keys
    /// that type.
    protected override void OnKeyDown(KeyEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);

        if (!IsTreeEnabled || (e.Target != this))
        {
            return;
        }

        if ((e.Modifiers & (Events.KeyModCtrl | Events.KeyModAlt | Events.KeyModSuper)) != 0)
        {
            return;
        }

        KeyCode key = (KeyCode)e.KeyCode;
        if ((key == KeyCode.Space) || ((key >= KeyCode.A) && (key <= KeyCode.Num9)))
        {
            e.Handled = true;
        }

        // Capturing Tab, it types a tab: no platform sends Tab as text.
        if ((key == KeyCode.Tab) && (e.Modifiers == 0) && TabCaptures && !IsReadOnly)
        {
            e.Handled = true;
            m_composition = string.Empty;
            if (m_model.Insert("\t"))
            {
                Edited();
            }
        }
    }

    private int OffsetAtPoint(Float2 local, out bool upstream)
    {
        Float2 origin = TextOrigin(EditBounds());
        return ModelOffset(EditLayout().OffsetAt(
            new Float2(local.X - origin.X, local.Y - origin.Y), out upstream));
    }

    /// A range of the shown text, line by line: the selection behind it, or a composition's
    /// underline. See the file comment on taking a break in.
    private void DrawRange(DrawContext ctx, TextLayout layout, Float2 origin, int start, int end,
        bool underline)
    {
        for (int i = 0; i < layout.Lines.Count; i++)
        {
            LaidOutLine line = layout.Lines[i];
            int a = Diligent.Core.Math.Max(start, line.Start);
            int b = Diligent.Core.Math.Min(end, line.End);

            bool wraps = (i + 1 < layout.Lines.Count)
                && (layout.Lines[i + 1].Start == line.End);
            bool takesBreak = !wraps && (end > line.End) && (i + 1 < layout.Lines.Count);
            if ((a > b) || ((a == b) && !takesBreak))
            {
                continue;
            }

            // In pieces where directions mix; a break taken in shows past the line's end.
            layout.RangeOnLine(a, b, i, m_rangeBoxes);
            if (takesBreak && !underline)
            {
                float breakX = layout.CaretXOnLine(line.End, i, true);
                m_rangeBoxes.Add(line.RightToLeft
                    ? new Float2(breakX - 4.0f, breakX)
                    : new Float2(breakX, breakX + 4.0f));
            }

            foreach (Float2 box in m_rangeBoxes)
            {
                if (underline)
                {
                    ctx.VG.FillRect(new Rectangle(origin.X + box.X,
                        origin.Y + line.Top + line.Height - 1.0f, box.Y - box.X, 1.0f),
                        m_text.Color);
                }
                else
                {
                    GetPartStyle("selection").Draw(ctx,
                        new Rect(origin.X + box.X, origin.Y + line.Top, box.Y - box.X,
                            line.Height),
                        NodeBox.FilledBox(m_selectionColor, new NodeBox()));
                }
            }
        }
    }
}
