using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.Logging;
using static Diligent.Core.Hashing;

namespace Diligent.I18N;

/// A span pseudolocalization leaves as it is, by its opening and closing marks.
public sealed class UntouchedSpan
{
    public UntouchedSpan(string open, string close)
    {
        Open = open;
        Close = close;
    }

    public string Open { get; }

    public string Close { get; }
}

/// What pseudolocalization does to each text.
public sealed class PseudoOptions
{
    public bool Enabled;

    /// Letters accented ("Settings" to "Šéţţîñĝš"), still readable.
    public bool Accents = true;

    /// Padded with `~` by this share of its length (nought: not at all).
    public float Lengthen = 0.3f;

    /// Each text between [ and ], so a cut off end shows.
    public bool Brackets = true;

    /// Wrapped in a right to left embedding, to try such a layout.
    public bool RightToLeft;

    /// Each key beside its text ("menu.play: Play").
    public bool ShowKeys;

    /// Spans a consumer's markup needs untouched, each by its opening and closing marks ("[" and
    /// "]" for rich text tags, "{{" and "}}" for bindings); `{0}` placeholders always are.
    public List<UntouchedSpan> Untouched { get; } = [];

    public void CopyFrom(PseudoOptions other)
    {
        ArgumentNullException.ThrowIfNull(other);

        Enabled = other.Enabled;
        Accents = other.Accents;
        Lengthen = other.Lengthen;
        Brackets = other.Brackets;
        RightToLeft = other.RightToLeft;
        ShowKeys = other.ShowKeys;
        Untouched.Clear();
        foreach (UntouchedSpan span in other.Untouched)
        {
            Untouched.Add(new UntouchedSpan(span.Open, span.Close));
        }
    }
}

/// A key asked for and found in no table, and the language it was asked in.
public sealed class MissingKey
{
    public string Key = string.Empty;
    public string Language = string.Empty;
}

/// The resolver its owner holds.
///
/// It borrows string tables (the last added wins for a key, and for a locale's rule or
/// direction), holds the language and a fallback, and answers: a key's text through the chain (the
/// language, its parents, the fallback, its parents), a plural key's form for a count by the rule
/// of the language the text came from, positional formatting, and which way the language is
/// written. A miss returns the key itself, logged once and kept for a tool to write out.
/// Pseudolocalization transforms whatever it resolves. Owners hear of changes through a plain
/// callback list: no bus, so this stays a leaf.
public sealed class Localization
{
    /// Right to left embedding and pop directional formatting, written as escapes: both are
    /// invisible in an editor.
    private const char RightToLeftEmbedding = '‫';
    private const char PopDirectionalFormatting = '‬';

    /// Each ASCII letter's accented look-alike, empty for a letter with none in Latin-1 or Latin
    /// Extended-A: a font baked for European languages draws them all, and the point is to see a
    /// layout with readable text, not holes.
    private static readonly string[] LowerAccents =
    [
        "á", "", "ç", "ð", "é", "", "ĝ", "ĥ", "î", "ĵ", "ķ", "ļ", "", "ñ", "ö", "þ", "", "ŕ", "š",
        "ţ", "û", "", "ŵ", "", "ý", "ž",
    ];

    private static readonly string[] UpperAccents =
    [
        "Å", "", "Ç", "Ð", "É", "", "Ĝ", "Ĥ", "Î", "Ĵ", "Ķ", "Ļ", "", "Ñ", "Ö", "Þ", "", "Ŕ", "Š",
        "Ţ", "Û", "", "Ŵ", "", "Ý", "Ž",
    ];

    /// BORROWED, the last winning.
    private readonly List<StringTable> m_tables = [];

    private readonly List<MissingKey> m_missing = [];
    private readonly HashSet<ulong> m_missedHashes = [];

    /// Locales already logged as having no rule.
    private readonly HashSet<ulong> m_ruleless = [];

