using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.GUI;

// A language's definition: a value its owners supply, built in code or read from a file through
// the engine's serialization (a script module's for its language, the sandbox's for its pages);
// the library ships none. A definition is contexts, each a list of rules tried in turn at each
// place of a line: a literal, an identifier (looked up in the language's words: keywords, types,
// constants), a number, one of some characters or a run of them, the rest of the line, and a long
// bracket's open or close (Luau's `[==[`). A rule gives its text a token, and may enter a context
// (a string, a comment, a tag) or leave some; what no rule takes is its context's token, an escape
// character taking the next with it. A context may end at the line's end (a line comment, a
// preprocessor line).
//
// The tokenizer reads one line at a time from the state the line before ended in (the contexts
// entered, a long bracket's level), as every editor surveyed does; a view keeps each line's tokens
// with the state it began in and the line's hash, and stops tokenizing where a line ends in the
// state it ended in before (eepp's).
//
// COLUMNS AND LENGTHS ARE UTF-16 CODE UNITS here as in the document, so the places the Beef
// stepped over a UTF-8 continuation byte step over a surrogate pair's low half instead. A rule's
// own characters are matched one code unit at a time, which is what the Beef did with bytes.

/// What a run of code is: each draws in its part's colour (`codeeditor::keyword`).
public enum CodeToken : byte
{
    Text,
    Keyword,
    Type,
    Constant,
    Builtin,
    Number,
    String,
    Escape,
    Comment,
    Preprocessor,
    Operator,
    Punctuation,
    Tag,
    Attribute,
    Property,
    Selector,
    Invalid,
    Count,
}

/// What a rule matches at a place in a line.
public enum CodeMatch : byte
{
    /// Its text, as it is.
    Literal,

    /// A name (letters, digits, underscores; not first a digit), looked up in the words.
    Identifier,

    /// A number: decimal, 0x hex, with a fraction, an exponent, a suffix.
    Number,

    /// One of its text's characters.
    AnyOf,

    /// One or more of its text's characters (a CSS colour's `#1a2b3c`).
    Run,

    /// The rest of the line.
    LineRest,

    /// Its text's character, '='s, the character again (Luau's `[==[`), the '='s kept.
    LongOpen,

    /// Its text's character, as many '='s as the open's, the character again.
    LongClose,
}

public static partial class Coding
{
    /// A token's name: its part's (`keyword`), and how a definition file writes it.
    public static string CodeTokenName(CodeToken token) =>
        (token < CodeToken.Count) ? CodeLanguageDetail.TokenNames[(int)token] : "text";

    public static CodeToken CodeTokenNamed(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < (int)CodeToken.Count; i++)
        {
            if (name.Equals(CodeLanguageDetail.TokenNames[i], StringComparison.Ordinal))
            {
                return (CodeToken)i;
            }
        }

        return CodeToken.Text;
    }
}

/// A rule of a context. A class: it owns its text; Set copies another deeply.
public sealed class CodeRule : ISerializable
{
    public CodeMatch Match { get; set; } = CodeMatch.Literal;

    /// The literal; the characters of any-of; a long bracket's character.
    public string Text { get; set; } = string.Empty;

    /// An identifier's when the words do not name it.
    public CodeToken Token { get; set; } = CodeToken.Text;

    /// The context it enters, by name (empty: none).
    public string Enter { get; set; } = string.Empty;

    /// How many contexts it leaves (before entering).
    public byte Leave { get; set; }

    /// Only first on its line, past the indent (a `#` line).
    public bool LineStart { get; set; }

    /// Makes this a copy of `other`.
    public void Set(CodeRule other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Match = other.Match;
        Text = other.Text;
        Token = other.Token;
        Enter = other.Enter;
        Leave = other.Leave;
        LineStart = other.LineStart;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        string match = CodeLanguageDetail.MatchNames[(int)Match];
        CodeLanguageDetail.Optional(ar, "match", ref match);
        for (int i = 0; i < CodeLanguageDetail.MatchNames.Length; i++)
        {
            if (string.Equals(match, CodeLanguageDetail.MatchNames[i], StringComparison.Ordinal))
            {
                Match = (CodeMatch)i;
            }
        }

        string text = Text;
        CodeLanguageDetail.Optional(ar, "text", ref text);
        Text = text;
        CodeToken token = Token;
        CodeLanguageDetail.TokenField(ar, "token", ref token);
        Token = token;
        string enter = Enter;
        CodeLanguageDetail.Optional(ar, "enter", ref enter);
        Enter = enter;
        byte leave = Leave;
        CodeLanguageDetail.Optional(ar, "leave", ref leave);
        Leave = leave;
        bool lineStart = LineStart;
        CodeLanguageDetail.Optional(ar, "lineStart", ref lineStart);
        LineStart = lineStart;
        ar.EndObject();
    }
}

/// A context: its rules, its token, its escape. A class: it owns its rules; Set copies another
/// deeply.
public sealed class CodeContext : ISerializable
{
    public string Name { get; set; } = string.Empty;

    /// What no rule takes is.
    public CodeToken Token { get; set; } = CodeToken.Text;

