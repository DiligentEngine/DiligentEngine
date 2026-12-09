using System;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Diligent.Profiling;
using Diligent.VG;
using Diligent.VG.SVG;

namespace Diligent.GUI;

// Text: what a widget measures and draws its text with. It holds a string, or a rich text's runs
// from markup, and lays them out through TextLayout: shaped, wrapped as CSS's white-space says,
// its lines as tall as line-height says, letter-spaced, clamped to a line count and ended by an
// ellipsis where they overflow. The layout is cached for the last widths asked, a widget measuring
// unbounded and drawing at its width, and laid out again only when something it reads changes. It
// holds a borrowed CachedFont, the font service owning it, and a service for runs that set a font
// of their own, and draws through the DrawContext's VG.

// A label's text with its access key marked (`&File`): what it shows (`File`, a doubled ampersand
// being one), the key (the marked character, in lower case; 0 for none) and the stretch of the
// shown text it underlines.
public partial class Mnemonic
{
    public string Shown { get; set; } = string.Empty;

    /// The marked character in lower case, as a codepoint; 0 for none.
    public uint Key { get; set; }

    public int Start { get; set; }

    public int End { get; set; }
}

/// An item's text, for type-ahead to match against.
public delegate void TypeAheadText(int item, StringBuilder outText);

/// Type-ahead: what a list, a tree or an open menu matches as text is typed. The text typed
/// within a second of the last is one prefix; one character typed again cycles through the items
/// starting with it. Typed text, so it follows the keyboard layout and an IME.
public partial class TypeAheadSearch
{
    private readonly StringBuilder m_typed = new StringBuilder();
    private float m_typedAt = -10.0f;

    /// Takes `typed` at `now`, in seconds, and finds the item it matches among `count`, from
    /// `current` (-1: none), each item's text appended by `textOf`: the item, or -1 when none
    /// matches. A new prefix of one character starts past the current item, so typing it again
    /// moves on; a longer one may stay on the current item.
    public int Find(ReadOnlySpan<char> typed, float now, int count, int current,
        TypeAheadText textOf)
    {
        ArgumentNullException.ThrowIfNull(textOf);

        if ((typed.Length == 0) || (count <= 0))
        {
            return -1;
        }

        if ((now - m_typedAt) > 1.0f)
        {
            m_typed.Clear();
        }

        m_typedAt = now;
        m_typed.Append(typed);

        string all = m_typed.ToString();
        ReadOnlySpan<char> prefix = all;

        int firstEnd = 0;
        TextUtil.DecodeCodepoint(prefix, ref firstEnd);
        ReadOnlySpan<char> first = prefix[..firstEnd];

        bool repeated = prefix.Length > firstEnd;
        for (int at = firstEnd; (at < prefix.Length) && repeated; at += firstEnd)
        {
            repeated = ((prefix.Length - at) >= firstEnd)
                && prefix.Slice(at, firstEnd).SequenceEqual(first);
        }

        if (repeated)
        {
            prefix = first;
        }

        int start = ((prefix.Length == firstEnd) || (current < 0)) ? (current + 1) : current;
        StringBuilder text = new StringBuilder();
        for (int n = 0; n < count; ++n)
        {
            int item = (((start + n) % count) + count) % count;
            text.Clear();
            textOf(item, text);
            if (Mnemonics.StartsWithIgnoringCase(text.ToString(), prefix))
            {
                return item;
            }
        }

        return -1;
    }
}

/// The mnemonic and the case folding type-ahead matches by. The Beef's free functions, which it
/// wrote in a `static {}` block in Text.bf.
public static class Mnemonics
{
    /// A character in lower case, for the scripts type-ahead matches by case: Latin (ASCII,
    /// Latin-1 and Latin Extended-A), Greek and Cyrillic; any other as it is.
    ///
    /// NOT char.ToLowerInvariant, and deliberately so. This is the Beef's table and it is the
    /// table the matching was written against; the framework's folding covers far more of
    /// Unicode, so swapping it in would change which item a keystroke finds, in scripts nothing
    /// has been tested against. Widening it is a decision of its own.
    public static uint SimpleLowerCase(uint character)
    {
        uint c = character;
        if (((c >= 'A') && (c <= 'Z')) || ((c >= 0xC0) && (c <= 0xDE) && (c != 0xD7))
            || ((c >= 0x391) && (c <= 0x3AB) && (c != 0x3A2)) || ((c >= 0x410) && (c <= 0x42F)))
        {
            return c + 0x20;
        }

        if ((c >= 0x400) && (c <= 0x40F))
        {
            return c + 0x50;
        }

        // Latin Extended-A pairs: upper case even and lower odd, but for a run where it is the
        // other way about.
        if (((c >= 0x100) && (c <= 0x137) && (c != 0x130) && ((c & 1) == 0))
            || ((c >= 0x14A) && (c <= 0x177) && ((c & 1) == 0)))
        {
            return c + 1;
        }

        if ((((c >= 0x139) && (c <= 0x148)) || ((c >= 0x179) && (c <= 0x17E))) && ((c & 1) == 1))
        {
            return c + 1;
        }

        if (c == 0x178)
        {
            return 0xFF;
        }

        return character;
    }

