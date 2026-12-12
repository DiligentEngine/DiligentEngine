using System;
using System.Collections.Generic;
using Diligent.Core.Logging;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

// Recognizers turn a log line's text into references for lines logged without them: most of the
// engine's lines, a compiler's output, a stack trace. Each is a matcher over the message that adds
// the references it finds, with the part of the message each stands for. A host keeps one set
// (LogReferenceRecognizers) and runs it when it shows or returns a line; the console then links the
// parts and log_read returns them. Two come with the engine: paths of files in the project, with a
// line and column when the text gives them (`file(12,5)`, `file:12:5`), and the ids of the
// project's assets.

/// Adds what it finds in `message` to `outFound`.
///
/// The Beef nested this typealias in the set; a delegate of its own reads better at every call
/// site, as `ExportHook` does.
public delegate void LogReferenceRecognizer(string message, List<LogReference> outFound);

public sealed class LogReferenceRecognizers
{
    private readonly List<(ulong Id, LogReferenceRecognizer Recognize)> m_recognizers = [];

    private ulong m_nextId = 1;

    public int Count => m_recognizers.Count;

    /// Paths of files under `projectRoot` (absolute, in either separator), and paths starting with
    /// the project's Code/ folder, which are read under it: each a source reference with the file's
    /// absolute path, and the line and column after it as `(12,5)`, `(12)`, `:12:5` or `:12` (its
    /// part takes them in).
    public static LogReferenceRecognizer SourcePath(string projectRoot, string codeFolder = "Code")
    {
        ArgumentNullException.ThrowIfNull(projectRoot);
        string root = projectRoot.TrimEnd('/', '\\');
        string code = codeFolder;
        return (message, outFound) =>
        {
            if (root.Length == 0)
            {
                return;
            }

            for (int i = 0; i < message.Length; i++)
            {
                // A path starts at the project's root, or at "Code/" where a word starts.
                int after = 0;
                bool relative = false;
                if ((message.Length - i) > root.Length)
                {
                    bool matches = true;
                    for (int k = 0; (k < root.Length) && matches; k++)
                    {
                        char a = message[i + k];
                        char b = root[k];
                        matches = (a == b) || (IsSeparator(a) && IsSeparator(b));
                    }

                    if (matches && IsSeparator(message[i + root.Length]))
                    {
                        after = i + root.Length + 1;
                    }
                }

                if ((after == 0) && ((i == 0) || (message[i - 1] == ' ') || (message[i - 1] == '\'')
                    || (message[i - 1] == '"') || (message[i - 1] == '(')))
                {
                    ReadOnlySpan<char> rest = message.AsSpan(i);
                    if ((rest.Length > (code.Length + 1))
                        && rest.StartsWith(code, StringComparison.Ordinal)
                        && IsSeparator(rest[code.Length]))
                    {
                        after = i + code.Length + 1;
                        relative = true;
                    }
                }

                if (after == 0)
                {
                    continue;
                }

                int end = PathEnd(message, after);
                if (end <= after)
                {
                    continue;
                }

                string text = message[i..end];
                string file = (relative ? IoPath.Join(root, text) : text).Replace('\\', '/');

                // The line and column: (12,5), (12), :12:5 or :12.
                uint line = 0;
                uint column = 0;
                int stop = end;
                if ((end < message.Length) && (message[end] == '('))
                {
                    line = NumberAt(message, end + 1, out int digits);
                    int at = end + 1 + digits;
                    if ((digits > 0) && (at < message.Length) && (message[at] == ','))
                    {
                        column = NumberAt(message, at + 1, out int more);
                        at += 1 + more;
                    }

                    if ((digits > 0) && (at < message.Length) && (message[at] == ')'))
                    {
                        stop = at + 1;
                    }
                    else
                    {
                        line = 0;
                        column = 0;
                    }
                }
                else if ((end < message.Length) && (message[end] == ':'))
                {
                    line = NumberAt(message, end + 1, out int digits);
                    stop = end + 1 + digits;
                    if ((stop < message.Length) && (message[stop] == ':'))
                    {
                        column = NumberAt(message, stop + 1, out int more);
                        if (more > 0)
                        {
                            stop += 1 + more;
                        }
                    }
                }

                LogReference reference = LogReference.ForSource(file, line, column);
                reference.Start = i;
                reference.Length = stop - i;
                outFound.Add(reference);
                i = stop - 1;
            }
        };
    }

