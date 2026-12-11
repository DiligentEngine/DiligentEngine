using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.GUI;

// The code editor and its host's language service: the completion list at the word being typed,
// and what the service says of the word under the pointer.
public partial class CodeEditor
{
    /// What it asks for completions and for what to say of the word under the pointer: its host's,
    /// which outlives it here; null: none.
    public ICodeLanguageService? LanguageService
    {
        get => m_service;
        set
        {
            CloseCompletion();
            m_service = value;
            m_hoverVersion = ulong.MaxValue;
        }
    }

    public bool IsCompleting => m_completing;

    public CodeCompletionList CompletionList => m_completion;

    /// Opens the completion list at the primary caret with the service's completions, filtered by
    /// the word before it: `invoked` (Ctrl+Space) anywhere, else as typed, not in a comment or a
    /// string, and only on a word begun or after a `trigger` character. False when none matched
    /// (or there is no service, or the caret selects).
    public bool TriggerCompletion(bool invoked, char trigger = '\0')
    {
        if ((m_service == null) || m_readOnly || !Primary.IsEmpty)
        {
            return false;
        }

        CodePosition at = m_doc.Clamp(Primary.Head);
        CodePosition start = WordStartBefore(at);
        if (!invoked)
        {
            // Typed: in code (not a comment or a string), on a word that is a name (not a number),
            // or just after a trigger.
            CodeToken token = TokenBefore(at);
            if ((token == CodeToken.Comment) || (token == CodeToken.String))
            {
                return false;
            }

            string lineText = m_doc.LineText(at.Line);
            if ((trigger == '\0')
                && ((start.Column == at.Column)
                    || ((lineText[(int)start.Column] >= '0')
                        && (lineText[(int)start.Column] <= '9'))))
            {
                return false;
            }
        }

        CodeCompletionRequest request = new CodeCompletionRequest
        {
            At = at,
            WordStart = start,
            Invoked = invoked,
            Trigger = trigger,
        };

        List<CodeCompletionItem> items = [];
        m_service.Complete(m_doc, request, items);
        m_wordStart = start;
        m_completedEmpty = start == at;
        string text = m_doc.LineText(at.Line);
        m_completion.SetItems(
            items, text.AsSpan((int)start.Column, (int)at.Column - (int)start.Column));
        if (m_completion.ShownCount == 0)
        {
            CloseCompletion();
            return false;
        }

        m_completing = true;
        KeyContext = "codeeditor completing";
        PlaceCompletion();
        return true;
    }

    /// Puts the selected completion in place of the word typed, at each caret where the same word
    /// is (else at the caret), as one undo step, and closes the list.
    public bool AcceptCompletion()
    {
        CodeCompletionItem? item = m_completing ? m_completion.SelectedItem : null;
        if ((item == null) || m_readOnly || !TypedWord(out string word))
        {
            CloseCompletion();
            return false;
        }

        string insert = (item.Insert.Length == 0) ? item.Label : item.Insert;
        string typed = word;
        CloseCompletion();
        m_doc.BreakMerge();
        EditEach(
            CodeEditKind.Other,
            (CodeSelection s, ref CodeRange replaced, ref string put, ref uint back) =>
            {
                replaced = s.Range;
                if (s.IsEmpty && (s.Head.Column >= (uint)typed.Length))
                {
                    string line = m_doc.LineText(s.Head.Line);
                    uint from = s.Head.Column - (uint)typed.Length;
                    if (((int)s.Head.Column <= line.Length)
                        && line.AsSpan((int)from, typed.Length).Equals(
                            typed, StringComparison.Ordinal))
                    {
                        CodePosition start = replaced.Start;
                        start.Column = from;
                        replaced = new CodeRange(start, replaced.End);
                    }
                }

                put = insert;
                return true;
            });

        m_doc.BreakMerge();
        return true;
    }

    public void CloseCompletion()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if ((dispatcher != null) && dispatcher.IsPopupOpen(m_completion))
        {
            _ = dispatcher.ClosePopup(m_completion);
        }