    /// Whether `text` starts with `prefix`, letters in either case alike, which is what
    /// type-ahead matches.
    public static bool StartsWithIgnoringCase(ReadOnlySpan<char> text, ReadOnlySpan<char> prefix)
    {
        int t = 0;
        int p = 0;
        while (p < prefix.Length)
        {
            if (t >= text.Length)
            {
                return false;
            }

            if (SimpleLowerCase(TextUtil.DecodeCodepoint(text, ref t))
                != SimpleLowerCase(TextUtil.DecodeCodepoint(prefix, ref p)))
            {
                return false;
            }
        }

        return true;
    }

    /// `text`'s mnemonic, in `outMnemonic`.
    public static void Parse(ReadOnlySpan<char> text, Mnemonic outMnemonic)
    {
        ArgumentNullException.ThrowIfNull(outMnemonic);

        StringBuilder shown = new StringBuilder();
        outMnemonic.Key = 0;
        outMnemonic.Start = 0;
        outMnemonic.End = 0;

        int i = 0;
        while (i < text.Length)
        {
            if ((text[i] == '&') && ((i + 1) < text.Length))
            {
                if (text[i + 1] == '&')
                {
                    shown.Append('&');
                    i += 2;
                    continue;
                }

                if (outMnemonic.Key == 0)
                {
                    int next = i + 1;
                    uint c = TextUtil.DecodeCodepoint(text, ref next);
                    outMnemonic.Key = ((c >= 'A') && (c <= 'Z')) ? ((c - 'A') + 'a') : c;
                    outMnemonic.Start = shown.Length;
                    shown.Append(text[(i + 1)..next]);
                    outMnemonic.End = shown.Length;
                    i = next;
                    continue;
                }
            }

            shown.Append(text[i]);
            i++;
        }

        outMnemonic.Shown = shown.ToString();
    }
}

public partial class Text
{
    /// A layout laid out at one width.
    private sealed partial class LayoutCache
    {
        public TextLayout Layout { get; } = new TextLayout();

        public float Width { get; set; }

        public bool Valid { get; set; }
    }

    private readonly FontSelection m_selection = new FontSelection();
    private readonly TextDocument m_document = new TextDocument();

    /// Two slots, because a widget measures unbounded and then draws at its width: one of each is
    /// kept, so neither evicts the other.
    private readonly LayoutCache[] m_cache = [new LayoutCache(), new LayoutCache()];

    private string m_string = string.Empty;
    private bool m_rich;
    private CachedFont? m_font;
    private IFontService? m_fontService;

    /// As the sheet names it; empty takes the font's own name.
    private string m_family = string.Empty;

    private ResourceProvider? m_resources;
    private Color m_color = Color.White;
    private TextHAlign m_hAlign = TextHAlign.Start;
    private ParagraphDirection m_direction = new ParagraphDirection();

    /// A plain text's underlined stretch, for a mnemonic.
    private int m_underlineStart;
    private int m_underlineEnd;

    private TextVAlign m_vAlign = TextVAlign.Top;
    private TextWhiteSpace m_whiteSpace = TextWhiteSpace.NoWrap;
    private float m_lineHeight;
    private float m_letterSpacing;
    private bool m_breakWords;
    private uint m_maxLines;
    private TextOverflow m_overflow = TextOverflow.Clip;

    private bool m_synced;
    private string m_plain = string.Empty;
    private int m_nextSlot;

    public Text()
    {
    }

    /// `font` is borrowed.
    public Text(ReadOnlySpan<char> text, CachedFont? font)
    {
        m_string = new string(text);
        m_font = font;
    }

