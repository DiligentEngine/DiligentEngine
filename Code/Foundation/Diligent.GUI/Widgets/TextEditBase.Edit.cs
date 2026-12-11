using System.Text;

namespace Diligent.GUI;

// The edit cycle: a command runs on the model, what changed is shown, followed and reported.
//
// AN EDIT IS TOLD APART FROM A MOVE BY THE MODEL'S VERSION, not by which command ran. RunEdit
// notes the version, runs the command, and reports an edit only if the version moved; otherwise
// the caret merely moved. That means a command that turns out to change nothing, such as deleting
// at the end of the text or pasting an empty clipboard, correctly reports nothing, and no command
// has to say which of the two it is.
//
// WHAT IT SHOWS IS NOT WHAT IT HOLDS. Synced rebuilds the shown text from the model three
// different ways: a composition spliced over the selection it will replace, one mask character per
// GRAPHEME for a password, or the value itself. Per grapheme matters, since a combining pair or an
// emoji is one mark, not two.
//
// A COMPOSITION BEATS A MASK, so Composing is false while masked: a password field shows dots, and
// an IME composing into one would otherwise leak the characters being composed.
//
// COMMIT REPORTS ONCE PER VALUE. It asks the widget to settle first, through OnCommitting, which
// is where a number field turns a typed expression into its value, and then reports only if the
// settled value differs from the one last committed.

public abstract partial class TextEditBase
{
    /// An IME is composing into it. False while masked. See the file comment.
    protected bool Composing => (m_composition.Length != 0) && !IsMasked;

    /// A masked field, such as a password, shows a mark for each grapheme instead of its value.
    protected virtual bool IsMasked => false;

    /// The text is about to commit, on Return or focus leaving: a field that reads it as
    /// something, such as a number field's expression, settles it here, its Text setter making
    /// its own the committed value.
    protected virtual void OnCommitting()
    {
    }

    protected Text ShownText => m_text;

    protected Text HintText => m_hintText;

    /// What the model's text shows as, after it changed or its mask did. See the file comment.
    protected void Synced()
    {
        if (Composing)
        {
            string text = m_model.Text;
            TextRange cut = m_model.Selection;
            StringBuilder shown = new StringBuilder();
            shown.Append(text, 0, cut.Start);
            shown.Append(m_composition);
            shown.Append(text, cut.End, text.Length - cut.End);
            m_text.SetString(shown.ToString());
        }
        else if (IsMasked)
        {
            StringBuilder mask = new StringBuilder();
            string text = m_model.Text;
            for (int at = 0; at < text.Length; at = TextSegmentation.NextGrapheme(text, at))
            {
                mask.Append(m_mask);
            }

            m_text.SetString(mask.ToString());
        }
        else
        {
            m_text.SetString(m_model.Text);
        }

        SyncPlaceholderShown();
        ShowCaret();
        Invalidate();
    }

    protected void CaretMoved()
    {
        ShowCaret();
        ResetBlink();
        Invalidate();
    }

    /// Brings the caret into view, and this widget into view in whatever scrolls around it.
    protected void ShowCaret()
    {
        KeepCaretInView();
        if (!IsFocused)
        {
            return;
        }

        if (!GetFocusArea(out Rect at))
        {
            return;
        }

        for (Node? up = Parent; up != null; up = up.Parent)
        {
            if (up.IsScrollContainer)
            {
                up.ScrollIntoView(this, at, ScrollAlign.Nearest, ScrollBehavior.Instant);
            }
        }
    }

    /// Runs one editing command. See the file comment on telling an edit from a move.
    private void RunEdit(TextEditCommand command)
    {
        if (!IsTreeEnabled)
        {
            return;
        }

        ulong version = m_model.Version;
        m_model.Run(command, Clipboard);
        if (m_model.Version != version)
        {
            Edited();
        }
        else
        {
            CaretMoved();
        }
    }

    /// An edit the user made: shown, followed, reported.
    private void Edited()
    {
        Synced();
        ResetBlink();
        m_textChanged.Notify();
        m_onTextChanging?.Invoke(m_model.Text);
        SendEvent(new Event(EventType.Input, this));
    }

    /// The value commits, and submits: the `submit` event.
    protected void Submit()
    {
        if (!IsTreeEnabled)
        {
            return;
        }

        Commit();
        m_onSubmit?.Invoke(m_model.Text);
        SendEvent(new Event(EventType.Submit, this));
    }

    /// The value commits, reported once for each new value. See the file comment.
    private void Commit()
    {
        OnCommitting();
        if (m_model.Text == m_committed)
        {
            return;
        }

        m_committed = m_model.Text;
        m_onTextChanged?.Invoke(m_model.Text);
        SendEvent(new Event(EventType.Changed, this));
    }

    private void SyncPlaceholderShown()
    {
        bool shown = (m_model.Text.Length == 0) && (m_placeholder.Length != 0);
        if (shown == m_placeholderShown)
        {
            return;
        }

        m_placeholderShown = shown;
        MarkStyleStateDirty(StatePlaceholderShown);
    }

    private void ResetBlink()
    {
        m_caretVisible = true;
        m_blinkAccum = 0.0;
        Invalidate();
    }

    /// The dispatcher's clipboard adapter, or null when no clipboard is configured.
    private IClipboard? Clipboard => EventDispatcher?.Clipboard;
}
