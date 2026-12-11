using System;
using System.Collections.Generic;

namespace Diligent.GUI;

// The language service: what the editor asks its host for, so the widget stays language-neutral
// (Godot's and Zero's): completions at a place, and what to say about the word under the pointer.
// The host answers from its compiler (a script module's API, the markup registry); the library
// ships none, as it ships no language.
//
// The completion list: a core popup that never takes the focus (the editor keeps the keys, its
// "completing" key context sending Up, Down, Return, Tab and Escape to the list), filtered fuzzily
// as the word grows (zed's and VS Code's: the letters in order, a match at the start or at a
// word's start, and a run of them, scoring higher), each row its kind, its label with the matched
// letters marked, and its detail.

/// What a completion is, for its mark and its colour (the list's part of the kind's name).
public enum CodeCompletionKind : byte
{
    Text,
    Keyword,
    Variable,
    Function,
    Method,
    Property,
    Field,
    Type,
    Enum,
    EnumMember,
    Constant,
    Module,
    Snippet,
    Count,
}

/// A completion the service offers. A class: it owns its texts; Set copies another.
public sealed class CodeCompletionItem
{
    /// What the list shows and the typed word is matched against.
    public string Label { get; set; } = string.Empty;

    public CodeCompletionKind Kind { get; set; } = CodeCompletionKind.Text;

    /// Shown dim at the row's end (a type, a signature).
    public string Detail { get; set; } = string.Empty;

    /// What accepting puts in place of the typed word; empty: the label.
    public string Insert { get; set; } = string.Empty;

    /// Makes this a copy of `other`.
    public void Set(CodeCompletionItem other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Label = other.Label;
        Kind = other.Kind;
        Detail = other.Detail;
        Insert = other.Insert;
    }
}

/// What the editor asks completions for.
public struct CodeCompletionRequest : IEquatable<CodeCompletionRequest>
{
    /// The primary caret.
    public CodePosition At;

    /// Where the word being typed begins (At when none is).
    public CodePosition WordStart;

    /// Asked for (Ctrl+Space) rather than opened by typing.
    public bool Invoked;

    /// The trigger character just typed (a `.`), else 0.
    public char Trigger;

    public static bool operator ==(CodeCompletionRequest a, CodeCompletionRequest o) =>
        a.Equals(o);

    public static bool operator !=(CodeCompletionRequest a, CodeCompletionRequest o) =>
        !a.Equals(o);

    public bool Equals(CodeCompletionRequest other) =>
        (At == other.At) && (WordStart == other.WordStart) && (Invoked == other.Invoked)
            && (Trigger == other.Trigger);

    public override bool Equals(object? obj) =>
        (obj is CodeCompletionRequest other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(At, WordStart, Invoked, Trigger);
}

/// The host's: completions and hover for its language. Asked on the GUI's thread, at once.
public interface ICodeLanguageService
{
    /// The characters that open the list when typed (`.` and `:`), with an empty word.
    string CompletionTriggers { get; }

    /// Every completion that may apply at `request.At`, each new, added to `outItems`; the editor
    /// filters them by the word as it is typed, asking again only when the list opens or a trigger
    /// is typed.
    void Complete(CodeDocument document, CodeCompletionRequest request,
        List<CodeCompletionItem> outItems);

    /// What to say of what is at `at` (a declaration, a value while debugging); null: nothing.
    string? Hover(CodeDocument document, CodePosition at);
}

public static partial class Coding
{
    public static string CodeCompletionKindName(CodeCompletionKind kind)
    {
        int i = (int)kind;
        return CodeCompletionDetail.KindNames[
            (i < (int)CodeCompletionKind.Count) ? i : 0];
    }

    /// The letter a row marks its kind with (in the kind's colour).
    public static string CodeCompletionKindMark(CodeCompletionKind kind)
    {
        int i = (int)kind;
        return CodeCompletionDetail.KindMarks[
            (i < (int)CodeCompletionKind.Count) ? i : 0];
    }

