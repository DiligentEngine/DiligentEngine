using System;
using System.Collections.Generic;

namespace Diligent.Fonts.Tests;

/// A font with fixed answers, so the views and the utilities can be tested without a rasteriser.
///
/// One glyph shape for every codepoint: advance 20, left side bearing 2, box (1,2,3,4), and a
/// kerning pair of -1.5. Baked at 32 pixels, which is what the scaled views scale from.
public class StubFont : IFont
{
    public string FamilyName => "Stub";

    public Span<byte> SourceData => default;

    /// Virtual so ZeroSizeFont can say it has none. The Beef got that from overriding an abstract
    /// class's property; a C# interface implementation is not virtual unless it says so.
    public virtual float PixelHeight => 32.0f;

    public FontMetrics Metrics => new FontMetrics(24.0f, -8.0f, 4.0f, 32.0f, 1.0f);

    public GlyphInfo GetGlyphInfo(int codepoint)
    {
        GlyphInfo info = default;
        info.Codepoint = codepoint;
        info.GlyphIndex = 1;
        info.AdvanceWidth = 20.0f;
        info.LeftSideBearing = 2.0f;
        info.BoundingBox = new FontRect(1.0f, 2.0f, 3.0f, 4.0f);
        return info;
    }

    public float GetKerning(int firstCodepoint, int secondCodepoint) => -1.5f;

    /// Virtual for the same reason PixelHeight is: a test font that covers only part of
    /// Unicode drives the font itemisation.
    public virtual bool HasGlyph(int codepoint) => true;

    /// Twenty per CODE UNIT, so a measurement is trivially predictable from the length. The Beef
    /// said twenty per byte, its strings being UTF-8.
    public float MeasureString(ReadOnlySpan<char> text) => text.Length * 20.0f;

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
    {
        outPositions.Clear();
        return MeasureString(text);
    }
}
