using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.VG;

namespace Diligent.GUI;

// Rich text as runs: styled spans of text and inline icons, and the small markup that writes
// them, the same from markup and from script:
//
//   Your mark wears [color=#d04060][b]a rose gown[/b][/color] [icon=Icons/rose.png] [link=hint]?[/link]
//
// Tags: [b] bold, [i] italic, [u] underline, [color=#rrggbb | #rrggbbaa | name | rgb()],
// [size=PX], [font=FAMILY], [link=ID] (a span the label reports when clicked), [outline=WIDTH
// [colour]], [shadow=X Y [blur] [colour]], [glow=RADIUS [colour]] (text effects, drawn under the
// span's glyphs; a width or radius of 0 turns one off), each closed by [/name] or [/] (the
// innermost); [icon=PATH] stands alone. "[[" is a literal "[". A tag that is malformed or
// unknown, or a close that matches nothing, is kept as text and reported in the diagnostics,
// never dropped.
//
// A run is still a class, being a thing a document holds and a frame copies, but the Beef's
// reason for saying so was that it owns its strings and needs a deep Set. A string cannot be
// changed underneath anything here, so Set is an assignment of fields and a document that lets
// go of its runs simply lets go of them.

/// The parts of TextEffects a run may set apart from each other.
public enum TextEffectPart : byte
{
    TextEffectOutline = 1,
    TextEffectShadow = 2,
    TextEffectGlow = 4,
}

/// One styled span of a rich text, or an inline icon. A style field left unset takes the label's
/// (its font family, size and text colour).
public partial class TextRun
{
    public string Text { get; set; } = string.Empty;

    /// An image path: an inline icon sitting on the baseline, Text being empty.
    public string Icon { get; set; } = string.Empty;

    /// Null when unset.
    public string? Family { get; private set; }

    public float? Size { get; set; }

    public Color? TextColor { get; set; }

    public bool Bold { get; set; }

    public bool Italic { get; set; }

    public bool Underline { get; set; }

    /// A link id the label reports when the run is clicked; empty for none.
    public string Link { get; set; } = string.Empty;

    /// The effects the markup set, those parts named in EffectParts; the parts left out take the
    /// label's.
    public TextEffects Effects { get; set; } = new TextEffects();

    public byte EffectParts { get; set; }

    public bool IsIcon => Icon.Length != 0;

    /// Whether it sets nothing of its own: it draws in the label's font and colour.
    public bool IsPlain => (Family == null) && !Size.HasValue && !TextColor.HasValue && !Bold
        && !Italic && !Underline && (Link.Length == 0) && (EffectParts == 0) && !IsIcon;

    /// Sets the family.
    public void SetFamily(ReadOnlySpan<char> family) => Family = new string(family);

    /// Unsets the family: the run takes the label's.
    public void ClearFamily() => Family = null;

    /// Makes this a copy of `other`.
    public void Set(TextRun other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (ReferenceEquals(other, this))
        {
            return;
        }

        Text = other.Text;
        Icon = other.Icon;
        Family = other.Family;
        Size = other.Size;
        TextColor = other.TextColor;
        Bold = other.Bold;
        Italic = other.Italic;
        Underline = other.Underline;
        Link = other.Link;
        Effects = other.Effects;
        EffectParts = other.EffectParts;
    }

    /// Same style, and the same link, so two runs may merge.
    public bool SameStyle(TextRun other)
    {
        ArgumentNullException.ThrowIfNull(other);

        bool sameFamily = (Family == null)
            ? (other.Family == null)
            : string.Equals(Family, other.Family, StringComparison.Ordinal);
        // The Beef compared HasValue and then the values; `==` on a nullable IS that comparison,
        // and the compiler can see through it where it cannot see through the pair.
        bool sameSize = Size == other.Size;
        bool sameColor = TextColor == other.TextColor;

        return !IsIcon && !other.IsIcon && sameFamily && sameSize && sameColor
            && (Bold == other.Bold) && (Italic == other.Italic) && (Underline == other.Underline)
            && string.Equals(Link, other.Link, StringComparison.Ordinal)
            && (EffectParts == other.EffectParts) && (Effects == other.Effects);
    }

