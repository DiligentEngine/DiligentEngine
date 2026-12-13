using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;

namespace Dialogue;

/// What an argument of a form takes.
public enum DialogueArgumentKind : byte
{
    /// Any words.
    Text,

    /// One word.
    Word,

    /// A number.
    Number,

    /// One of the form's `Choices`.
    OneOf,

    /// A level entity, by name (any words).
    Entity,

    /// A cast id (one word).
    Speaker,

    /// A flag (one word).
    Flag,

    /// A dialogue asset of `AssetType`, by its name in the project's dialogue assets (one word).
    Asset,

    /// One of the named list `ListName` (any words).
    List,
}

/// One part of a form: a literal word or an argument, either in an optional group (a run of parts
/// with the same `Group`, 0 for none).
public sealed class DialogueFormPart
{
    public bool Literal;

    /// A literal's.
    public string Word = string.Empty;

    /// An argument's.
    public string Name = string.Empty;

    public DialogueArgumentKind Kind = DialogueArgumentKind.Text;

    /// Asset.
    public string AssetType = string.Empty;

    /// List: the named list's name.
    public string ListName = string.Empty;

    public bool HasDefault;
    public string DefaultValue = string.Empty;
    public uint Group;

    /// OneOf.
    public List<string> Choices { get; } = [];
}

/// How a command waits.
public enum DialogueCommandWait : byte
{
    /// Goes on at once, unless written `and wait` where the form allows it.
    Never,

    /// `waits`: holds until the game says it is done.
    Always,

    /// `leaves`: ends the conversation with its place saved, to be resumed.
    Leaves,
}

/// A declared command's form, parsed.
public sealed class DialogueCommandForm
{
    /// As written.
    public string Text = string.Empty;

    /// Its leading literal words ("give coins").
    public string Name = string.Empty;

    public DialogueCommandWait Wait = DialogueCommandWait.Never;

    /// The optional group that is `[and wait]`; 0 when the form has none.
    public uint WaitGroup;

    public uint GroupCount;

    public List<DialogueFormPart> Parts { get; } = [];

    /// Back to an empty form, for a parse into one already used.
    public void Clear()
    {
        Text = string.Empty;
        Name = string.Empty;
        Parts.Clear();
        Wait = DialogueCommandWait.Never;
        WaitGroup = 0;
        GroupCount = 0;
    }
}

/// One problem the parser or the cook found, at its line of the source (1 for the first).
public sealed class DialogueProblem
{
    public uint Line;
    public bool Warning;
    public string Message;

    public DialogueProblem(uint line, string message, bool warning = false)
    {
        Line = line;
        Message = message;
        Warning = warning;
    }
}

/// A dialogue file, parsed.
public sealed class DialogueParse
{
    public List<DialogueConversation> Conversations { get; } = [];

    public List<DialogueLineText> Lines { get; } = [];

    /// By line.
    public List<DialogueProblem> Problems { get; } = [];

    /// Sorts the problems by line, keeping the order of those on one line.
    ///
    /// THE INSERTION SORT IS THE PORT'S TOO, not List.Sort: a sort that is not stable would shuffle
    /// the problems of one line, and the order they were found in is the order they are read in.
    public void SortProblems()
    {
        for (int i = 1; i < Problems.Count; i++)
        {
            for (int j = i; (j > 0) && (Problems[j - 1].Line > Problems[j].Line); j--)
            {
                (Problems[j], Problems[j - 1]) = (Problems[j - 1], Problems[j]);
            }
        }
    }

    /// No errors (warnings may remain).
    public bool Ok
    {
        get
        {
            foreach (DialogueProblem problem in Problems)
            {
                if (!problem.Warning)
                {
                    return false;
                }
            }

            return true;
        }
    }
}

/// The dialogue format's parser and the command forms' notation.
public static class DialogueFormat
{
    private static readonly string[] BuiltInStatements =
    [
        "conversation", "choice", "end", "if", "else", "set", "clear", "wait", "play", "sound",
        "fade", "sequence", "jump",
    ];

    /// The built-in statements that take arguments, as forms. Built on first use.
    private static List<DialogueCommandForm>? s_builtIns;

    /// The words a statement starts with that the format keeps for itself.
    public static bool IsBuiltInStatement(string word)
    {
        foreach (string builtIn in BuiltInStatements)
        {
            if (builtIn == word)
            {
                return true;
            }
        }

        return false;
    }

    /// Parses a command's form into `outForm`. False, with `error` saying why, for a form that is
    /// not one: an unclosed bracket, a nested group, an unknown kind, a name that starts with a
    /// statement the format has already.
    public static bool ParseCommandForm(string text, DialogueCommandForm outForm, out string error) =>
        ParseForm(text, outForm, out error, false);

    /// Parses a dialogue file's text into `outParse`, matching what is not a built-in statement
    /// against `commands`. Its problems are sorted by line, keeping the order of those on one line.
    public static void ParseDialogue(string text, IReadOnlyList<DialogueCommandForm> commands,
        DialogueParse outParse)
    {
        ArgumentNullException.ThrowIfNull(outParse);

        Parser parser = new Parser(text, commands, outParse);
        parser.Run();
        outParse.SortProblems();
    }

