namespace Diligent.Behavior.Pipeline;

using System;
using System.Collections.Generic;
using System.Globalization;

/// Reads MSBuild's own diagnostic lines out of a build's output.
///
/// THE FORMAT IS MSBUILD'S CANONICAL ONE, which every task in a build is expected to print and
/// which every editor already parses:
///
///     path(line,col): error CS0103: text [project]
///     path(line): warning CS0168: text
///     path: error MSB3644: text
///     error NETSDK1045: text
///
/// Parsed rather than asked for structured output on purpose. `dotnet build` can emit a binary log
/// or a structured logger, but both want a file written and read back, and the canonical line is
/// what the compiler prints to a console that a user may also be watching. The cost is this
/// parser; the gain is that nothing has to agree on a side channel.
///
/// THE TRAILING PROJECT IS DROPPED. MSBuild appends " [C:\path\Game.csproj]" to a diagnostic when
/// it came through a project reference, which is noise next to a message naming the file already.
public static class BehaviorBuildDiagnostics
{
    /// Every diagnostic in `output`, in the order it was printed, with duplicates kept: MSBuild
    /// repeats a diagnostic once per target framework, and losing the repeats would make a build
    /// of two frameworks look like a build of one.
    public static List<BehaviorBuildDiagnostic> Parse(string? output)
    {
        List<BehaviorBuildDiagnostic> diagnostics = [];
        if (string.IsNullOrEmpty(output))
        {
            return diagnostics;
        }

        foreach (string raw in output.Split('\n'))
        {
            BehaviorBuildDiagnostic? diagnostic = ParseLine(raw.TrimEnd('\r'));
            if (diagnostic != null)
            {
                diagnostics.Add(diagnostic);
            }
        }

        return diagnostics;
    }

    /// One line, or null when it is not a diagnostic.
    public static BehaviorBuildDiagnostic? ParseLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        string text = line.Trim();

        // The severity word splits the line: everything before it is the place, everything after
        // is the code and the message. Searched for as a word with its colon, since "error" also
        // occurs inside messages ("... caused an error: ...") and a message is not a place.
        int at = IndexOfSeverity(text, out BehaviorBuildSeverity severity, out int severityLength);
        if (at < 0)
        {
            return null;
        }

        string where = text[..at].TrimEnd();
        string rest = text[(at + severityLength)..].TrimStart();

        // The place ends with a colon when there is one at all.
        if (where.EndsWith(':'))
        {
            where = where[..^1].TrimEnd();
        }
        else if (where.Length != 0)
        {
            // "Turret.cs(1,1) error" is not MSBuild's shape; a line that puts something other than
            // a colon before the severity is prose.
            return null;
        }

        string code = string.Empty;
        int colon = rest.IndexOf(':', StringComparison.Ordinal);
        if (colon > 0)
        {
            string candidate = rest[..colon].Trim();
            if (IsDiagnosticCode(candidate))
            {
                code = candidate;
                rest = rest[(colon + 1)..].TrimStart();
            }
        }

        SplitPlace(where, out string file, out int lineNumber, out int column);