    /// `inherited`, which is the label's effects, with the parts this run sets in their place.
    public TextEffects EffectsOver(TextEffects inherited)
    {
        TextEffects result = inherited;

        if ((EffectParts & (byte)TextEffectPart.TextEffectOutline) != 0)
        {
            result.OutlineWidth = Effects.OutlineWidth;
            result.OutlineColor = Effects.OutlineColor;
        }

        if ((EffectParts & (byte)TextEffectPart.TextEffectShadow) != 0)
        {
            result.ShadowOffset = Effects.ShadowOffset;
            result.ShadowBlur = Effects.ShadowBlur;
            result.ShadowColor = Effects.ShadowColor;
        }

        if ((EffectParts & (byte)TextEffectPart.TextEffectGlow) != 0)
        {
            result.GlowRadius = Effects.GlowRadius;
            result.GlowColor = Effects.GlowColor;
        }

        return result;
    }
}

/// A markup problem: where, and what. The offending text stays in the runs.
///
/// The Beef said the offset is in BYTES. Text is UTF-16 here, as the port decided when Fonts
/// landed, so it is in code units: the same number for markup that is all ASCII, and the index
/// a caller can slice the markup with either way.
public partial class TextMarkupDiagnostic
{
    public int Offset { get; set; }

    public string Message { get; set; } = string.Empty;
}

/// A rich text: its runs in order, and what parsing its markup reported.
public partial class TextDocument
{
    private readonly List<TextRun> m_runs = [];
    private readonly List<TextMarkupDiagnostic> m_diagnostics = [];

    public List<TextRun> Runs => m_runs;

    public List<TextMarkupDiagnostic> Diagnostics => m_diagnostics;

    /// Empties it: no runs, no diagnostics.
    public void Clear()
    {
        m_runs.Clear();
        m_diagnostics.Clear();
    }

    /// One run of plain text, which is what a label without markup holds, in `outDocument`,
    /// cleared first, and returned.
    public static TextDocument Plain(ReadOnlySpan<char> text, TextDocument outDocument)
    {
        ArgumentNullException.ThrowIfNull(outDocument);

        outDocument.Clear();
        if (text.Length != 0)
        {
            outDocument.Runs.Add(new TextRun { Text = new string(text) });
        }

        return outDocument;
    }

    /// The text with the markup taken out, an icon standing as U+FFFC, the object replacement
    /// character, appended to `outText`.
    public void PlainText(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        foreach (TextRun run in m_runs)
        {
            if (run.IsIcon)
            {
                outText.Append('￼');
            }
            else
            {
                outText.Append(run.Text);
            }
        }
    }
}

/// Resolves a colour name in markup ([color=gold]) beyond what a sheet's colours parse, as a
/// palette would; null leaves only what ParseColor takes.
///
// A NAMED delegate, which may take a span where a Func of one may not: a ref struct is no valid
// generic argument, so `Func` over a span does not exist, while a delegate declared with one as
// its parameter is ordinary.
public delegate Color? TextMarkupColorResolver(ReadOnlySpan<char> name);

/// Reading the markup. The Beef's two free functions, which it wrote in a `static {}` block.
public static class TextMarkup
{
    /// Parses markup into runs, in `outDocument`, cleared first.
    public static void Parse(ReadOnlySpan<char> markup, TextDocument outDocument) =>
        Parse(markup, null, outDocument);

    /// Parses markup into runs, colour names asked of `resolver` first (borrowed; null for
    /// none), in `outDocument`, cleared first.
    public static void Parse(ReadOnlySpan<char> markup, TextMarkupColorResolver? resolver,
        TextDocument outDocument)
    {
        ArgumentNullException.ThrowIfNull(outDocument);

        outDocument.Clear();
        TextRunsDetail.TextMarkupParser parser =
            new TextRunsDetail.TextMarkupParser(markup, resolver, outDocument);
        parser.Parse();
    }
}