    /// How well `pattern` matches `label` fuzzily: below 0 none, else higher better. Its letters
    /// must come in order, case aside, the first at the label's start or a word's (after `_`, `-`
    /// or `.`, or a capital after a small letter); each scores, more at the start, at a word's
    /// start (the first letter most), right after the letter before it, and in the pattern's case.
    /// `positions`, when given, gets the index of each matched letter.
    public static int CodeFuzzyMatch(ReadOnlySpan<char> pattern, ReadOnlySpan<char> label,
        List<uint>? positions = null)
    {
        positions?.Clear();
        int m = pattern.Length;
        int n = label.Length;
        if (m == 0)
        {
            return 0;
        }

        if (m > n)
        {
            return -1;
        }

        const int patternMost = 32;
        const int labelMost = 128;
        if ((m > patternMost) || (n > labelMost))
        {
            // Too long to weigh: a prefix, case aside, or nothing.
            for (int i = 0; i < m; i++)
            {
                if (Lower(pattern[i]) != Lower(label[i]))
                {
                    return -1;
                }
            }

            if (positions != null)
            {
                for (int i = 0; i < m; i++)
                {
                    positions.Add((uint)i);
                }
            }

            return m;
        }

        const short none = -32000;
        Span<short> score = stackalloc short[patternMost * labelMost];
        Span<byte> from = stackalloc byte[patternMost * labelMost];
        for (int j = 0; j < n; j++)
        {
            score[j] = ((Lower(pattern[0]) == Lower(label[j])) && WordStart(label, j))
                ? Letter(pattern, label, 0, j)
                : none;
            from[j] = 0;
        }

        for (int i = 1; i < m; i++)
        {
            // The best of row i - 1 before j - 1.
            short best = none;
            byte bestAt = 0;
            for (int j = 0; j < n; j++)
            {
                score[(i * labelMost) + j] = none;
                from[(i * labelMost) + j] = 0;
                if ((j >= 2) && (score[((i - 1) * labelMost) + j - 2] > best))
                {
                    best = score[((i - 1) * labelMost) + j - 2];
                    bestAt = (byte)(j - 2);
                }

                if ((j == 0) || (Lower(pattern[i]) != Lower(label[j])))
                {
                    continue;
                }

                short run = (score[((i - 1) * labelMost) + j - 1] > none)
                    ? (short)(score[((i - 1) * labelMost) + j - 1] + 5)
                    : none;
                if ((run == none) && (best == none))
                {
                    continue;
                }

                if (run >= best)
                {
                    score[(i * labelMost) + j] =
                        (short)(run + Letter(pattern, label, i, j));
                    from[(i * labelMost) + j] = (byte)(j - 1);
                }
                else
                {
                    score[(i * labelMost) + j] =
                        (short)(best + Letter(pattern, label, i, j));
                    from[(i * labelMost) + j] = bestAt;
                }
            }
        }

        short total = none;
        int end = 0;
        for (int j = 0; j < n; j++)
        {
            if (score[((m - 1) * labelMost) + j] > total)
            {
                total = score[((m - 1) * labelMost) + j];
                end = j;
            }
        }

        if (total == none)
        {
            return -1;
        }

        if (positions != null)
        {
            System.Runtime.InteropServices.CollectionsMarshal.SetCount(positions, m);
            int j = end;
            for (int i = m - 1; i >= 0; i--)
            {
                positions[i] = (uint)j;
                j = from[(i * labelMost) + j];
            }
        }

        return total;
    }

    private static char Lower(char c) =>
        ((c >= 'A') && (c <= 'Z')) ? (char)(c + 32) : c;

    private static bool IsUpper(char c) => (c >= 'A') && (c <= 'Z');

    private static bool IsLower(char c) => (c >= 'a') && (c <= 'z');

    private static bool WordStart(ReadOnlySpan<char> label, int j)
    {
        if (j == 0)
        {
            return true;
        }

        char before = label[j - 1];
        return (before == '_') || (before == '-') || (before == '.') || (before == ' ')
            || (IsLower(before) && IsUpper(label[j]));
    }

    // A later letter at a word's start counts less, so a run ("pos" in position) beats an
    // acronym's letters scattered over words ("pOrderSet").
    private static short Letter(ReadOnlySpan<char> pattern, ReadOnlySpan<char> label, int i,
        int j) =>
        (short)(1
            + ((j == 0) ? 8 : WordStart(label, j) ? ((i == 0) ? 6 : 3) : 0)
            + ((pattern[i] == label[j]) ? 1 : 0));
}

/// What CodeCompletion keeps out of the public surface: the kinds' names and marks.
internal static class CodeCompletionDetail
{
    public static readonly string[] KindNames =
    [
        "text", "keyword", "variable", "function", "method", "property", "field", "type", "enum",
        "enum-member", "constant", "module", "snippet",
    ];

    public static readonly string[] KindMarks =
    [
        "t", "k", "v", "f", "m", "p", "d", "T", "E", "e", "c", "M", "s",
    ];
}