        // A PLACE THAT IS NOT A FILE. MSBuild's canonical format puts the ORIGIN there, which is
        // the tool's name when no file is to blame: "MSBUILD : error MSB1009: Project file does
        // not exist". An editor offering to open a file called MSBUILD is worse than offering
        // nothing, so a place with no separator and no extension is dropped and the message keeps
        // the whole story.
        if ((lineNumber == 0) && (file.Length != 0)
            && (file.IndexOf('/') < 0) && (file.IndexOf('\\') < 0) && (file.IndexOf('.') < 0))
        {
            file = string.Empty;
        }
        return new BehaviorBuildDiagnostic
        {
            Severity = severity,
            File = file,
            Line = lineNumber,
            Column = column,
            Code = code,
            Message = StripProject(rest),
        };
    }

    /// Where the severity word starts, as a word: " error " or " warning ", or at the very start
    /// of the line for a diagnostic with no place at all.
    private static int IndexOfSeverity(string text, out BehaviorBuildSeverity severity,
        out int length)
    {
        foreach ((string word, BehaviorBuildSeverity kind) in Words)
        {
            if (text.StartsWith(word + " ", StringComparison.Ordinal))
            {
                severity = kind;
                length = word.Length;
                return 0;
            }

            int at = text.IndexOf(": " + word + " ", StringComparison.Ordinal);
            if (at >= 0)
            {
                severity = kind;
                length = word.Length;

                // Points at the word, with the colon left on the place for the caller to trim.
                return at + 2;
            }
        }

        // MSBuild's canonical form allows a subcategory before the severity, which the trimmer and
        // the AOT compiler use: "Cards.cs(12,5): Trim analysis warning IL2075: ...". Words after
        // the place's colon, then the severity word, then a code: the subcategory goes with the
        // word, and the place stays.
        foreach ((string word, BehaviorBuildSeverity kind) in Words)
        {
            int from = 0;
            int at;
            while ((at = text.IndexOf(" " + word + " ", from, StringComparison.Ordinal)) > 0)
            {
                from = at + 1;
                int colon = text.LastIndexOf(": ", at, StringComparison.Ordinal);
                if ((colon < 0) || !IsSubcategory(text.AsSpan(colon + 2, at - colon - 2)))
                {
                    continue;
                }

                int codeStart = at + word.Length + 2;
                int codeEnd = text.IndexOf(':', codeStart);
                if ((codeEnd < 0) || !IsDiagnosticCode(text[codeStart..codeEnd].Trim()))
                {
                    continue;
                }

                severity = kind;
                length = (at + 1 + word.Length) - (colon + 2);
                return colon + 2;
            }
        }

        severity = BehaviorBuildSeverity.Error;
        length = 0;
        return -1;
    }

    /// "Trim analysis", "AOT analysis": a few words of letters, the subcategory MSBuild's canonical
    /// form allows between the place and the severity.
    private static bool IsSubcategory(ReadOnlySpan<char> words)
    {
        if (words.IsEmpty || (words.Length > 40))
        {
            return false;
        }

        foreach (char c in words)
        {
            if (!char.IsAsciiLetter(c) && (c != ' ') && (c != '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static readonly (string Word, BehaviorBuildSeverity Kind)[] Words =
    [
        ("error", BehaviorBuildSeverity.Error),
        ("warning", BehaviorBuildSeverity.Warning),
    ];

    /// "CS0103", "MSB3644", "NETSDK1045": letters then digits, which is what every tool in a build
    /// emits and what tells a code apart from the first word of a message.
    private static bool IsDiagnosticCode(string candidate)
    {
        if ((candidate.Length < 3) || (candidate.Length > 16))
        {
            return false;
        }

        int digits = 0;
        bool letters = false;
        foreach (char c in candidate)
        {
            if (char.IsAsciiLetter(c))
            {
                if (digits != 0)
                {
                    // Letters after digits: not a code.
                    return false;
                }

                letters = true;
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                ++digits;
                continue;
            }

            return false;
        }

        return letters && (digits > 0);
    }

    /// "Turret.cs(42,9)" into its parts, and a bare path into itself. A path on Windows carries a
    /// drive colon, which is why the place is split here rather than on the first colon.
    private static void SplitPlace(string where, out string file, out int line, out int column)
    {
        file = where;
        line = 0;
        column = 0;
        if (where.Length == 0)
        {
            return;
        }

        int open = where.LastIndexOf('(');
        if ((open <= 0) || !where.EndsWith(')'))
        {
            return;
        }

        string span = where[(open + 1)..^1];
        file = where[..open];

        // "42", "42,9", and the two range shapes MSBuild also prints ("42-45", "42,9,42,20"): the
        // first two numbers are the position and the rest is the extent, which an editor jumping
        // to a line does not need.
        string[] parts = span.Split([',', '-']);
        if ((parts.Length == 0) || !int.TryParse(parts[0], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out line))
        {
            line = 0;
            file = where;
            return;
        }

        if ((parts.Length > 1) && int.TryParse(parts[1], NumberStyles.Integer,
            CultureInfo.InvariantCulture, out int parsedColumn))
        {
            column = parsedColumn;
        }
    }

    /// Drops MSBuild's trailing " [C:\path\Game.csproj]", which names the project a diagnostic
    /// came through rather than anything about the diagnostic.
    private static string StripProject(string message)
    {
        if (!message.EndsWith(']'))
        {
            return message;
        }

        int open = message.LastIndexOf('[');
        if (open <= 0)
        {
            return message;
        }

        string inside = message[(open + 1)..^1];
        bool looksLikeProject = inside.EndsWith("proj", StringComparison.OrdinalIgnoreCase)
            || inside.EndsWith("sln", StringComparison.OrdinalIgnoreCase)
            || inside.EndsWith("slnx", StringComparison.OrdinalIgnoreCase);
        return looksLikeProject ? message[..open].TrimEnd() : message;
    }
}