    // ---- characters and words ----------------------------------------------------------------

    private static bool IsWordChar(char c) =>
        ((c >= 'a') && (c <= 'z')) || ((c >= 'A') && (c <= 'Z')) || ((c >= '0') && (c <= '9'))
            || (c == '_');

    private static bool IsWord(string text)
    {
        if (text.Length == 0)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!IsWordChar(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSpace(char c) => (c == ' ') || (c == '\t') || (c == '\r');

    private static string Trim(string text)
    {
        int start = 0;
        int end = text.Length;
        while ((start < end) && (IsSpace(text[start]) || (text[start] == '\n')))
        {
            start++;
        }

        while ((end > start) && (IsSpace(text[end - 1]) || (text[end - 1] == '\n')))
        {
            end--;
        }

        return text.Substring(start, end - start);
    }

    /// A base-10 number: none unless the whole trimmed text is one.
    private static bool ParseNumber(string text, out float number)
    {
        number = 0.0f;
        string trimmed = Trim(text);
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture,
            out double value))
        {
            number = (float)value;
            return true;
        }

        return false;
    }

    // ---- the forms' notation -------------------------------------------------------------------

    /// A form's tokens: `[`, `]`, an argument `&lt;...&gt;` whole, and words.
    private static void FormTokens(string text, List<string> tokens)
    {
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (IsSpace(c))
            {
                i++;
            }
            else if ((c == '[') || (c == ']'))
            {
                tokens.Add(text.Substring(i, 1));
                i++;
            }
            else if (c == '<')
            {
                int close = text.IndexOf('>', i);
                int end = (close < 0) ? text.Length : close + 1;
                tokens.Add(text[i..end]);
                i = end;
            }
            else
            {
                int end = i;
                while ((end < text.Length) && !IsSpace(text[end]) && (text[end] != '[')
                    && (text[end] != ']') && (text[end] != '<'))
                {
                    end++;
                }

                tokens.Add(text[i..end]);
                i = end;
            }
        }
    }

    /// Between the parentheses of `asset(...)` or `list(...)`; empty when `text` is not
    /// `prefix(...)`.
    private static string Parenthesized(string text, string prefix)
    {
        if (!text.StartsWith(prefix, StringComparison.Ordinal)
            || !text.EndsWith(')') || (text.Length < prefix.Length + 2))
        {
            return string.Empty;
        }

        return text.Substring(prefix.Length + 1, text.Length - prefix.Length - 2);
    }

    private static bool ParseArgument(string token, DialogueFormPart part, out string error)
    {
        error = string.Empty;
        if (!token.EndsWith('>'))
        {
            error = string.Create(CultureInfo.InvariantCulture, $"`{token}` is not closed by `>`");
            return false;
        }

        string inner = token.Substring(1, token.Length - 2);
        int colon = inner.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"`{token}`: an argument is `<name:kind>`");
            return false;
        }

        string name = inner[..colon];
        if (!IsWord(name))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"`{token}`: an argument's name is one word");
            return false;
        }

        part.Literal = false;
        part.Name = name;
        string kind = inner[(colon + 1)..];
        int equals = kind.IndexOf('=', StringComparison.Ordinal);
        if (equals >= 0)
        {
            part.HasDefault = true;
            part.DefaultValue = kind[(equals + 1)..];
            kind = kind[..equals];
        }

        string assetType = Parenthesized(kind, "asset");
        string listName = Parenthesized(kind, "list");
        if (kind == "text")
        {
            part.Kind = DialogueArgumentKind.Text;
        }
        else if (kind == "word")
        {
            part.Kind = DialogueArgumentKind.Word;
        }
        else if (kind == "number")
        {
            part.Kind = DialogueArgumentKind.Number;
        }
        else if (kind == "entity")
        {
            part.Kind = DialogueArgumentKind.Entity;
        }
        else if (kind == "speaker")
        {
            part.Kind = DialogueArgumentKind.Speaker;
        }
        else if (kind == "flag")
        {
            part.Kind = DialogueArgumentKind.Flag;
        }
        else if (assetType.Length != 0)
        {
            part.Kind = DialogueArgumentKind.Asset;
            part.AssetType = assetType;
        }
        else if (listName.Length != 0)
        {
            part.Kind = DialogueArgumentKind.List;
            part.ListName = listName;
        }
        else if (kind.Contains('|', StringComparison.Ordinal))
        {
            part.Kind = DialogueArgumentKind.OneOf;
            int start = 0;
            while (start <= kind.Length)
            {
                int bar = kind.IndexOf('|', start);
                if (bar < 0)
                {
                    bar = kind.Length;
                }

                string choice = kind[start..bar];
                if (!IsWord(choice))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"`{token}`: each choice is one word");
                    return false;
                }

                part.Choices.Add(choice);
                start = bar + 1;
            }
        }
        else
        {
            const string Kinds =
                "text, word, number, a|b, entity, speaker, flag, asset(Type), list(name)";
            error = string.Create(CultureInfo.InvariantCulture,
                $"`{token}`: no kind `{kind}` ({Kinds})");
            return false;
        }

        if (part.HasDefault && (part.Kind == DialogueArgumentKind.Number)
            && !ParseNumber(part.DefaultValue, out _))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"`{token}`: the default is not a number");
            return false;
        }

        return true;
    }

    /// A form, built in or declared; a declared one may not take a built-in statement's name.
    private static bool ParseForm(string text, DialogueCommandForm outForm, out string error,
        bool builtIn)
    {
        ArgumentNullException.ThrowIfNull(outForm);

        error = string.Empty;
        outForm.Clear();
        outForm.Text = Trim(text);
        List<string> tokens = [];
        FormTokens(text, tokens);
        if (tokens.Count == 0)
        {
            error = "a form is empty";
            return false;
        }

        if ((tokens.Count > 1) && ((tokens[^1] == "waits") || (tokens[^1] == "leaves")))
        {
            outForm.Wait = (tokens[^1] == "waits")
                ? DialogueCommandWait.Always
                : DialogueCommandWait.Leaves;
            tokens.RemoveAt(tokens.Count - 1);
        }

        uint group = 0;
        foreach (string token in tokens)
        {
            if (token == "[")
            {
                if (group != 0)
                {
                    error = "an optional part holds no other";
                    return false;
                }

                group = ++outForm.GroupCount;
            }
            else if (token == "]")
            {
                if (group == 0)
                {
                    error = "a `]` closes nothing";
                    return false;
                }

                if ((outForm.Parts.Count == 0) || (outForm.Parts[^1].Group != group))
                {
                    error = "an optional part is empty";
                    return false;
                }

                group = 0;
            }
            else if (token.StartsWith('<'))
            {
                DialogueFormPart part = new DialogueFormPart();
                if (!ParseArgument(token, part, out error))
                {
                    return false;
                }

                part.Group = group;
                if (part.HasDefault && (group == 0))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"`{token}`: only an optional part's argument has a default");
                    return false;
                }

                foreach (DialogueFormPart other in outForm.Parts)
                {
                    if (!other.Literal && (other.Name == part.Name))
                    {
                        error = string.Create(CultureInfo.InvariantCulture,
                            $"two arguments are named `{part.Name}`");
                        return false;
                    }
                }

                outForm.Parts.Add(part);
            }
            else
            {
                outForm.Parts.Add(new DialogueFormPart
                {
                    Literal = true,
                    Word = token,
                    Group = group,
                });
            }
        }

        if (group != 0)
        {
            error = "a `[` is not closed";
            return false;
        }

        StringBuilder name = new StringBuilder();
        foreach (DialogueFormPart part in outForm.Parts)
        {
            if (!part.Literal || (part.Group != 0))
            {
                break;
            }

            if (name.Length != 0)
            {
                _ = name.Append(' ');
            }

            _ = name.Append(part.Word);
        }

        outForm.Name = name.ToString();
        if (outForm.Name.Length == 0)
        {
            error = "a form starts with its name, a word";
            return false;
        }

        string first = outForm.Parts[0].Word;
        if (!builtIn && (IsBuiltInStatement(first) || first.StartsWith('@') || first.StartsWith('>')
            || first.StartsWith('#')))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"`{first}` starts a statement of the format's own");
            return false;
        }

        for (uint g = 1; g <= outForm.GroupCount; g++)
        {
            DialogueFormPart? firstInGroup = null;
            DialogueFormPart? secondInGroup = null;
            int inGroup = 0;
            foreach (DialogueFormPart part in outForm.Parts)
            {
                if (part.Group != g)
                {
                    continue;
                }

                if (inGroup == 0)
                {
                    firstInGroup = part;
                }
                else if (inGroup == 1)
                {
                    secondInGroup = part;
                }

                inGroup++;
            }

            if ((inGroup == 2) && firstInGroup!.Literal && secondInGroup!.Literal
                && (firstInGroup.Word == "and") && (secondInGroup.Word == "wait"))
            {
                outForm.WaitGroup = g;
            }
        }

        if ((outForm.WaitGroup != 0) && (outForm.Wait != DialogueCommandWait.Never))
        {
            error = "a command that always waits or leaves takes no `[and wait]`";
            return false;
        }

        return true;
    }

    // ---- matching a statement to a form --------------------------------------------------------

    /// A statement's word; a "quoted name" is one word, without its quotes.
    private readonly struct Word
    {
        public Word(string text, bool quoted)
        {
            Text = text;
            Quoted = quoted;
        }

        public string Text { get; }

        public bool Quoted { get; }
    }

    /// A statement's words. False for an unclosed quote.
    private static bool StatementWords(string text, List<Word> outWords)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (IsSpace(text[i]))
            {
                i++;
                continue;
            }

            if (text[i] == '"')
            {
                int close = text.IndexOf('"', i + 1);
                if (close < 0)
                {
                    return false;
                }

                outWords.Add(new Word(text.Substring(i + 1, close - i - 1), true));
                i = close + 1;
                continue;
            }

            int end = i;
            while ((end < text.Length) && !IsSpace(text[end]))
            {
                end++;
            }

            outWords.Add(new Word(text[i..end], false));
            i = end;
        }

        return true;
    }

    private static bool SingleWord(DialogueArgumentKind kind) =>
        (kind == DialogueArgumentKind.Word) || (kind == DialogueArgumentKind.Number)
            || (kind == DialogueArgumentKind.OneOf) || (kind == DialogueArgumentKind.Speaker)
            || (kind == DialogueArgumentKind.Flag) || (kind == DialogueArgumentKind.Asset);

    /// What a match has taken: per argument part, in order, its text, number and whether it was
    /// written; per optional group (index = group), whether it was taken.
    private sealed class MatchState
    {
        public List<string> Texts { get; } = [];

        public List<float> Numbers { get; } = [];

        public List<bool> Present { get; } = [];

        public List<bool> Taken { get; } = [];
    }

    /// Matches a statement's words against a form: an argument takes the fewest words that let the
    /// rest match, so it runs to the next literal word; an optional part is taken when it can be.
    /// Every step that fails leaves the state as it found it, so a failed branch undoes only what it
    /// wrote.
    private sealed class FormMatcher
    {
        private readonly DialogueCommandForm m_form;
        private readonly List<Word> m_words;

        /// Per part: its argument's index, -1 for a literal.
        private readonly List<int> m_slot = [];

        private readonly int m_argumentCount;

        public FormMatcher(DialogueCommandForm form, List<Word> words)
        {
            m_form = form;
            m_words = words;
            foreach (DialogueFormPart part in form.Parts)
            {
                m_slot.Add(part.Literal ? -1 : m_argumentCount++);
            }
        }

        public bool Run(MatchState state)
        {
            state.Texts.Clear();
            state.Numbers.Clear();
            state.Present.Clear();
            state.Taken.Clear();
            for (int i = 0; i < m_argumentCount; i++)
            {
                state.Texts.Add(string.Empty);
                state.Numbers.Add(0.0f);
                state.Present.Add(false);
            }

            for (uint g = 0; g <= m_form.GroupCount; g++)
            {
                state.Taken.Add(false);
            }

            // The first word, the name's first, matched already.
            return MatchFrom(1, 1, state);
        }

        private bool MatchFrom(int part, int at, MatchState state)
        {
            List<DialogueFormPart> parts = m_form.Parts;
            if (part == parts.Count)
            {
                return at == m_words.Count;
            }

            DialogueFormPart here = parts[part];
            if ((here.Group != 0) && (parts[part - 1].Group != here.Group))
            {
                state.Taken[(int)here.Group] = true;
                if (MatchPart(part, at, state))
                {
                    return true;
                }

                state.Taken[(int)here.Group] = false;
                int after = part;
                while ((after < parts.Count) && (parts[after].Group == here.Group))
                {
                    after++;
                }

                return MatchFrom(after, at, state);
            }

            return MatchPart(part, at, state);
        }

        private bool MatchPart(int part, int at, MatchState state)
        {
            DialogueFormPart here = m_form.Parts[part];
            if (at >= m_words.Count)
            {
                return false;
            }

            if (here.Literal)
            {
                return !m_words[at].Quoted && (m_words[at].Text == here.Word)
                    && MatchFrom(part + 1, at + 1, state);
            }

            int most = 1;
            if (!SingleWord(here.Kind) && !m_words[at].Quoted)
            {
                while ((at + most < m_words.Count) && !m_words[at + most].Quoted)
                {
                    most++;
                }
            }

            int slot = m_slot[part];
            StringBuilder text = new StringBuilder();
            for (int count = 1; count <= most; count++)
            {
                _ = text.Clear();
                for (int w = at; w < at + count; w++)
                {
                    if (w > at)
                    {
                        _ = text.Append(' ');
                    }

                    _ = text.Append(m_words[w].Text);
                }

                string taken = text.ToString();
                float number = 0.0f;
                if (!Accepts(here, taken, ref number))
                {
                    continue;
                }

                state.Texts[slot] = taken;
                state.Numbers[slot] = number;
                state.Present[slot] = true;
                if (MatchFrom(part + 1, at + count, state))
                {
                    return true;
                }

                state.Texts[slot] = string.Empty;
                state.Numbers[slot] = 0.0f;
                state.Present[slot] = false;
            }

            return false;
        }

        private static bool Accepts(DialogueFormPart part, string text, ref float number)
        {
            switch (part.Kind)
            {
                case DialogueArgumentKind.Number:
                    return ParseNumber(text, out number);

                case DialogueArgumentKind.OneOf:
                    foreach (string choice in part.Choices)
                    {
                        if (choice == text)
                        {
                            return true;
                        }
                    }

                    return false;

                case DialogueArgumentKind.Speaker:
                case DialogueArgumentKind.Flag:
                case DialogueArgumentKind.Asset:
                    return IsWord(text);

                default:
                    return true;
            }
        }
    }

    /// A matched statement's arguments into `outArguments`: the defaults of what was left out, and
    /// one present-or-not argument per optional part of literal words alone (`[running]`), named by
    /// its words.
    private static void Arguments(DialogueCommandForm form, MatchState state,
        List<DialogueArgument> outArguments)
    {
        int slot = 0;
        foreach (DialogueFormPart part in form.Parts)
        {
            if (part.Literal)
            {
                continue;
            }

            DialogueArgument argument = new DialogueArgument
            {
                Name = part.Name,
                Text = state.Texts[slot],
                Number = state.Numbers[slot],
                Present = state.Present[slot],
            };

            slot++;
            if (!argument.Present && part.HasDefault)
            {
                argument.Text = part.DefaultValue;
                _ = ParseNumber(part.DefaultValue, out argument.Number);
            }

            outArguments.Add(argument);
        }

        for (uint g = 1; g <= form.GroupCount; g++)
        {
            if (g == form.WaitGroup)
            {
                continue;
            }

            bool literalsOnly = true;
            StringBuilder name = new StringBuilder();
            foreach (DialogueFormPart part in form.Parts)
            {
                if (part.Group != g)
                {
                    continue;
                }

                literalsOnly = literalsOnly && part.Literal;
                if (name.Length != 0)
                {
                    _ = name.Append(' ');
                }

                _ = name.Append(part.Word);
            }

            if (literalsOnly)
            {
                outArguments.Add(new DialogueArgument
                {
                    Name = name.ToString(),
                    Present = state.Taken[(int)g],
                });
            }
        }
    }

    private static DialogueArgument? FindArgument(List<DialogueArgument> arguments, string name)
    {
        foreach (DialogueArgument argument in arguments)
        {
            if (argument.Name == name)
            {
                return argument;
            }
        }

        return null;
    }

    /// `#RRGGBB` or `#RRGGBBAA`.
    private static bool ParseColor(string text, out Float4 color)
    {
        color = new Float4(0.0f, 0.0f, 0.0f, 1.0f);
        if (!text.StartsWith('#') || ((text.Length != 7) && (text.Length != 9)))
        {
            return false;
        }

        float[] channels = [0.0f, 0.0f, 0.0f, 1.0f];
        for (int c = 0; c < (text.Length - 1) / 2; c++)
        {
            uint value = 0;
            for (int d = 0; d < 2; d++)
            {
                char h = text[1 + (c * 2) + d];
                uint digit;
                if ((h >= '0') && (h <= '9'))
                {
                    digit = (uint)(h - '0');
                }
                else if ((h >= 'a') && (h <= 'f'))
                {
                    digit = (uint)(h - 'a') + 10;
                }
                else if ((h >= 'A') && (h <= 'F'))
                {
                    digit = (uint)(h - 'A') + 10;
                }
                else
                {
                    return false;
                }

                value = (value * 16) + digit;
            }

            channels[c] = value / 255.0f;
        }

        color = new Float4(channels[0], channels[1], channels[2], channels[3]);
        return true;
    }

    private static DialogueCommandForm? BuiltInForm(string word)
    {
        if (s_builtIns == null)
        {
            List<DialogueCommandForm> built = [];
            string[] texts =
            [
                "wait <seconds:number>",
                "set <flag:flag>",
                "clear <flag:flag>",
                "play <speaker:speaker> <clip:text> [and wait]",
                "sound <sound:asset(Sound)> [at <speaker:speaker>]",
                "fade <direction:in|out> [for <seconds:number>] [<color:word>]",
                "sequence <sequence:asset(Sequence)> [and wait]",
                "jump <conversation:word> [in <dialogue:word>]",
            ];

            foreach (string text in texts)
            {
                DialogueCommandForm form = new DialogueCommandForm();
                _ = ParseForm(text, form, out _, true);
                built.Add(form);
            }

            s_builtIns = built;
        }

        foreach (DialogueCommandForm form in s_builtIns)
        {
            if (form.Name == word)
            {
                return form;
            }
        }

        return null;
    }

    // ---- the structure -------------------------------------------------------------------------

    private readonly struct SourceLine
    {
        public SourceLine(uint number, string text)
        {
            Number = number;
            Text = text;
        }

        public uint Number { get; }

        /// Trimmed.
        public string Text { get; }
    }

    private static string FirstWord(string text)
    {
        int end = 0;
        while ((end < text.Length) && !IsSpace(text[end]))
        {
            end++;
        }

        return text[..end];
    }

    /// A line's or an answer's text and its explicit `#line:&lt;id&gt;`, when it ends with one.
    private static void SplitLineId(string text, out string body, out string id)
    {
        body = text;
        id = string.Empty;
        const string Tag = "#line:";
        int at = -1;
        int from = 0;
        while (true)
        {
            int found = text.IndexOf(Tag, from, StringComparison.Ordinal);
            if (found < 0)
            {
                break;
            }

            at = found;
            from = found + 1;
        }

        if (at < 0)
        {
            return;
        }

        string candidate = text[(at + Tag.Length)..];
        if (candidate.Length == 0)
        {
            return;
        }

        foreach (char c in candidate)
        {
            if (!IsWordChar(c) && (c != '.'))
            {
                // Not an id at the very end: text.
                return;
            }
        }

        id = candidate;
        body = Trim(text[..at]);
    }

    private sealed class Parser
    {
        private readonly IReadOnlyList<DialogueCommandForm> m_commands;

        /// The caller's.
        private readonly DialogueParse m_out;

        private readonly List<SourceLine> m_lines = [];
        private int m_at;

        /// The one being read; the parse takes it when the conversation ends.
        private DialogueConversation? m_conversation;

        /// The lines and answers of the conversation so far.
        private uint m_ordinal;

        public Parser(string text, IReadOnlyList<DialogueCommandForm> commands,
            DialogueParse outParse)
        {
            m_commands = commands;
            m_out = outParse;
            uint number = 0;
            int start = 0;
            while (start <= text.Length)
            {
                int end = text.IndexOf('\n', start);
                if (end < 0)
                {
                    end = text.Length;
                }

                number++;
                string line = Trim(text[start..end]);
                if ((line.Length != 0) && !line.StartsWith('#'))
                {
                    m_lines.Add(new SourceLine(number, line));
                }

                start = end + 1;
            }
        }

        public void Run()
        {
            bool strayTold = false;
            while (m_at < m_lines.Count)
            {
                SourceLine line = m_lines[m_at];
                if (FirstWord(line.Text) != "conversation")
                {
                    if (!strayTold)
                    {
                        Problem(line.Number, "a statement before any `conversation <id>`");
                        strayTold = true;
                    }

                    m_at++;
                    continue;
                }

                strayTold = false;
                Conversation(line);
            }
        }

        /// Appends `body`'s steps to `steps`, their jumps moved to where they now start; `body` is
        /// left empty (its steps are `steps`' now).
        private static void Append(List<DialogueStep> steps, List<DialogueStep> body)
        {
            int offset = steps.Count;
            foreach (DialogueStep step in body)
            {
                if (step.Next >= 0)
                {
                    step.Next += offset;
                }

                steps.Add(step);
            }

            body.Clear();
        }

        private void Problem(uint line, string message, bool warning = false) =>
            m_out.Problems.Add(new DialogueProblem(line, message, warning));

        private void Conversation(SourceLine header)
        {
            m_at++;
            List<Word> words = [];
            _ = StatementWords(header.Text, words);
            DialogueConversation conversation = new DialogueConversation();
            if (((words.Count != 2) && (words.Count != 4)) || !IsWord(words[1].Text)
                || ((words.Count == 4) && ((words[2].Text != "in") || !IsWord(words[3].Text))))
            {
                Problem(header.Number, "a conversation is `conversation <id> [in <level>]`, the "
                    + "level a dialogue asset's name");
            }
            else
            {
                conversation.Id = words[1].Text;
                if (words.Count == 4)
                {
                    conversation.Level = words[3].Text;
                }

                foreach (DialogueConversation other in m_out.Conversations)
                {
                    if (other.Id == conversation.Id)
                    {
                        Problem(header.Number, string.Create(CultureInfo.InvariantCulture,
                            $"a second conversation `{conversation.Id}`"));
                    }
                }
            }

            m_conversation = conversation;
            m_ordinal = 0;
            _ = Block(conversation.Steps, false, false, false);
            conversation.Steps.Add(new DialogueStep(DialogueStepKind.End)
            {
                SourceLine = header.Number,
            });

            m_conversation = null;
            m_out.Conversations.Add(conversation);
        }

        /// Statements into `steps` until a word the caller waits for (`>`, `else`, `end`), the next
        /// conversation or the end. Returns the word it stopped at, empty for neither.
        private string Block(List<DialogueStep> steps, bool stopAtAnswer, bool stopAtElse,
            bool stopAtEnd)
        {
            while (m_at < m_lines.Count)
            {
                SourceLine line = m_lines[m_at];
                string first = FirstWord(line.Text);
                if (first == "conversation")
                {
                    return string.Empty;
                }

                if (line.Text.StartsWith('>'))
                {
                    if (stopAtAnswer)
                    {
                        return ">";
                    }

                    Problem(line.Number, "an answer `>` outside a choice");
                    m_at++;
                    continue;
                }

                if ((first == "else") || (first == "end"))
                {
                    if (line.Text != first)
                    {
                        Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                            $"`{first}` takes nothing after it"));
                    }

                    if (((first == "else") && stopAtElse) || ((first == "end") && stopAtEnd))
                    {
                        return (first == "else") ? "else" : "end";
                    }

                    Problem(line.Number, (first == "else")
                        ? "an `else` outside an `if`"
                        : "an `end` with nothing open");
                    m_at++;
                    continue;
                }

                Statement(line, steps);
            }

            return string.Empty;
        }

        private void Statement(SourceLine line, List<DialogueStep> steps)
        {
            if (line.Text.StartsWith('@'))
            {
                LineStatement(line, steps);
                m_at++;
                return;
            }

            string first = FirstWord(line.Text);
            if (first == "choice")
            {
                Choice(line, steps);
                return;
            }

            if (first == "if")
            {
                If(line, steps);
                return;
            }

            m_at++;
            List<Word> words = [];
            if (!StatementWords(line.Text, words))
            {
                Problem(line.Number, "a quote `\"` is not closed");
                return;
            }

            DialogueCommandForm? form = BuiltInForm(first);
            if (form != null)
            {
                BuiltIn(line, form, words, steps);
                return;
            }

            if ((first == "choice") || IsBuiltInStatement(first))
            {
                Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                    $"`{first}` takes nothing after it"));
                return;
            }

            Command(line, words, steps);
        }

        private string NextLineId(string explicitId, uint line)
        {
            m_ordinal++;
            string id = (explicitId.Length == 0)
                ? string.Create(CultureInfo.InvariantCulture, $"{m_conversation!.Id}.{m_ordinal}")
                : explicitId;

            foreach (DialogueLineText other in m_out.Lines)
            {
                if (other.Id == id)
                {
                    Problem(line, string.Create(CultureInfo.InvariantCulture,
                        $"a second line `#line:{id}`"));
                    break;
                }
            }

            return id;
        }

        private void LineStatement(SourceLine line, List<DialogueStep> steps)
        {
            string rest = Trim(line.Text[1..]);
            int colon = rest.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                Problem(line.Number, "a line is `@ <speaker> [mood]: <text>`");
                return;
            }

            List<Word> head = [];
            _ = StatementWords(rest[..colon], head);
            SplitLineId(Trim(rest[(colon + 1)..]), out string body, out string id);
            if ((head.Count == 0) || (head.Count > 2) || !IsWord(head[0].Text)
                || ((head.Count == 2) && !IsWord(head[1].Text)))
            {
                Problem(line.Number, "a line is `@ <speaker> [mood]: <text>`: a speaker and a mood "
                    + "are words");
                return;
            }

            if (body.Length == 0)
            {
                Problem(line.Number, "a line says nothing");
                return;
            }

            DialogueStep step = new DialogueStep(DialogueStepKind.Line)
            {
                Speaker = head[0].Text,
                SourceLine = line.Number,
            };

            if (head.Count == 2)
            {
                step.Mood = head[1].Text;
            }

            step.LineId = NextLineId(id, line.Number);
            m_out.Lines.Add(new DialogueLineText(step.LineId, body));
            steps.Add(step);
        }

        private void Choice(SourceLine line, List<DialogueStep> steps)
        {
            if (line.Text != "choice")
            {
                Problem(line.Number, "`choice` takes nothing after it");
            }

            m_at++;

            // Each answer's step, and its statements apart until they are laid out after the table.
            List<DialogueStep> answers = [];
            List<List<DialogueStep>> bodies = [];
            string stopped = string.Empty;
            while ((m_at < m_lines.Count) && m_lines[m_at].Text.StartsWith('>'))
            {
                SourceLine answerLine = m_lines[m_at];
                SplitLineId(Trim(answerLine.Text[1..]), out string body, out string id);
                DialogueStep answer = new DialogueStep(DialogueStepKind.Answer)
                {
                    SourceLine = answerLine.Number,
                };

                if (body.Length == 0)
                {
                    Problem(answerLine.Number, "an answer says nothing");
                }

                answer.LineId = NextLineId(id, answerLine.Number);
                m_out.Lines.Add(new DialogueLineText(answer.LineId, body));
                m_at++;
                List<DialogueStep> statements = [];
                answers.Add(answer);
                bodies.Add(statements);
                stopped = Block(statements, true, false, true);
                if (stopped != ">")
                {
                    break;
                }
            }

            if (answers.Count == 0)
            {
                Problem(line.Number, "a choice needs `> <answer>` lines");

                // Read on to its `end`, kept out of the conversation.
                List<DialogueStep> skipped = [];
                stopped = Block(skipped, false, false, true);
            }

            if (stopped == "end")
            {
                m_at++;
            }
            else
            {
                Problem(line.Number, "the choice opened here is not closed by `end`");
            }

            steps.Add(new DialogueStep(DialogueStepKind.Choice)
            {
                Count = (uint)answers.Count,
                SourceLine = line.Number,
            });

            int firstAnswer = steps.Count;
            steps.AddRange(answers);
            answers.Clear();
            List<int> skips = [];
            for (int a = 0; a < bodies.Count; a++)
            {
                steps[firstAnswer + a].Next = steps.Count;
                Append(steps, bodies[a]);
                skips.Add(steps.Count);
                steps.Add(new DialogueStep(DialogueStepKind.Skip)
                {
                    SourceLine = line.Number,
                });
            }

            foreach (int skip in skips)
            {
                steps[skip].Next = steps.Count;
            }
        }

        private void If(SourceLine line, List<DialogueStep> steps)
        {
            m_at++;
            List<Word> words = [];
            _ = StatementWords(line.Text, words);
            DialogueStep test = new DialogueStep(DialogueStepKind.If)
            {
                SourceLine = line.Number,
            };

            bool negate = (words.Count == 3) && (words[1].Text == "not");
            if (((words.Count != 2) && !negate) || !IsWord(words[^1].Text))
            {
                Problem(line.Number, "an if is `if [not] <flag>`");
            }

            test.Negate = negate;
            test.Flag = words[^1].Text;
            int at = steps.Count;
            steps.Add(test);
            string stopped = Block(steps, false, true, true);
            if (stopped == "else")
            {
                m_at++;
                int skipAt = steps.Count;
                steps.Add(new DialogueStep(DialogueStepKind.Skip)
                {
                    SourceLine = line.Number,
                });

                steps[at].Next = steps.Count;
                stopped = Block(steps, false, false, true);
                steps[skipAt].Next = steps.Count;
            }
            else
            {
                steps[at].Next = steps.Count;
            }

            if (stopped == "end")
            {
                m_at++;
            }
            else
            {
                Problem(line.Number, "the `if` opened here is not closed by `end`");
            }
        }

        private void BuiltIn(SourceLine line, DialogueCommandForm form, List<Word> words,
            List<DialogueStep> steps)
        {
            MatchState state = new MatchState();
            FormMatcher matcher = new FormMatcher(form, words);
            if (!matcher.Run(state))
            {
                Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                    $"`{form.Name}` is `{form.Text}`"));
                return;
            }

            List<DialogueArgument> arguments = [];
            Arguments(form, state, arguments);

            string Text(string name)
            {
                DialogueArgument? found = FindArgument(arguments, name);
                return (found != null) ? found.Text : string.Empty;
            }

            float Number(string name)
            {
                DialogueArgument? found = FindArgument(arguments, name);
                return (found != null) ? found.Number : 0.0f;
            }

            bool waits = (form.WaitGroup != 0) && state.Taken[(int)form.WaitGroup];
            DialogueStep step = new DialogueStep
            {
                SourceLine = line.Number,
            };

            string name = form.Name;
            if (name == "wait")
            {
                step.Kind = DialogueStepKind.Wait;
                step.Seconds = Number("seconds");
            }
            else if ((name == "set") || (name == "clear"))
            {
                step.Kind = (name == "set") ? DialogueStepKind.Set : DialogueStepKind.Clear;
                step.Flag = Text("flag");
            }
            else if (name == "play")
            {
                step.Kind = DialogueStepKind.Play;
                step.Speaker = Text("speaker");
                step.Name = Text("clip");
                step.Waits = waits;
            }
            else if (name == "sound")
            {
                step.Kind = DialogueStepKind.Sound;
                step.Name = Text("sound");
                step.Speaker = Text("speaker");
            }
            else if (name == "fade")
            {
                step.Kind = DialogueStepKind.Fade;
                step.FadeIn = Text("direction") == "in";
                DialogueArgument? seconds = FindArgument(arguments, "seconds");
                step.Seconds = ((seconds != null) && seconds.Present) ? seconds.Number : -1.0f;
                DialogueArgument? color = FindArgument(arguments, "color");
                if ((color != null) && color.Present)
                {
                    if (!ParseColor(color.Text, out Float4 parsed))
                    {
                        Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                            $"`{color.Text}`: a colour is `#RRGGBB` or `#RRGGBBAA`"));
                        return;
                    }

                    step.Color = parsed;
                    step.HasColor = true;
                }
            }
            else if (name == "sequence")
            {
                step.Kind = DialogueStepKind.Sequence;
                step.Name = Text("sequence");
                step.Waits = waits;
            }
            else if (name == "jump")
            {
                step.Kind = DialogueStepKind.Jump;
                step.Name = Text("conversation");
                step.File = Text("dialogue");
                if (!IsWord(step.Name))
                {
                    Problem(line.Number, "`jump` names a conversation by its id, a word");
                    return;
                }

                if ((step.File.Length != 0) && !IsWord(step.File))
                {
                    Problem(line.Number, "`jump ... in` names a dialogue file by its dialogue "
                        + "asset's name, a word");
                    return;
                }
            }

            steps.Add(step);
        }

        private void Command(SourceLine line, List<Word> words, List<DialogueStep> steps)
        {
            string first = words[0].Text;
            DialogueCommandForm? nearest = null;
            MatchState state = new MatchState();
            foreach (DialogueCommandForm form in m_commands)
            {
                if ((form.Parts.Count == 0) || (form.Parts[0].Word != first) || words[0].Quoted)
                {
                    continue;
                }

                nearest ??= form;
                FormMatcher matcher = new FormMatcher(form, words);
                if (!matcher.Run(state))
                {
                    continue;
                }

                DialogueStep step = new DialogueStep(DialogueStepKind.Command)
                {
                    SourceLine = line.Number,
                    Name = form.Name,
                };

                Arguments(form, state, step.Arguments);
                step.Waits = (form.Wait == DialogueCommandWait.Always)
                    || ((form.WaitGroup != 0) && state.Taken[(int)form.WaitGroup]);
                step.Leaves = form.Wait == DialogueCommandWait.Leaves;
                steps.Add(step);
                return;
            }

            if (nearest != null)
            {
                const string Quoting = "(a name holding one of its words is written in quotes)";
                Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                    $"no declared command reads this: the nearest is `{nearest.Text}` {Quoting}"));
            }
            else
            {
                Problem(line.Number, string.Create(CultureInfo.InvariantCulture,
                    $"`{first}` is no statement and no declared command"));
            }
        }
    }
}