    /// `font` is borrowed.
    public Text(ReadOnlySpan<char> text, CachedFont? font, Color color)
    {
        m_string = new string(text);
        m_font = font;
        m_color = color;
    }

    /// The runs it lays out, spaces collapsed where its white-space says.
    public TextDocument Document
    {
        get
        {
            Sync();
            return m_document;
        }
    }

    /// The text it lays out, markup taken out and spaces collapsed: what the layout's offsets
    /// count.
    public string PlainText
    {
        get
        {
            Sync();
            return m_plain;
        }
    }

    public bool IsRich => m_rich;

    public bool IsEmpty => m_string.Length == 0;

    /// Borrowed.
    public CachedFont? Font
    {
        get => m_font;
        set
        {
            if (ReferenceEquals(value, m_font))
            {
                return;
            }

            m_font = value;
            Dirty();
        }
    }

    /// A font that can draw: one is set and loaded.
    public bool HasFont => m_font != null;

    /// Resolves runs that set a family, a size, bold or italic of their own; null leaves them
    /// taking its font. Borrowed.
    public IFontService? FontService
    {
        get => m_fontService;
        set
        {
            if (ReferenceEquals(value, m_fontService))
            {
                return;
            }

            m_fontService = value;
            Dirty();
        }
    }

    public Color Color
    {
        get => m_color;
        set
        {
            if (value == m_color)
            {
                return;
            }

            m_color = value;
            Dirty();
        }
    }

    public TextHAlign HAlign => m_hAlign;

    public TextVAlign VAlign => m_vAlign;

    /// Which way its paragraphs run: left to right, right to left, or (Auto) as each one's first
    /// strong character says.
    public ParagraphDirection Direction
    {
        get => m_direction;
        set
        {
            if (value == m_direction)
            {
                return;
            }

            m_direction = value;
            Dirty();
        }
    }

    /// CSS's white-space: whether spaces collapse and lines wrap. A Text starts as NoWrap, one
    /// line with its spaces collapsed, which is a widget's usual text; a sheet's
    /// `white-space: normal` wraps it.
    public TextWhiteSpace WhiteSpace
    {
        get => m_whiteSpace;
        set
        {
            if (value == m_whiteSpace)
            {
                return;
            }

            m_whiteSpace = value;
            Dirty();
        }
    }

    public bool IsWrapping => TextLayout.Wraps(m_whiteSpace);

    /// What SetLineHeight set; 0 means the font's own.
    public float LineHeightSetting => m_lineHeight;

    public float LetterSpacing
    {
        get => m_letterSpacing;
        set
        {
            if (value == m_letterSpacing)
            {
                return;
            }

            m_letterSpacing = value;
            Dirty();
        }
    }

    /// CSS's overflow-wrap: a word wider than its line breaks between its characters rather than
    /// running out of its box.
    public bool BreakWords
    {
        get => m_breakWords;
        set
        {
            if (value == m_breakWords)
            {
                return;
            }

            m_breakWords = value;
            Dirty();
        }
    }

    public TextOverflow Overflow
    {
        get => m_overflow;
        set
        {
            if (value == m_overflow)
            {
                return;
            }

            m_overflow = value;
            Dirty();
        }
    }

    /// The most lines it shows, CSS's line-clamp; 0: all.
    public uint MaxLines
    {
        get => m_maxLines;
        set
        {
            if (value == m_maxLines)
            {
                return;
            }

            m_maxLines = value;
            Dirty();
        }
    }

    /// Its width on one line, unbroken but where the text breaks.
    public float Width => HasFont ? LayoutAt(0.0f).Width : 0.0f;

    /// One line's height: the line height set, or the font's.
    public float LineHeight
    {
        get
        {
            if (!HasFont)
            {
                return 0.0f;
            }

            return (m_lineHeight > 0.0f) ? m_lineHeight : m_font!.Font.Metrics.LineHeight;
        }
    }

    /// What was set: the plain text, or the markup.
    public string GetString() => m_string;

    /// Plain text.
    public void SetString(ReadOnlySpan<char> text)
    {
        if (!m_rich && text.Equals(m_string, StringComparison.Ordinal))
        {
            return;
        }

        m_string = new string(text);
        m_rich = false;
        Dirty();
    }

    /// A rich text's markup: [b], [color=], [link=] and the rest.
    public void SetMarkup(ReadOnlySpan<char> markup)
    {
        if (m_rich && markup.Equals(m_string, StringComparison.Ordinal))
        {
            return;
        }

        m_string = new string(markup);
        m_rich = true;
        Dirty();
    }