    /// Asset ids in their text form (with or without braces) that `known` says are the project's
    /// assets: each an asset reference.
    public static LogReferenceRecognizer AssetId(Func<Guid, bool>? known)
    {
        return (message, outFound) =>
        {
            const int Length = 36;
            for (int i = 0; (i + Length) <= message.Length; i++)
            {
                // A guid's dashes sit at 8, 13, 18 and 23; checked first to skip most text.
                if ((message[i + 8] != '-') || (message[i + 13] != '-') || (message[i + 18] != '-')
                    || (message[i + 23] != '-'))
                {
                    continue;
                }

                if (!Guid.TryParseExact(message.AsSpan(i, Length), "D", out Guid id))
                {
                    continue;
                }

                if ((known == null) || !known(id))
                {
                    continue;
                }

                bool braced = (i > 0) && (message[i - 1] == '{')
                    && ((i + Length) < message.Length) && (message[i + Length] == '}');
                LogReference reference = LogReference.ForAsset(id);
                reference.Start = braced ? (i - 1) : i;
                reference.Length = braced ? (Length + 2) : Length;
                outFound.Add(reference);
                i += Length - 1;
            }
        };
    }

    /// Adds a recognizer; the id removes it.
    public ulong Add(LogReferenceRecognizer recognizer)
    {
        m_recognizers.Add((m_nextId, recognizer));
        return m_nextId++;
    }

    public void Remove(ulong id)
    {
        for (int i = 0; i < m_recognizers.Count; i++)
        {
            if (m_recognizers[i].Id == id)
            {
                m_recognizers.RemoveAt(i);
                return;
            }
        }
    }

    /// What every recognizer finds in `message`, appended to `outFound` in the order of their
    /// parts; where two overlap, the one that starts first (else the longer) is kept.
    public void Recognize(string message, List<LogReference> outFound)
    {
        ArgumentNullException.ThrowIfNull(outFound);
        List<LogReference> found = [];
        foreach ((ulong Id, LogReferenceRecognizer Recognize) entry in m_recognizers)
        {
            entry.Recognize(message, found);
        }

        // Insertion sort, stable: few per line.
        for (int i = 1; i < found.Count; i++)
        {
            for (int k = i; (k > 0) && Before(found[k], found[k - 1]); k--)
            {
                (found[k], found[k - 1]) = (found[k - 1], found[k]);
            }
        }

        LogReference? kept = null;
        foreach (LogReference reference in found)
        {
            if ((kept == null) || (reference.Start >= (kept.Start + kept.Length)))
            {
                outFound.Add(reference);
                kept = reference;
            }
        }
    }

    /// A line's references, appended to `outAll`: copies of those its log call attached first, then
    /// those recognized in it that overlap none of the attached parts, so a place links once.
    public void Of(string message, ReadOnlySpan<LogReference> attached, List<LogReference> outAll)
    {
        ArgumentNullException.ThrowIfNull(outAll);
        foreach (LogReference reference in attached)
        {
            outAll.Add(reference.Clone());
        }

        List<LogReference> recognized = [];
        Recognize(message, recognized);
        foreach (LogReference reference in recognized)
        {
            bool overlaps = false;
            foreach (LogReference given in attached)
            {
                overlaps |= (given.Length > 0)
                    && (reference.Start < (given.Start + given.Length))
                    && (given.Start < (reference.Start + reference.Length));
            }

            if (!overlaps)
            {
                outAll.Add(reference);
            }
        }
    }

    private static bool Before(LogReference a, LogReference b) =>
        (a.Start != b.Start) ? (a.Start < b.Start) : (a.Length > b.Length);

    private static bool IsSeparator(char c) => (c == '/') || (c == '\\');

    /// The number at `at`, how many digits it took in `length`; 0 when there is none.
    private static uint NumberAt(string text, int at, out int length)
    {
        uint value = 0;
        length = 0;
        while (((at + length) < text.Length) && char.IsAsciiDigit(text[at + length]) && (length < 9))
        {
            value = (value * 10) + (uint)(text[at + length] - '0');
            length++;
        }

        return value;
    }

    /// Where a path that starts at `start` ends: at whitespace, a quote, a bracket, a comma, or a
    /// colon that a number follows (a line).
    private static int PathEnd(string text, int start)
    {
        int end = start;
        while (end < text.Length)
        {
            char c = text[end];
            if ((c == ' ') || (c == '\t') || (c == '\n') || (c == '"') || (c == '\'') || (c == '(')
                || (c == ')') || (c == ',') || (c == '[') || (c == ']') || (c == '<') || (c == '>'))
            {
                break;
            }

            if ((c == ':') && ((end + 1) < text.Length) && char.IsAsciiDigit(text[end + 1]))
            {
                break;
            }

            end++;
        }

        // A sentence's full stop is not the path's.
        while ((end > start)
            && ((text[end - 1] == '.') || (text[end - 1] == ':') || (text[end - 1] == ';')))
        {
            end--;
        }

        return end;
    }
}