/// The parser TextRuns keeps out of the public surface, and the number reading it shares with the
/// layout.
internal static partial class TextRunsDetail
{
    /// `s` without its leading and trailing spaces, tabs and line breaks.
    public static ReadOnlySpan<char> Trimmed(ReadOnlySpan<char> s)
    {
        int start = 0;
        int end = s.Length;
        while ((start < end) && IsBlank(s[start]))
        {
            start++;
        }

        while ((end > start) && IsBlank(s[end - 1]))
        {
            end--;
        }

        return s[start..end];
    }

    /// A base 10 number: none unless the whole trimmed view is one.
    public static double? ParseFloat(ReadOnlySpan<char> s)
    {
        ReadOnlySpan<char> t = Trimmed(s);
        if (t.IsEmpty)
        {
            return null;
        }

        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture,
            out double value) ? value : null;
    }

    private static bool IsBlank(char c) =>
        (c == ' ') || (c == '\t') || (c == '\n') || (c == '\r');

    public partial class MarkupFrame
    {
        /// The tag that opened it: b, i, u, color, size, font, link, outline, shadow, glow.
        public string Tag { get; set; } = string.Empty;

        public TextRun Style { get; } = new TextRun();
    }

    public partial class TextMarkupParser
    {
        private readonly string m_markup;
        private readonly TextMarkupColorResolver? m_resolver;
        private readonly TextDocument m_document;
        private readonly List<MarkupFrame> m_stack = [];
        private readonly StringBuilder m_text = new StringBuilder();

        /// The markup is kept as a STRING and not a span: the parser outlives the call that made
        /// it, so a span over the caller's characters could not be a field of it.
        public TextMarkupParser(ReadOnlySpan<char> markup, TextMarkupColorResolver? resolver,
            TextDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);

            m_markup = new string(markup);
            m_resolver = resolver;
            m_document = document;
        }

        public void Parse()
        {
            int i = 0;
            while (i < m_markup.Length)
            {
                char c = m_markup[i];
                if (c != '[')
                {
                    m_text.Append(c);
                    i++;
                    continue;
                }

                if (((i + 1) < m_markup.Length) && (m_markup[i + 1] == '['))
                {
                    // "[[": a literal bracket.
                    m_text.Append('[');
                    i += 2;
                    continue;
                }

                int close = i + 1;
                while ((close < m_markup.Length) && (m_markup[close] != ']')
                    && (m_markup[close] != '['))
                {
                    close++;
                }

                if ((close >= m_markup.Length) || (m_markup[close] != ']'))
                {
                    Diagnose(i, "an unclosed '[' (write \"[[\" for a literal bracket)");
                    m_text.Append(c);
                    i++;
                    continue;
                }

                ReadOnlySpan<char> body = m_markup.AsSpan((i + 1)..close);
                if (!Apply(body, i))
                {
                    // Kept as text.
                    m_text.Append(m_markup.AsSpan(i..(close + 1)));
                }

                i = close + 1;
            }

            Flush();
        }

        /// Applies one tag's body, what stands between the brackets; false when it is not a tag
        /// we take.
        private bool Apply(ReadOnlySpan<char> body, int at)
        {
            if ((body.Length != 0) && (body[0] == '/'))
            {
                return Close(ParseUtil.Trim(body[1..]), at);
            }

            ReadOnlySpan<char> name = body;
            ReadOnlySpan<char> value = default;
            bool hasValue = false;
            for (int k = 0; k < body.Length; k++)
            {
                if (body[k] == '=')
                {
                    name = body[..k];
                    value = ParseUtil.Trim(body[(k + 1)..]);
                    hasValue = true;
                    break;
                }
            }

            name = ParseUtil.Trim(name);
            TextRun style = new TextRun();
            Current(style);

            if (name.Equals("b", StringComparison.Ordinal)
                || name.Equals("i", StringComparison.Ordinal)
                || name.Equals("u", StringComparison.Ordinal))
            {
                if (hasValue)
                {
                    return Reject(at, "[b], [i] and [u] take no value");
                }

                if (name.Equals("b", StringComparison.Ordinal))
                {
                    style.Bold = true;
                }
                else if (name.Equals("i", StringComparison.Ordinal))
                {
                    style.Italic = true;
                }
                else
                {
                    style.Underline = true;
                }
            }
            else if (name.Equals("color", StringComparison.Ordinal))
            {
                Color? color = ParseMarkupColor(value);
                if (!color.HasValue)
                {
                    return Reject(at, "[color=] takes #rrggbb, #rrggbbaa or a colour name");
                }

                style.TextColor = color;
            }
            else if (name.Equals("size", StringComparison.Ordinal))
            {
                double? size = ParseFloat(value);
                if (!size.HasValue || (size.Value <= 0.0))
                {
                    return Reject(at, "[size=] takes a positive number");
                }

                style.Size = (float)size.Value;
            }
            else if (name.Equals("font", StringComparison.Ordinal))
            {
                if (value.Length == 0)
                {
                    return Reject(at, "[font=] takes a family name");
                }

                style.SetFamily(value);
            }
            else if (name.Equals("link", StringComparison.Ordinal))
            {
                if (value.Length == 0)
                {
                    return Reject(at, "[link=] takes an id");
                }

                style.Link = new string(value);
            }
            else if (name.Equals("outline", StringComparison.Ordinal)
                || name.Equals("shadow", StringComparison.Ordinal)
                || name.Equals("glow", StringComparison.Ordinal))
            {
                if (!ApplyEffect(name, value, style))
                {
                    return Reject(at, name.Equals("outline", StringComparison.Ordinal)
                        ? "[outline=] takes a width and a colour"
                        : (name.Equals("shadow", StringComparison.Ordinal)
                            ? "[shadow=] takes x and y offsets, a blur and a colour"
                            : "[glow=] takes a radius and a colour"));
                }
            }
            else if (name.Equals("icon", StringComparison.Ordinal))
            {
                if (value.Length == 0)
                {
                    return Reject(at, "[icon=] takes an image path");
                }

                Flush();
                TextRun icon = new TextRun();
                Current(icon);
                icon.Icon = new string(value);
                m_document.Runs.Add(icon);
                return true;
            }
            else
            {
                return Reject(at, "an unknown tag");
            }

            Flush();
            MarkupFrame frame = new MarkupFrame { Tag = new string(name) };
            frame.Style.Set(style);
            m_stack.Add(frame);
            return true;
        }

        /// [/name] closes back to the innermost frame of that name, the ones inside it with it;
        /// [/] closes the innermost.
        private bool Close(ReadOnlySpan<char> name, int at)
        {
            if (m_stack.Count == 0)
            {
                return Reject(at, "a close with nothing open");
            }

            int index = m_stack.Count - 1;
            if (name.Length != 0)
            {
                while (!name.Equals(m_stack[index].Tag, StringComparison.Ordinal))
                {
                    if (index == 0)
                    {
                        return Reject(at, "a close that matches no open tag");
                    }

                    index--;
                }

                if (index != (m_stack.Count - 1))
                {
                    Diagnose(at, "closes tags opened inside it");
                }
            }

            Flush();
            m_stack.RemoveRange(index, m_stack.Count - index);
            return true;
        }

        private bool Reject(int at, string message)
        {
            Diagnose(at, message);
            return false;
        }

        private void Diagnose(int at, string message) =>
            m_document.Diagnostics.Add(new TextMarkupDiagnostic
            {
                Offset = at,
                Message = message,
            });

        /// The style the text so far takes: the innermost frame's, or none.
        private void Current(TextRun outStyle)
        {
            if (m_stack.Count == 0)
            {
                outStyle.Set(new TextRun());
            }
            else
            {
                outStyle.Set(m_stack[^1].Style);
            }
        }

        /// The text so far becomes a run in the current style, merged into the last when alike.
        private void Flush()
        {
            if (m_text.Length == 0)
            {
                return;
            }

            TextRun run = new TextRun();
            Current(run);
            if ((m_document.Runs.Count != 0) && m_document.Runs[^1].SameStyle(run))
            {
                m_document.Runs[^1].Text += m_text.ToString();
            }
            else
            {
                run.Text = m_text.ToString();
                m_document.Runs.Add(run);
            }

            m_text.Clear();
        }

        /// An effect tag's value: numbers then an optional colour, space separated, as in
        /// [outline=2 #000], [shadow=2 2 3 black] or [glow=6 yellow].
        private bool ApplyEffect(ReadOnlySpan<char> name, ReadOnlySpan<char> value, TextRun style)
        {
            Span<float> numbers = stackalloc float[3];
            int count = 0;
            Color? color = null;
            int k = 0;
            while (k < value.Length)
            {
                while ((k < value.Length) && (value[k] == ' '))
                {
                    k++;
                }

                int end = k;
                while ((end < value.Length) && (value[end] != ' '))
                {
                    end++;
                }

                if (end == k)
                {
                    break;
                }

                ReadOnlySpan<char> token = value[k..end];
                k = end;

                if (color.HasValue)
                {
                    // The colour comes last.
                    return false;
                }

                double? number = ParseFloat(token);
                if (number.HasValue)
                {
                    if (count == 3)
                    {
                        return false;
                    }

                    numbers[count++] = (float)number.Value;
                    continue;
                }

                color = ParseMarkupColor(token);
                if (!color.HasValue)
                {
                    return false;
                }
            }

            TextEffects effects = style.Effects;
            if (name.Equals("outline", StringComparison.Ordinal))
            {
                if ((count != 1) || (numbers[0] < 0.0f))
                {
                    return false;
                }

                effects.OutlineWidth = numbers[0];
                effects.OutlineColor = color ?? new Color(0.0f, 0.0f, 0.0f, 1.0f);
                style.EffectParts |= (byte)TextEffectPart.TextEffectOutline;
            }
            else if (name.Equals("shadow", StringComparison.Ordinal))
            {
                if ((count < 2) || ((count == 3) && (numbers[2] < 0.0f)))
                {
                    return false;
                }

                effects.ShadowOffset = new Float2(numbers[0], numbers[1]);
                effects.ShadowBlur = (count == 3) ? numbers[2] : 0.0f;
                effects.ShadowColor = color ?? new Color(0.0f, 0.0f, 0.0f, 0.5f);
                style.EffectParts |= (byte)TextEffectPart.TextEffectShadow;
            }
            else
            {
                if ((count != 1) || (numbers[0] < 0.0f))
                {
                    return false;
                }

                effects.GlowRadius = numbers[0];
                effects.GlowColor = color ?? new Color(1.0f, 1.0f, 1.0f, 1.0f);
                style.EffectParts |= (byte)TextEffectPart.TextEffectGlow;
            }

            // Effects is a value, so the changed copy goes back: the Beef wrote through
            // `style.Effects.OutlineWidth = ...` into the field itself.
            style.Effects = effects;
            return true;
        }

        /// The resolver first for a bare name, a palette's "$gold" included, then what a sheet
        /// takes.
        private Color? ParseMarkupColor(ReadOnlySpan<char> value)
        {
            if (value.Length == 0)
            {
                return null;
            }

            if ((value[0] != '#') && (m_resolver != null))
            {
                ReadOnlySpan<char> name = (value[0] == '$') ? value[1..] : value;
                Color? named = m_resolver(name);
                if (named.HasValue)
                {
                    return named;
                }
            }

            return CSSValues.ParseColor(value);
        }
    }
}