    private readonly PseudoOptions m_pseudo = new PseudoOptions();
    private readonly List<(uint Token, Action Call)> m_callbacks = [];

    private string m_language = "en";
    private string m_fallback = "en";
    private uint m_nextToken;

    public string Language => m_language;

    public string FallbackLanguage => m_fallback;

    public IReadOnlyList<MissingKey> MissingKeys => m_missing;

    public PseudoOptions Pseudolocalization => m_pseudo;

    // ---- Tables (borrowed) ---------------------------------------------------------------------

    /// Adds a table, over those added before (it wins for its keys and locales).
    public void AddTable(StringTable? table)
    {
        if (table == null)
        {
            return;
        }

        m_tables.Add(table);
        Changed();
    }

    public void RemoveTable(StringTable table)
    {
        if (m_tables.Remove(table))
        {
            Changed();
        }
    }

    // ---- The language --------------------------------------------------------------------------

    public void SetLanguage(string locale)
    {
        m_language = locale;
        Changed();
    }

    public void SetFallbackLanguage(string locale)
    {
        m_fallback = locale;
        Changed();
    }

    // ---- Texts ---------------------------------------------------------------------------------

    /// Whether some table has the key in the chain's languages.
    public bool Has(ReadOnlySpan<char> key) => Find(key).Text != null;

    /// The key's text in the chain (a plural key's `other` form), else the key itself, logged
    /// once.
    ///
    /// A `string`, where the Beef returned a view it had to keep a buffer alive for: a C# string
    /// is immutable and owned by whoever holds it, so the resolver's scratch buffer and the
    /// "valid until" contract both go.
    public string Text(ReadOnlySpan<char> key)
    {
        Found found = Find(key);
        if (found.Text == null)
        {
            return Missed(key);
        }

        return Shown(key, found.Text);
    }

    /// The plural key's form for count `n` in the chain, by the plural rule of the language its
    /// text came from; its `other` form when that category is missing; the key when no table has
    /// it. A plain key gives its text.
    public string Plural(ReadOnlySpan<char> key, long n)
    {
        Found found = Find(key);
        if (found.Text == null)
        {
            return Missed(key);
        }

        if (found.Table!.IsPlural(key))
        {
            PluralCategory category = PluralCategoryOf(found.Locale, n);
            string? form = found.Table.PluralForm(key, found.Locale, category);
            if (form != null)
            {
                return Shown(key, form);
            }
        }

        return Shown(key, found.Text);
    }

    /// The key's text with its placeholders `{0}`, `{1}` filled from the arguments, in any order
    /// the translation puts them; `{{` and `}}` are braces; a placeholder naming no argument
    /// prints as written.
    public string Format(ReadOnlySpan<char> key, params object?[] args) =>
        Fill(Text(key), args);

    /// Plural, then Format (`{0}` conventionally the count).
    public string FormatPlural(ReadOnlySpan<char> key, long n, params object?[] args) =>
        Fill(Plural(key, n), args);

    // ---- What the tables say about languages ---------------------------------------------------

