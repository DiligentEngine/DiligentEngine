using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.GUI;

/// A language's definition. A class: it owns its lists; Set copies another deeply (Prepared again
/// when the other was).
public sealed class CodeLanguage : ISerializable
{
    // Each rule's context to enter, in context order.
    private readonly List<int> m_enter = [];
    private readonly Dictionary<string, CodeToken> m_words = new Dictionary<string, CodeToken>(
        StringComparer.Ordinal);

    private bool m_prepared;

    /// What its owners register it by ("angelscript").
    public string Id { get; set; } = string.Empty;

    /// What it is called ("AngelScript").
    public string Name { get; set; } = string.Empty;

    /// File name endings it is for ("as").
    public List<string> Extensions { get; } = [];

    /// Names may hold '-' and begin with it (CSS's).
    public bool IdentifierDashes { get; set; }

    public List<CodeWords> Words { get; } = [];

    /// The first is where a file starts.
    public List<CodeContext> Contexts { get; } = [];

    /// What a line comment begins with ("//", "--").
    public string LineComment { get; set; } = string.Empty;

    /// A block comment's ends ("/*" "*/", "&lt;!--" "--&gt;").
    public CodePair BlockComment { get; } = new CodePair();

    /// Matched, and indent between ("(" ")", "{" "}").
    public List<CodePair> Brackets { get; } = [];

    /// Typing the open puts the close ("(" ")", "\"" "\"").
    public List<CodePair> AutoClose { get; } = [];

    /// What, ending a line, indents the next (space-separated: "{ ( [", Luau's "then do").
    public string IndentAfter { get; set; } = string.Empty;

    /// What, first on its line, outdents it ("}", Luau's "end else until").
    public string OutdentFirst { get; set; } = string.Empty;

    /// By indentation rather than by its brackets (Luau's blocks, markup).
    public bool FoldByIndent { get; set; }

    /// A line beginning with it opens a fold to its RegionEnd ("#pragma region").
    public string RegionStart { get; set; } = string.Empty;

    public string RegionEnd { get; set; } = string.Empty;

    /// Makes this a copy of `other`.
    public void Set(CodeLanguage other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Id = other.Id;
        Name = other.Name;
        Extensions.Clear();
        Extensions.AddRange(other.Extensions);
        IdentifierDashes = other.IdentifierDashes;
        Words.Clear();
        foreach (CodeWords words in other.Words)
        {
            CodeWords copy = new CodeWords();
            copy.Set(words);
            Words.Add(copy);
        }

        Contexts.Clear();
        foreach (CodeContext context in other.Contexts)
        {
            CodeContext copy = new CodeContext();
            copy.Set(context);
            Contexts.Add(copy);
        }

        LineComment = other.LineComment;
        BlockComment.Set(other.BlockComment);
        CodeLanguageDetail.CopyPairs(other.Brackets, Brackets);
        CodeLanguageDetail.CopyPairs(other.AutoClose, AutoClose);
        IndentAfter = other.IndentAfter;
        OutdentFirst = other.OutdentFirst;
        FoldByIndent = other.FoldByIndent;
        RegionStart = other.RegionStart;
        RegionEnd = other.RegionEnd;
        m_enter.Clear();
        m_words.Clear();
        m_prepared = false;
        if (other.m_prepared)
        {
            Prepare();
        }
    }

    /// Resolves what refers by name (a rule's context, the words), once after it is filled in or
    /// read; tokenizing asks it first.
    public void Prepare()
    {
        m_enter.Clear();
        foreach (CodeContext context in Contexts)
        {
            foreach (CodeRule rule in context.Rules)
            {
                int index = -1;
                if (rule.Enter.Length != 0)
                {
                    for (int i = 0; i < Contexts.Count; i++)
                    {
                        if (string.Equals(
                            Contexts[i].Name, rule.Enter, StringComparison.Ordinal))
                        {
                            index = i;
                        }
                    }
                }

                m_enter.Add(index);
            }
        }

        m_words.Clear();
        foreach (CodeWords group in Words)
        {
            string list = group.List;
            int at = 0;
            while (at < list.Length)
            {
                while ((at < list.Length) && IsSpace(list[at]))
                {
                    at++;
                }

                int end = at;
                while ((end < list.Length) && !IsSpace(list[end]))
                {
                    end++;
                }

                if (end > at)
                {
                    m_words[list[at..end]] = group.Token;
                }

                at = end;
            }
        }

        m_prepared = true;
    }

