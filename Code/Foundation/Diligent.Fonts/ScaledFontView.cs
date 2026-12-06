using System;
using System.Collections.Generic;
using static Diligent.Fonts.TextUtil;

namespace Diligent.Fonts;

/// A base font seen at a different size.
///
/// Everything in screen space (metrics, advances, kerning, glyph boxes) multiplies by the
/// requested size over the baked size; the atlas is untouched. This is what makes ONE distance
/// field bake serve every size in a UI: the field resamples cleanly, so a service answers a
/// request for 12px out of a 48px bake by handing back a view rather than the raw 48px tables,
/// which would draw 48px shaped glyphs at 12px positions.
///
/// BORROWS the base, which the service owns and guarantees outlives the view.
public sealed class ScaledFontView : IFont
{
    private readonly IFont m_base;
    private readonly float m_pixelHeight;
    private readonly float m_scale;

    public ScaledFontView(IFont baseFont, float pixelHeight)
    {
        m_base = baseFont;
        m_pixelHeight = pixelHeight;

        // A base with no size of its own cannot be scaled against, so it passes through.
        m_scale = (baseFont.PixelHeight > 0.0f) ? (pixelHeight / baseFont.PixelHeight) : 1.0f;
    }

    public float Scale => m_scale;

    public uint BackendTypeId => m_base.BackendTypeId;

    public string FamilyName => m_base.FamilyName;

    public Span<byte> SourceData => m_base.SourceData;

    public float PixelHeight => m_pixelHeight;

    public FontMetrics Metrics
    {
        get
        {
            FontMetrics b = m_base.Metrics;
            return new FontMetrics(b.Ascent * m_scale, b.Descent * m_scale, b.LineGap * m_scale,
                m_pixelHeight, b.Scale * m_scale);
        }
    }

    public GlyphInfo GetGlyphInfo(int codepoint)
    {
        GlyphInfo info = m_base.GetGlyphInfo(codepoint);
        info.AdvanceWidth *= m_scale;
        info.LeftSideBearing *= m_scale;
        info.BoundingBox.X *= m_scale;
        info.BoundingBox.Y *= m_scale;
        info.BoundingBox.Width *= m_scale;
        info.BoundingBox.Height *= m_scale;
        return info;
    }

    public float GetKerning(int firstCodepoint, int secondCodepoint) =>
        m_base.GetKerning(firstCodepoint, secondCodepoint) * m_scale;

    public bool HasGlyph(int codepoint) => m_base.HasGlyph(codepoint);

    public float MeasureString(ReadOnlySpan<char> text) => m_base.MeasureString(text) * m_scale;

    /// Laid out in the VIEW's space rather than scaled afterwards, so the advances and the kerning
    /// that place each glyph are the scaled ones throughout.
    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
    {
        outPositions.Clear();
        float x = 0.0f;
        int previousCodepoint = 0;
        int index = 0;
        int i = 0;
        while (i < text.Length)
        {
            int codepoint = (int)DecodeCodepoint(text, ref i);
            GlyphInfo info = GetGlyphInfo(codepoint);
            if (previousCodepoint != 0)
            {
                x += GetKerning(previousCodepoint, codepoint);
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
            previousCodepoint = codepoint;
            index++;
        }

        return x;
    }
}