    /// Underlines [start, end) of a plain text, which is a mnemonic's letter; start equal to end
    /// is none.
    public void SetUnderline(int start, int end)
    {
        if ((start == m_underlineStart) && (end == m_underlineEnd))
        {
            return;
        }

        m_underlineStart = start;
        m_underlineEnd = end;
        Dirty();
    }

    /// What of the font CSS chose past its size: the family as the sheet names it, its faces being
    /// named after that rather than after the font file's own name, the fallback families, the
    /// weight and the style; and the service that has those faces, which a rich text's own faces
    /// come from too. `service` is borrowed; `selection` is copied.
    public void SetFontSelection(IFontService? service, ReadOnlySpan<char> family,
        FontSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.IsDefault)
        {
            FontService = service;
        }

        if (selection.Equals(m_selection) && family.Equals(m_family, StringComparison.Ordinal))
        {
            return;
        }

        m_selection.Set(selection);
        m_family = new string(family);
        Dirty();
    }

    /// Loads a rich text's inline icons; null leaves them keeping their space, undrawn. Borrowed.
    public void SetResourceProvider(ResourceProvider? resources) => m_resources = resources;

    public void SetAlignment(TextHAlign horizontal, TextVAlign vertical)
    {
        if ((horizontal == m_hAlign) && (vertical == m_vAlign))
        {
            return;
        }

        m_hAlign = horizontal;
        m_vAlign = vertical;
        Dirty();
    }

    /// Each line's height in pixels; 0 is the font's own.
    public void SetLineHeight(float pixels)
    {
        if (pixels == m_lineHeight)
        {
            return;
        }

        m_lineHeight = MathF.Max(0.0f, pixels);
        Dirty();
    }

    /// Its size unbounded: one line unless the text breaks it.
    public Float2 Measure()
    {
        if (!HasFont)
        {
            return new Float2(0.0f, 0.0f);
        }

        TextLayout layout = LayoutAt(0.0f);
        return new Float2(layout.Width, layout.Height);
    }

    /// Its size laid out in `maxWidth`, wrapped where its white-space wraps: at no width a line
    /// is a word, its min-content, and unbounded it is unbroken. An empty text measures zero.
    public Float2 MeasureWrapped(float maxWidth)
    {
        if (!HasFont || IsEmpty)
        {
            return new Float2(0.0f, 0.0f);
        }

        bool bounded = IsWrapping && (maxWidth < 1.0e8f);
        TextLayout layout = LayoutAt(bounded ? MathF.Max(maxWidth, 0.01f) : 0.0f);
        return new Float2(layout.Width, layout.Height);
    }

    /// The layout it draws in `bounds`, laid out at their width. Borrowed: valid until the next
    /// change or layout at another width.
    public TextLayout LayoutFor(Rect bounds) => LayoutAt(BoundedWidth(bounds.Width));

    /// Where the layout's origin goes in `bounds`, its block aligned up and down.
    public Float2 Origin(Rect bounds)
    {
        TextLayout layout = LayoutFor(bounds);
        float top = bounds.Top;
        if (m_vAlign == TextVAlign.Middle)
        {
            top += (bounds.Height - layout.Height) * 0.5f;
        }
        else if (m_vAlign == TextVAlign.Bottom)
        {
            top += bounds.Height - layout.Height;
        }

        return new Float2(bounds.Left, top);
    }

    /// Where Draw puts the first line's baseline.
    public float FirstBaseline(Rect bounds)
    {
        if (!HasFont)
        {
            return bounds.Top + bounds.Height;
        }

        TextLayout layout = LayoutFor(bounds);
        float first = (layout.Lines.Count == 0)
            ? m_font!.Font.Metrics.Ascent
            : layout.Lines[0].Baseline;
        return Origin(bounds).Y + first;
    }

    /// The link id under `point` when drawn in `bounds`; empty for none.
    public string LinkAt(Rect bounds, Float2 point)
    {
        if (!m_rich || !HasFont)
        {
            return string.Empty;
        }

        Float2 origin = Origin(bounds);
        int run = LayoutFor(bounds).LinkAt(new Float2(point.X - origin.X, point.Y - origin.Y));
        return (run >= 0) ? m_document.Runs[run].Link : string.Empty;
    }

    /// Draws at `position`, the top left, unbounded.
    public void Draw(DrawContext ctx, Float2 position)
    {
        if (!HasFont || IsEmpty)
        {
            return;
        }

        DrawLayout(ctx, LayoutAt(0.0f), position);
    }

    /// Draws aligned within `bounds`.
    public void Draw(DrawContext ctx, Rect bounds)
    {
        if (!HasFont || IsEmpty)
        {
            return;
        }

        DrawLayout(ctx, LayoutFor(bounds), Origin(bounds));
    }

    /// Draws a layout at `origin`; a field draws its own, scrolled.
    public void DrawLayout(DrawContext ctx, TextLayout layout, Float2 origin)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(layout);

        // The glyphs into the batch, apart in the GUI's draw.
        using ProfileScopeToken profiled = GlobalProfiler.ProfileScope("GUI.Draw.Text");

        Sync();
        VGContext g = ctx.VG;

        bool anyEffects = false;
        foreach (TextRun run in m_document.Runs)
        {
            anyEffects = anyEffects || (run.EffectParts != 0);
        }

        if (anyEffects)
        {
            // Every run's effects, its own over the node's, under every run's glyphs, so that one
            // run's outline or shadow never covers its neighbour.
            TextEffects inherited = g.TextEffects;
            g.PushState();
            g.SetTextEffectsOnly(true);
            foreach (LaidOutGlyphs run in layout.GlyphRuns)
            {
                TextEffects effects = (run.Run >= 0)
                    ? m_document.Runs[run.Run].EffectsOver(inherited)
                    : inherited;
                if (!effects.Any)
                {
                    continue;
                }

                g.SetTextEffects(effects);
                DrawRun(ctx, run, origin);
            }

            g.PopState();
            g.PushState();
            g.ClearTextEffects();
        }

        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            DrawRun(ctx, run, origin);
        }

        if (anyEffects)
        {
            g.PopState();
        }

        foreach (LaidOutBox underline in layout.Underlines)
        {
            Rectangle r = underline.Rect;
            g.FillRect(new Rectangle(r.X + origin.X, r.Y + origin.Y, r.Width, r.Height),
                underline.TextColor);
        }

        foreach (LaidOutBox icon in layout.Icons)
        {
            if (m_resources == null)
            {
                break;
            }

            TextRun run = m_document.Runs[icon.Run];
            Rectangle r = new Rectangle(icon.Rect.X + origin.X, icon.Rect.Y + origin.Y,
                icon.Rect.Width, icon.Rect.Height);

            if (ResourceProvider.IsSvgSource(run.Icon))
            {
                // Drawn as paths, crisp at the line's size.
                SVGDocument? svg = m_resources.Svg(run.Icon);
                if (svg != null)
                {
                    SVGRenderer.Render(g, svg, r);
                }
            }
            else
            {
                ImageData? image = m_resources.LoadImage(run.Icon);
                if (image != null)
                {
                    g.DrawImage(image, r);
                }
            }
        }
    }

    private static float BoundedWidth(float width) =>
        ((width > 0.0f) && (width < 1.0e8f)) ? width : 0.0f;

    private void Dirty()
    {
        m_synced = false;
        m_cache[0].Valid = false;
        m_cache[1].Valid = false;
    }

    /// The runs from the string, parsed when rich, spaces collapsed where white-space says.
    private void Sync()
    {
        if (m_synced)
        {
            return;
        }

        m_synced = true;
        TextDocument document = m_document;
        if (m_rich)
        {
            TextMarkup.Parse(m_string, document);
        }
        else
        {
            TextDocument.Plain(m_string, document);
        }

        // A plain text's underlined range, for a mnemonic: its own run between the rest.
        if (!m_rich && (m_underlineStart < m_underlineEnd)
            && (m_underlineEnd <= m_string.Length) && (document.Runs.Count == 1))
        {
            TextRun middle = new TextRun();
            middle.Set(document.Runs[0]);
            TextRun after = new TextRun();
            after.Set(document.Runs[0]);

            document.Runs[0].Text = m_string[..m_underlineStart];
            middle.Text = m_string[m_underlineStart..m_underlineEnd];
            middle.Underline = true;
            after.Text = m_string[m_underlineEnd..];
            document.Runs.Add(middle);
            document.Runs.Add(after);

            for (int r = document.Runs.Count - 1; r >= 0; r--)
            {
                if (document.Runs[r].Text.Length == 0)
                {
                    document.Runs.RemoveAt(r);
                }
            }
        }

        if (TextLayout.CollapsesSpaces(m_whiteSpace))
        {
            // Spaces, tabs and line breaks become one space, and none is left at the start or the
            // end.
            bool lastSpace = true;
            StringBuilder collapsed = new StringBuilder();
            foreach (TextRun run in document.Runs)
            {
                if (run.IsIcon)
                {
                    lastSpace = false;
                    continue;
                }

                collapsed.Clear();
                foreach (char c in run.Text)
                {
                    bool space = (c == ' ') || (c == '\t') || (c == '\n') || (c == '\r');
                    if (space && lastSpace)
                    {
                        continue;
                    }

                    collapsed.Append(space ? ' ' : c);
                    lastSpace = space;
                }

                run.Text = collapsed.ToString();
            }

            for (int r = document.Runs.Count - 1; r >= 0; r--)
            {
                TextRun run = document.Runs[r];
                if (run.IsIcon)
                {
                    break;
                }

                run.Text = run.Text.TrimEnd(' ');
                if (run.Text.Length != 0)
                {
                    break;
                }
            }

            for (int r = document.Runs.Count - 1; r >= 0; r--)
            {
                if (!document.Runs[r].IsIcon && (document.Runs[r].Text.Length == 0))
                {
                    document.Runs.RemoveAt(r);
                }
            }
        }

        StringBuilder plain = new StringBuilder();
        m_document.PlainText(plain);
        m_plain = plain.ToString();
    }

    private TextLayout LayoutAt(float maxWidth)
    {
        Sync();
        foreach (LayoutCache cached in m_cache)
        {
            if (cached.Valid && (cached.Width == maxWidth))
            {
                return cached.Layout;
            }
        }

        LayoutCache slot = m_cache[m_nextSlot];
        m_nextSlot = (m_nextSlot + 1) % 2;

        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = m_font,
            Fonts = m_fontService,
        };

        if (HasFont)
        {
            style.Family = (m_family.Length != 0) ? m_family : m_font!.Font.FamilyName;
            style.Size = m_font!.Font.PixelHeight;
        }

        style.Selection.Set(m_selection);
        style.TextColor = m_color;
        style.Align = m_hAlign;
        style.Wrap = IsWrapping;
        style.MaxWidth = maxWidth;
        style.LineHeight = m_lineHeight;
        style.LetterSpacing = m_letterSpacing;
        style.BreakWords = m_breakWords;
        style.MaxLines = m_maxLines;
        style.Overflow = m_overflow;
        style.Direction = m_direction.Direction;
        style.AutoRightToLeft = m_direction.AutoRightToLeft;

        TextLayout.LayOutText(m_document, style, slot.Layout);
        slot.Width = maxWidth;
        slot.Valid = true;
        return slot.Layout;
    }

    /// One run's glyphs, slanted when its italic is synthesized and twice when its bold is; a run
    /// its font could not shape, as text.
    private void DrawRun(DrawContext ctx, LaidOutGlyphs run, Float2 origin)
    {
        VGContext g = ctx.VG;
        if (run.Unshaped)
        {
            ReadOnlySpan<char> text = m_plain.AsSpan()[run.TextStart..run.TextEnd];
            g.DrawText(text, run.Font,
                new Float2(origin.X + run.X, origin.Y + run.Baseline), run.TextColor);
            return;
        }

        if (run.SyntheticItalic)
        {
            // Lean the glyphs about their baseline: x moves right by a fifth of the height above
            // it.
            g.PushState();
            Float4x4 lean = Float4x4.Identity();
            float baseline = origin.Y + run.Baseline;
            lean[1, 0] = -0.2f;
            lean[3, 0] = 0.2f * baseline;
            g.SetTransform(lean * g.GetTransform());
        }

        g.DrawPositionedGlyphs(CollectionsMarshal.AsSpan(run.Glyphs), run.Font, origin.X,
            origin.Y, run.TextColor);

        if (run.SyntheticBold && !g.TextEffectsOnly)
        {
            // Effects once, under both strokes.
            g.DrawPositionedGlyphs(CollectionsMarshal.AsSpan(run.Glyphs), run.Font,
                origin.X + MathF.Max(0.5f, run.Size / 24.0f), origin.Y, run.TextColor);
        }

        if (run.SyntheticItalic)
        {
            g.PopState();
        }
    }
}