    /// An escape: it and the character after it, escape tokens.
    public string Escape { get; set; } = string.Empty;

    /// Left where its line ends.
    public bool EndsAtLineEnd { get; set; }

    public List<CodeRule> Rules { get; } = [];

    /// Makes this a copy of `other`.
    public void Set(CodeContext other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Name = other.Name;
        Token = other.Token;
        Escape = other.Escape;
        EndsAtLineEnd = other.EndsAtLineEnd;
        Rules.Clear();
        foreach (CodeRule rule in other.Rules)
        {
            CodeRule copy = new CodeRule();
            copy.Set(rule);
            Rules.Add(copy);
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        string name = Name;
        CodeLanguageDetail.Optional(ar, "name", ref name);
        Name = name;
        CodeToken token = Token;
        CodeLanguageDetail.TokenField(ar, "token", ref token);
        Token = token;
        string escape = Escape;
        CodeLanguageDetail.Optional(ar, "escape", ref escape);
        Escape = escape;
        bool endsAtLineEnd = EndsAtLineEnd;
        CodeLanguageDetail.Optional(ar, "endsAtLineEnd", ref endsAtLineEnd);
        EndsAtLineEnd = endsAtLineEnd;
        CodeLanguageDetail.Optional(ar, "rules", Rules);
        ar.EndObject();
    }
}

/// Words a language names, of one token: its keywords, its types, its constants (`List` the words,
/// space-separated). A class: it owns its list; Set copies another.
public sealed class CodeWords : ISerializable
{
    public CodeWords()
    {
    }

    public CodeWords(CodeToken token, string list)
    {
        Token = token;
        List = list;
    }

    public CodeToken Token { get; set; } = CodeToken.Keyword;

    public string List { get; set; } = string.Empty;

    /// Makes this a copy of `other`.
    public void Set(CodeWords other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Token = other.Token;
        List = other.List;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        CodeToken token = Token;
        CodeLanguageDetail.TokenField(ar, "token", ref token);
        Token = token;
        string list = List;
        CodeLanguageDetail.Optional(ar, "list", ref list);
        List = list;
        ar.EndObject();
    }
}

/// A pair the editor knows: a bracket it matches, or what typing one side puts the other for. A
/// class: it owns its texts; Set copies another.
public sealed class CodePair : ISerializable
{
    public CodePair()
    {
    }

    public CodePair(string open, string close)
    {
        Open = open;
        Close = close;
    }

    public string Open { get; set; } = string.Empty;

    public string Close { get; set; } = string.Empty;

    /// Makes this a copy of `other`.
    public void Set(CodePair other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Open = other.Open;
        Close = other.Close;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        string open = Open;
        CodeLanguageDetail.Optional(ar, "open", ref open);
        Open = open;
        string close = Close;
        CodeLanguageDetail.Optional(ar, "close", ref close);
        Close = close;
        ar.EndObject();
    }
}

/// Where a line's tokenizing stands: the contexts entered (the first context below them all) and
/// an open long bracket's level.
public struct CodeLexState : IEquatable<CodeLexState>
{
    public const byte Depths = 7;

    public byte Depth;
    public byte Level;

    // An inline array, where the Beef wrote `uint8[cDepth]`: a fixed buffer inside the struct,
    // copied with it, which is what the Beef's array field was.
    private Stack7 m_stack;

    public byte Top => (Depth > 0) ? m_stack[Depth - 1] : (byte)0;

    public byte this[int index]
    {
        get => m_stack[index];
        set => m_stack[index] = value;
    }

    public static bool operator ==(CodeLexState a, CodeLexState o)
    {
        if ((a.Depth != o.Depth) || (a.Level != o.Level))
        {
            return false;
        }

        for (int i = 0; i < a.Depth; i++)
        {
            if (a.m_stack[i] != o.m_stack[i])
            {
                return false;
            }
        }

        return true;
    }

    public static bool operator !=(CodeLexState a, CodeLexState o) => !(a == o);

    public bool Equals(CodeLexState other) => this == other;

    public override bool Equals(object? obj) => (obj is CodeLexState other) && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(Depth);
        hash.Add(Level);
        for (int i = 0; i < Depth; i++)
        {
            hash.Add(m_stack[i]);
        }

        return hash.ToHashCode();
    }

    [System.Runtime.CompilerServices.InlineArray(Depths)]
    private struct Stack7
    {
        private byte m_first;
    }
}

/// A run of a line's code units and its token.
public struct CodeSpan : IEquatable<CodeSpan>
{
    public uint Start;
    public uint End;
    public CodeToken Token;

    public CodeSpan(uint start, uint end, CodeToken token)
    {
        Start = start;
        End = end;
        Token = token;
    }

    public static bool operator ==(CodeSpan a, CodeSpan o) => a.Equals(o);

    public static bool operator !=(CodeSpan a, CodeSpan o) => !a.Equals(o);

    public bool Equals(CodeSpan other) =>
        (Start == other.Start) && (End == other.End) && (Token == other.Token);

    public override bool Equals(object? obj) => (obj is CodeSpan other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Start, End, Token);
}