    /// The plural category of `n` in the locale, by the last table's rule for it or its parents;
    /// Other for every count when no table gives one (logged once a locale).
    public PluralCategory PluralCategoryOf(ReadOnlySpan<char> locale, long n)
    {
        for (ReadOnlySpan<char> l = locale; !l.IsEmpty; l = LocaleId.Parent(l))
        {
            for (int t = m_tables.Count - 1; t >= 0; t--)
            {
                PluralRule? rule = m_tables[t].GetPluralRule(l);
                if (rule != null)
                {
                    return rule.CategoryOf(n);
                }
            }
        }

        if (m_ruleless.Add(HashText(locale)))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"I18N: no plural rule for '{locale}': every count shows the other form");
        }

        return PluralCategory.Other;
    }

    /// Whether the current language is written right to left (by the tables, through its parents;
    /// left to right when none says).
    public bool IsRightToLeft() => IsRightToLeft(m_language);

    public bool IsRightToLeft(ReadOnlySpan<char> locale)
    {
        for (ReadOnlySpan<char> l = locale; !l.IsEmpty; l = LocaleId.Parent(l))
        {
            for (int t = m_tables.Count - 1; t >= 0; t--)
            {
                TextDirection direction = m_tables[t].GetDirection(l);
                if (direction != TextDirection.Unset)
                {
                    return direction == TextDirection.RightToLeft;
                }
            }
        }

        return false;
    }

    // ---- Missing keys --------------------------------------------------------------------------

    public void ClearMissingKeys()
    {
        m_missing.Clear();
        m_missedHashes.Clear();
    }

    // ---- Pseudolocalization --------------------------------------------------------------------

    /// Copies the options in.
    public void SetPseudolocalization(PseudoOptions options)
    {
        m_pseudo.CopyFrom(options);
        Changed();
    }

    // ---- Changes -------------------------------------------------------------------------------

    /// Called when the language, the tables or pseudolocalization change. The token removes it.
    ///
    /// The Beef TOOK OWNERSHIP of the delegate, since a Beef delegate is allocated; a C# Action is
    /// collected with the list, so there is nothing to own.
    public uint OnChanged(Action callback)
    {
        m_callbacks.Add((++m_nextToken, callback));
        return m_nextToken;
    }

    public void RemoveOnChanged(uint token)
    {
        for (int i = 0; i < m_callbacks.Count; i++)
        {
            if (m_callbacks[i].Token == token)
            {
                m_callbacks.RemoveAt(i);
                return;
            }
        }
    }

    // ---- Formatting ----------------------------------------------------------------------------

    /// Positional placeholders filled.
    private static string Fill(ReadOnlySpan<char> text, object?[] args)
    {
        StringBuilder outText = new StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (((c == '{') || (c == '}')) && (i + 1 < text.Length) && (text[i + 1] == c))
            {
                // An escaped brace.
                outText.Append(c);
                i += 2;
                continue;
            }

            if (c == '{')
            {
                int end = i + 1;
                int index = 0;
                while ((end < text.Length) && (text[end] >= '0') && (text[end] <= '9'))
                {
                    index = (index * 10) + (text[end] - '0');
                    end++;
                }

                if ((end > i + 1) && (end < text.Length) && (text[end] == '}')
                    && (index < args.Length))
                {
                    AppendArgument(args[index], outText);
                    i = end + 1;
                    continue;
                }
            }

            // A placeholder naming no argument stays as written.
            outText.Append(c);
            i++;
        }

        return outText.ToString();
    }

    /// An argument as text: a bool as "true" or "false" (both languages spell their own
    /// capitalised), anything else as it prints, invariantly so a number reads the same whatever
    /// the host's culture.
    private static void AppendArgument(object? value, StringBuilder outText)
    {
        if (value == null)
        {
            return;
        }

        if (value is bool flag)
        {
            outText.Append(flag ? "true" : "false");
            return;
        }

        if (value is IFormattable formattable)
        {
            outText.Append(formattable.ToString(null, CultureInfo.InvariantCulture));
            return;
        }

        outText.Append(value.ToString());
    }

    private static string Accented(char c)
    {
        if ((c >= 'a') && (c <= 'z'))
        {
            return LowerAccents[c - 'a'];
        }

        if ((c >= 'A') && (c <= 'Z'))
        {
            return UpperAccents[c - 'A'];
        }

        return string.Empty;
    }

    // ---- The chain -----------------------------------------------------------------------------

    /// The first text along the chain: the language and its parents, then the fallback and its
    /// parents; at each, the last table first.
    private Found Find(ReadOnlySpan<char> key)
    {
        foreach (string start in (ReadOnlySpan<string>)[m_language, m_fallback])
        {
            for (ReadOnlySpan<char> l = start; !l.IsEmpty; l = LocaleId.Parent(l))
            {
                for (int t = m_tables.Count - 1; t >= 0; t--)
                {
                    string? text = m_tables[t].Text(key, l);
                    if (text != null)
                    {
                        return new Found
                        {
                            Text = text,
                            Table = m_tables[t],
                            Locale = l.ToString(),
                        };
                    }
                }
            }
        }

        return default;
    }

    private string Missed(ReadOnlySpan<char> key)
    {
        if (m_missedHashes.Add(HashText(key)))
        {
            MissingKey missing = new MissingKey
            {
                Key = key.ToString(),
                Language = m_language,
            };

            m_missing.Add(missing);
            GlobalLogger.Log(LogLevel.Warning,
                $"I18N: no text for '{key}' in '{m_language}'");
        }

        return Shown(key, key.ToString());
    }

    /// The text as shown: itself, or pseudolocalized.
    private string Shown(ReadOnlySpan<char> key, string text)
    {
        if (!m_pseudo.Enabled)
        {
            return text;
        }

        return Pseudolocalize(key, text);
    }

    private string Pseudolocalize(ReadOnlySpan<char> key, ReadOnlySpan<char> text)
    {
        StringBuilder outText = new StringBuilder(text.Length * 2);
        if (m_pseudo.RightToLeft)
        {
            outText.Append(RightToLeftEmbedding);
        }

        if (m_pseudo.Brackets)
        {
            outText.Append('[');
        }

        if (m_pseudo.ShowKeys)
        {
            outText.Append(key);
            outText.Append(": ");
        }

        int letters = 0;
        int i = 0;
        while (i < text.Length)
        {
            // A span to leave as it is: a placeholder, or one the consumer named.
            int kept = UntouchedAt(text, i);
            if (kept != 0)
            {
                outText.Append(text.Slice(i, kept));
                i += kept;
                continue;
            }

            char c = text[i];
            string accented = m_pseudo.Accents ? Accented(c) : string.Empty;
            if (accented.Length > 0)
            {
                outText.Append(accented);
            }
            else
            {
                outText.Append(c);
            }

            // One letter a CODE POINT, which in UTF-16 means not counting the second half of a
            // surrogate pair; the Beef skipped UTF-8's continuation bytes for the same reason.
            if (!char.IsLowSurrogate(c))
            {
                letters++;
            }

            i++;
        }

        int pad = (int)((letters * float.Max(0.0f, m_pseudo.Lengthen)) + 0.5f);
        outText.Append('~', pad);
        if (m_pseudo.Brackets)
        {
            outText.Append(']');
        }

        if (m_pseudo.RightToLeft)
        {
            outText.Append(PopDirectionalFormatting);
        }

        return outText.ToString();
    }

    /// The length of the untouched span starting at `at`, or nought.
    private int UntouchedAt(ReadOnlySpan<char> text, int at)
    {
        if (text[at] == '{')
        {
            int end = at + 1;
            while ((end < text.Length) && (text[end] >= '0') && (text[end] <= '9'))
            {
                end++;
            }

            if ((end > at + 1) && (end < text.Length) && (text[end] == '}'))
            {
                return end + 1 - at;
            }
        }

        foreach (UntouchedSpan marks in m_pseudo.Untouched)
        {
            ReadOnlySpan<char> open = marks.Open;
            ReadOnlySpan<char> close = marks.Close;
            if (open.IsEmpty || ((at + open.Length) > text.Length)
                || !text.Slice(at, open.Length).SequenceEqual(open))
            {
                continue;
            }

            for (int end = at + open.Length; (end + close.Length) <= text.Length; end++)
            {
                if (text.Slice(end, close.Length).SequenceEqual(close))
                {
                    return end + close.Length - at;
                }
            }
        }

        return 0;
    }

    private void Changed()
    {
        for (int i = 0; i < m_callbacks.Count; i++)
        {
            m_callbacks[i].Call();
        }
    }

    private struct Found
    {
        public string? Text;
        public StringTable? Table;
        public string Locale;
    }
}