    /// Tokenizes `line` from `state` (the line before's end), leaving it as this line ends; the
    /// runs in order, those of one token joined, in `outSpans`.
    public void Tokenize(ReadOnlySpan<char> line, ref CodeLexState state, List<CodeSpan> outSpans)
    {
        ArgumentNullException.ThrowIfNull(outSpans);

        outSpans.Clear();
        if (!m_prepared || (Contexts.Count == 0))
        {
            if (line.Length != 0)
            {
                outSpans.Add(new CodeSpan(0, (uint)line.Length, CodeToken.Text));
            }

            return;
        }

        int pos = 0;
        while (pos < line.Length)
        {
            byte top = ((int)state.Top < Contexts.Count) ? state.Top : (byte)0;
            CodeContext context = Contexts[top];
            if ((context.Escape.Length != 0) && StartsAt(line, pos, context.Escape))
            {
                int escaped = System.Math.Min(
                    line.Length, NextChar(line, pos + context.Escape.Length));
                Emit(outSpans, pos, escaped, CodeToken.Escape);
                pos = escaped;
                continue;
            }

            bool matched = false;
            int ruleBase = RuleBase(top);
            for (int r = 0; r < context.Rules.Count; r++)
            {
                CodeRule rule = context.Rules[r];
                if (rule.LineStart && !OnlySpaceBefore(line, pos))
                {
                    continue;
                }

                byte level = state.Level;
                int length = MatchAt(rule, line, pos, ref level);
                if (length == 0)
                {
                    continue;
                }

                CodeToken token = rule.Token;
                if ((rule.Match == CodeMatch.Identifier)
                    && m_words.TryGetValue(
                        new string(line.Slice(pos, length)), out CodeToken named))
                {
                    token = named;
                }

                Emit(outSpans, pos, pos + length, token);
                pos += length;
                for (byte i = 0; (i < rule.Leave) && (state.Depth > 0); i++)
                {
                    state.Depth--;
                }

                int enter = m_enter[ruleBase + r];
                if ((enter >= 0) && (state.Depth < CodeLexState.Depths))
                {
                    state[state.Depth++] = (byte)enter;
                }

                if (rule.Match == CodeMatch.LongOpen)
                {
                    state.Level = level;
                }

                matched = true;
                break;
            }

            if (matched)
            {
                continue;
            }

            int end = NextChar(line, pos);
            Emit(outSpans, pos, end, context.Token);
            pos = end;
        }

        // A line comment, a preprocessor line: done where the line is.
        while ((state.Depth > 0) && ((int)state.Top < Contexts.Count)
            && Contexts[state.Top].EndsAtLineEnd)
        {
            state.Depth--;
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        string id = Id;
        CodeLanguageDetail.Optional(ar, "id", ref id);
        Id = id;
        string name = Name;
        CodeLanguageDetail.Optional(ar, "name", ref name);
        Name = name;
        CodeLanguageDetail.Optional(ar, "extensions", Extensions);
        bool dashes = IdentifierDashes;
        CodeLanguageDetail.Optional(ar, "identifierDashes", ref dashes);
        IdentifierDashes = dashes;
        CodeLanguageDetail.Optional(ar, "words", Words);
        CodeLanguageDetail.Optional(ar, "contexts", Contexts);
        string lineComment = LineComment;
        CodeLanguageDetail.Optional(ar, "lineComment", ref lineComment);
        LineComment = lineComment;
        if ((ar.Mode != SerializeMode.Read) || ar.HasKey("blockComment"))
        {
            ar.Key("blockComment");
            ((ISerializable)BlockComment).Serialize(ar);
        }

        CodeLanguageDetail.Optional(ar, "brackets", Brackets);
        CodeLanguageDetail.Optional(ar, "autoClose", AutoClose);
        string indentAfter = IndentAfter;
        CodeLanguageDetail.Optional(ar, "indentAfter", ref indentAfter);
        IndentAfter = indentAfter;
        string outdentFirst = OutdentFirst;
        CodeLanguageDetail.Optional(ar, "outdentFirst", ref outdentFirst);
        OutdentFirst = outdentFirst;
        bool foldByIndent = FoldByIndent;
        CodeLanguageDetail.Optional(ar, "foldByIndent", ref foldByIndent);
        FoldByIndent = foldByIndent;
        string regionStart = RegionStart;
        CodeLanguageDetail.Optional(ar, "regionStart", ref regionStart);
        RegionStart = regionStart;
        string regionEnd = RegionEnd;
        CodeLanguageDetail.Optional(ar, "regionEnd", ref regionEnd);
        RegionEnd = regionEnd;
        ar.EndObject();
        if (ar.Mode == SerializeMode.Read)
        {
            Prepare();
        }
    }

    private static bool IsSpace(char c) =>
        (c == ' ') || (c == '\n') || (c == '\t') || (c == '\r');

    private static void Emit(List<CodeSpan> spans, int start, int end, CodeToken token)
    {
        if (end <= start)
        {
            return;
        }

        if ((spans.Count != 0) && (spans[^1].End == (uint)start)
            && (spans[^1].Token == token))
        {
            CodeSpan last = spans[^1];
            last.End = (uint)end;
            spans[^1] = last;
        }
        else
        {
            spans.Add(new CodeSpan((uint)start, (uint)end, token));
        }
    }

    private static bool StartsAt(ReadOnlySpan<char> line, int pos, ReadOnlySpan<char> text) =>
        (text.Length != 0) && (pos + text.Length <= line.Length)
            && line.Slice(pos, text.Length).Equals(text, StringComparison.Ordinal);

    private static int NextChar(ReadOnlySpan<char> line, int pos)
    {
        pos++;
        while ((pos < line.Length) && char.IsLowSurrogate(line[pos]))
        {
            pos++;
        }

        return pos;
    }

    private static bool OnlySpaceBefore(ReadOnlySpan<char> line, int pos)
    {
        for (int i = 0; i < pos; i++)
        {
            if ((line[i] != ' ') && (line[i] != '\t'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Holds(ReadOnlySpan<char> set, char c)
    {
        foreach (char each in set)
        {
            if (each == c)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDigit(char c) => (c >= '0') && (c <= '9');

    private static bool IsNameStart(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z')) || (c == '_') || (c >= 0x80);

    private int RuleBase(byte context)
    {
        int found = 0;
        for (byte i = 0; i < context; i++)
        {
            found += Contexts[i].Rules.Count;
        }

        return found;
    }

    private bool IsNamePart(char c) =>
        IsNameStart(c) || IsDigit(c) || (IdentifierDashes && (c == '-'));

    private int MatchAt(CodeRule rule, ReadOnlySpan<char> line, int pos, ref byte level)
    {
        switch (rule.Match)
        {
            case CodeMatch.Literal:
                return StartsAt(line, pos, rule.Text) ? rule.Text.Length : 0;

            case CodeMatch.Identifier:
                {
                    // With dashes (CSS), a name may begin with them: `-webkit-x`, `--token`.
                    int start = pos;
                    while (IdentifierDashes && (start < line.Length) && (line[start] == '-'))
                    {
                        start++;
                    }

                    if ((start >= line.Length) || !IsNameStart(line[start])
                        || ((pos > 0) && IsNamePart(line[pos - 1])))
                    {
                        return 0;
                    }

                    int end = pos + 1;
                    while ((end < line.Length) && IsNamePart(line[end]))
                    {
                        end++;
                    }

                    return end - pos;
                }

            case CodeMatch.Number:
                return MatchNumber(line, pos);

            case CodeMatch.AnyOf:
                return Holds(rule.Text, line[pos]) ? 1 : 0;

            case CodeMatch.Run:
                {
                    int end = pos;
                    while ((end < line.Length) && Holds(rule.Text, line[end]))
                    {
                        end++;
                    }

                    return end - pos;
                }

            case CodeMatch.LineRest:
                return line.Length - pos;

            case CodeMatch.LongOpen:
                {
                    if ((rule.Text.Length == 0) || (line[pos] != rule.Text[0]))
                    {
                        return 0;
                    }

                    int end = pos + 1;
                    byte equals = 0;
                    while ((end < line.Length) && (line[end] == '='))
                    {
                        end++;
                        equals++;
                    }

                    if ((end >= line.Length) || (line[end] != rule.Text[0]))
                    {
                        return 0;
                    }

                    level = equals;
                    return end + 1 - pos;
                }

            default:
                {
                    if ((rule.Text.Length == 0) || (line[pos] != rule.Text[0]))
                    {
                        return 0;
                    }

                    int end = pos + 1;
                    for (byte i = 0; i < level; i++, end++)
                    {
                        if ((end >= line.Length) || (line[end] != '='))
                        {
                            return 0;
                        }
                    }

                    if ((end >= line.Length) || (line[end] != rule.Text[0]))
                    {
                        return 0;
                    }

                    return end + 1 - pos;
                }
        }
    }

    private int MatchNumber(ReadOnlySpan<char> line, int pos)
    {
        if ((pos > 0) && IsNamePart(line[pos - 1]))
        {
            // A digit inside a name.
            return 0;
        }

        int end = pos;
        if (StartsAt(line, pos, "0x") || StartsAt(line, pos, "0X"))
        {
            end += 2;
            while ((end < line.Length)
                && (IsDigit(line[end]) || ((line[end] >= 'a') && (line[end] <= 'f'))
                    || ((line[end] >= 'A') && (line[end] <= 'F')) || (line[end] == '_')))
            {
                end++;
            }

            return (end > pos + 2) ? (end - pos) : 0;
        }

        bool startsWithDot = line[pos] == '.';
        if (!IsDigit(line[pos])
            && !(startsWithDot && (pos + 1 < line.Length) && IsDigit(line[pos + 1])))
        {
            return 0;
        }

        while ((end < line.Length) && (IsDigit(line[end]) || (line[end] == '_')))
        {
            end++;
        }

        if ((end < line.Length) && (line[end] == '.')
            && !((end + 1 < line.Length) && (line[end + 1] == '.')))
        {
            end++;
            while ((end < line.Length) && IsDigit(line[end]))
            {
                end++;
            }
        }

        if ((end < line.Length) && ((line[end] == 'e') || (line[end] == 'E')))
        {
            int at = end + 1;
            if ((at < line.Length) && ((line[at] == '+') || (line[at] == '-')))
            {
                at++;
            }

            if ((at < line.Length) && IsDigit(line[at]))
            {
                end = at;
                while ((end < line.Length) && IsDigit(line[end]))
                {
                    end++;
                }
            }
        }

        while ((end < line.Length)
            && (((line[end] >= 'a') && (line[end] <= 'z'))
                || ((line[end] >= 'A') && (line[end] <= 'Z'))))
        {
            // A suffix: 1.0f, 10u, 2ull.
            end++;
        }

        return end - pos;
    }
}

/// What CodeLanguage keeps out of the public surface: the names of the tokens and the matches, and
/// how a definition reads its optional fields.
internal static class CodeLanguageDetail
{
    public static readonly string[] TokenNames =
    [
        "text", "keyword", "type", "constant", "builtin", "number",
        "string", "escape", "comment", "preprocessor", "operator", "punctuation",
        "tag", "attribute", "property", "selector", "invalid",
    ];

    public static readonly string[] MatchNames =
    [
        "literal", "identifier", "number", "any-of", "run", "line-rest", "long-open",
        "long-close",
    ];

    // A field read only where the definition has it (a definition writes only what it sets).
    public static void Optional(ISerializer ar, ReadOnlySpan<char> key, ref string value)
    {
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        Serializing.Serialize(ar, key, ref value);
    }

    public static void Optional(ISerializer ar, ReadOnlySpan<char> key, ref bool value)
    {
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        ar.Key(key);
        Serializing.Serialize(ar, ref value);
    }

    public static void Optional(ISerializer ar, ReadOnlySpan<char> key, ref byte value)
    {
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        ar.Key(key);
        Serializing.Serialize(ar, ref value);
    }

    public static void Optional(ISerializer ar, ReadOnlySpan<char> key, List<string> value)
    {
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        ar.Key(key);
        Serializing.SerializeList(ar, value);
    }

    public static void Optional<T>(ISerializer ar, ReadOnlySpan<char> key, List<T> value)
        where T : ISerializable, new()
    {
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        ar.Key(key);
        Objects(ar, value);
    }

    // A token by its name (`keyword`).
    public static void TokenField(ISerializer ar, ReadOnlySpan<char> key, ref CodeToken token)
    {
        string name = Coding.CodeTokenName(token);
        if ((ar.Mode == SerializeMode.Read) && !ar.HasKey(key))
        {
            return;
        }

        Serializing.Serialize(ar, key, ref name);
        token = Coding.CodeTokenNamed(name);
    }

    public static void CopyPairs(List<CodePair> from, List<CodePair> to)
    {
        to.Clear();
        foreach (CodePair pair in from)
        {
            to.Add(new CodePair(pair.Open, pair.Close));
        }
    }

    // A list of definitions' parts, each describing itself, as the core's SerializeList moves one:
    // count prefixed; reading, what was there goes and each read part is new.
    private static void Objects<T>(ISerializer ar, List<T> list)
        where T : ISerializable, new()
    {
        uint count = (uint)list.Count;
        ar.BeginArray(ref count);
        if ((ar.Mode == SerializeMode.Read) && !ar.IsPayloadOk)
        {
            // The read has failed: the count it read is not data.
            count = 0;
        }

        if (ar.Mode == SerializeMode.Read)
        {
            list.Clear();
            for (uint i = 0; i < count; i++)
            {
                T element = new T();
                element.Serialize(ar);
                if (!ar.IsPayloadOk)
                {
                    break;
                }

                list.Add(element);
            }
        }
        else
        {
            foreach (T element in list)
            {
                element.Serialize(ar);
            }
        }

        ar.EndArray();
    }
}
