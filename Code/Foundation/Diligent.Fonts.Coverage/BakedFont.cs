using System;
using System.Collections.Generic;
using static Diligent.Fonts.TextUtil;

namespace Diligent.Fonts.Coverage;

/// A font whose glyph and kerning tables were baked ahead of time.
///
/// No rasteriser behind it: everything it answers was worked out by whatever produced the tables.
/// That is what lets a shipped game carry fonts without linking a font parser, and what lets a
/// `.font` resource load straight into something drawable.
public sealed class BakedFont : IFont
{
    private readonly Dictionary<int, GlyphInfo> m_glyphs = [];

    /// Keyed on the PAIR, packed into one integer: kerning is a property of two codepoints
    /// together, and a packed key keeps the table a plain dictionary.
    private readonly Dictionary<long, float> m_kerning = [];

    private string m_familyName = string.Empty;

    /// Borrowed: the cooked product's bytes.
    private byte[] m_sourceData = [];

    private float m_pixelHeight;
    private FontMetrics m_metrics = FontMetrics.Default();

    public string FamilyName => m_familyName;

    public Span<byte> SourceData => m_sourceData;

    public FontMetrics Metrics => m_metrics;

    public float PixelHeight => m_pixelHeight;

    /// The tables themselves, for tooling that writes them out or reports on them.
    public Dictionary<int, GlyphInfo> Glyphs => m_glyphs;

    public Dictionary<long, float> Kerning => m_kerning;

    /// Empties every table in place, so the same instance can be refilled from disk.
    ///
    /// In PLACE because a hot reload must not invalidate the references already handed out: a
    /// CachedFont, a shaper and every proxy hold this object, and replacing it would mean finding
    /// them all.
    public void ClearForReload()
    {
        m_glyphs.Clear();
        m_kerning.Clear();
        m_familyName = string.Empty;
        m_pixelHeight = 0;
        m_metrics = FontMetrics.Default();
    }

    public void SetFamilyName(string name) => m_familyName = name;

    /// The font file's bytes, BORROWED: whoever sets them keeps them alive as long as this font.
    public void SetSourceData(byte[] bytes) => m_sourceData = bytes;

    public void SetMetrics(FontMetrics metrics) => m_metrics = metrics;

    public void SetPixelHeight(float pixelHeight) => m_pixelHeight = pixelHeight;

    public void SetGlyph(int codepoint, GlyphInfo info) => m_glyphs[codepoint] = info;

    public void SetKerning(int first, int second, float adjustment) =>
        m_kerning[PackPair(first, second)] = adjustment;

    // ---- IFont ----

    /// A codepoint the bake did not cover answers a DEFAULT glyph rather than failing: it has no
    /// advance and nothing to draw, which is what an unbaked character should contribute to a line
    /// of text.
    public GlyphInfo GetGlyphInfo(int codepoint) =>
        m_glyphs.TryGetValue(codepoint, out GlyphInfo info) ? info : default;

    public float GetKerning(int firstCodepoint, int secondCodepoint) =>
        m_kerning.TryGetValue(PackPair(firstCodepoint, secondCodepoint), out float adjustment)
            ? adjustment
            : 0;

    public bool HasGlyph(int codepoint) => m_glyphs.ContainsKey(codepoint);

    public float MeasureString(ReadOnlySpan<char> text)
    {
        float width = 0;
        int previous = 0;
        int i = 0;
        while (i < text.Length)
        {
            int codepoint = (int)DecodeCodepoint(text, ref i);

            // Kerning is between a pair, so it applies from the second glyph onward.
            if (previous != 0)
            {
                width += GetKerning(previous, codepoint);
            }

            width += GetGlyphInfo(codepoint).AdvanceWidth;
            previous = codepoint;
        }

        return width;
    }

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(outPositions);

        outPositions.Clear();

        float x = 0;
        int previous = 0;
        int index = 0;
        int i = 0;
        while (i < text.Length)
        {
            int codepoint = (int)DecodeCodepoint(text, ref i);
            GlyphInfo info = GetGlyphInfo(codepoint);
            if (previous != 0)
            {
                x += GetKerning(previous, codepoint);
            }

            GlyphPosition position = new GlyphPosition
            {
                Cluster = index,
                GlyphId = info.GlyphIndex,
                X = x,
                Y = 0,
                Advance = info.AdvanceWidth,
                GlyphInfo = info,
            };

            outPositions.Add(position);

            x += info.AdvanceWidth;
            previous = codepoint;
            index++;
        }

        return x;
    }

    /// The first codepoint in the high half, the second in the low.
    ///
    /// The second is masked through UNSIGNED before widening: a negative codepoint would otherwise
    /// sign extend across the whole key and collide with an unrelated pair.
    private static long PackPair(int first, int second) => ((long)first << 32) | (uint)second;
}