        CompletionClosed();
    }

    /// What the service says of the word at `at` (empty off a word), asked once per word.
    public string HoverAt(CodePosition at)
    {
        if ((m_service == null) || (at.Line >= m_doc.LineCount))
        {
            return string.Empty;
        }

        string text = m_doc.LineText(at.Line);
        uint from = System.Math.Min(at.Column, (uint)text.Length);
        uint to = from;
        while ((from > 0) && IsWordChar(text[(int)from - 1]))
        {
            from--;
        }

        while (((int)to < text.Length) && IsWordChar(text[(int)to]))
        {
            to++;
        }

        CodeRange word = new CodeRange(
            new CodePosition(at.Line, from), new CodePosition(at.Line, to));
        if (from == to)
        {
            return string.Empty;
        }

        if ((m_hoverVersion != m_doc.Version) || (m_hoverWord.Start != word.Start)
            || (m_hoverWord.End != word.End))
        {
            m_hoverVersion = m_doc.Version;
            m_hoverWord = word;
            m_hoverInfo = m_service.Hover(m_doc, at) ?? string.Empty;
        }

        return m_hoverInfo;
    }

    // An event from the open list, on its way up through its owner.
    private bool FromCompletion(Event e)
    {
        for (Node? n = e.Target; (n != null) && (n != this); n = n.Parent)
        {
            if (n == m_completion)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsWordChar(char c) =>
        IsNameChar(c) || ((c == '-') && (m_language != null) && m_language.IdentifierDashes);

    // Where the word ending at `at` begins (at itself when none does).
    private CodePosition WordStartBefore(CodePosition at)
    {
        string text = m_doc.LineText(at.Line);
        uint column = System.Math.Min(at.Column, (uint)text.Length);
        while ((column > 0) && IsWordChar(text[(int)column - 1]))
        {
            column--;
        }

        return new CodePosition(at.Line, column);
    }

    // The word typed since the list opened; false when the caret has left it.
    private bool TypedWord(out string word)
    {
        word = string.Empty;
        CodeSelection primary = Primary;
        if (!primary.IsEmpty || (primary.Head.Line != m_wordStart.Line)
            || (primary.Head.Column < m_wordStart.Column))
        {
            return false;
        }

        string text = m_doc.LineText(primary.Head.Line);
        if ((int)primary.Head.Column > text.Length)
        {
            return false;
        }

        word = text[(int)m_wordStart.Column..(int)primary.Head.Column];
        if ((word.Length == 0) && !m_completedEmpty)
        {
            // Back to the start of a word it opened on.
            return false;
        }

        for (int i = 0; i < word.Length; i++)
        {
            if (!IsWordChar(word[i]))
            {
                return false;
            }
        }

        return true;
    }

    // The caret moved or the text changed under the open list: filtered again by the word, else
    // closed when the caret left it or nothing matches.
    private void UpdateCompletion()
    {
        if (!TypedWord(out string word) || (m_completion.Filter(word) == 0))
        {
            CloseCompletion();
            return;
        }

        PlaceCompletion();
    }

    // The word's start, in the root's space, its label lined up with the word.
    private Rect CompletionAnchor()
    {
        Rect caret = CaretRect(m_wordStart);
        Float2 p0 = ConvertToRootSpace(
            new Float2(caret.X - m_completion.LabelInset, caret.Y));
        Float2 p1 = ConvertToRootSpace(
            new Float2(caret.X - m_completion.LabelInset, caret.Y + caret.Height));
        return new Rect(
            p0.X,
            System.Math.Min(p0.Y, p1.Y),
            0.0f,
            System.Math.Abs(p1.Y - p0.Y));
    }

    private void PlaceCompletion()
    {
        EventDispatcher? dispatcher = EventDispatcher;
        if (dispatcher == null)
        {
            return;
        }

        if (dispatcher.IsPopupOpen(m_completion))
        {
            _ = dispatcher.SetPopupAnchorRect(m_completion, CompletionAnchor());
            return;
        }

        // Manual: a press elsewhere is the editor's to close it with, not a press swallowed.
        PopupOptions options = new PopupOptions
        {
            Kind = PopupKind.Manual,
            HasAnchorRect = true,
            AnchorRect = CompletionAnchor(),
            FitContent = true,
        };

        PopupPlacement placement = options.Placement;
        placement.Side = PopupSide.Below;
        placement.Align = PopupAlign.Start;
        placement.Gap = 2.0f;
        placement.Shrink = true;
        options.Placement = placement;
        options.OnClosed = reason => { CompletionClosed(); };
        dispatcher.OpenPopup(this, m_completion, options);
    }

    private void CompletionClosed()
    {
        if (!m_completing)
        {
            return;
        }

        m_completing = false;
        KeyContext = "codeeditor";
    }

    // After a character typed: a trigger opens the list afresh; a word's letter opens it.
    private void CompleteAfterTyping(string text)
    {
        if ((m_service == null) || (text.Length != 1))
        {
            return;
        }

        char c = text[0];
        string triggers = m_service.CompletionTriggers;
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i] == c)
            {
                _ = TriggerCompletion(false, c);
                return;
            }
        }

        if (!m_completing && IsWordChar(c))
        {
            _ = TriggerCompletion(false);
        }
    }
}
