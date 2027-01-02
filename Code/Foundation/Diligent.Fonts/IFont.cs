namespace Diligent.Fonts;

using System;
using System.Collections.Generic;

/// A font that has been loaded and can answer questions about its glyphs.
///
/// An interface, where the Beef wrote an abstract class so that CachedFont's delete could dispatch
/// through a destructor. Disposal dispatches through IDisposable here, so the name is honest; a
/// font that holds unmanaged memory implements that too and CachedFont disposes what it owns.
public interface IFont
{
    /// A backend's own type tag, for recovering a concrete font without reflection.
    ///
    /// A baker is usually paired with one parser and needs its parser's concrete font type back.
    /// Comparing a tag is what stands in for a cast; zero means the backend did not claim one, so
    /// a baker matching on zero would match everything and must not.
    uint BackendTypeId => 0;

    string FamilyName { get; }

    /// The font file's bytes (TTF/OTF), for a shaper that reads its tables; empty when the font
    /// has none (a hand-built table). Borrowed from the font.
    Span<byte> SourceData { get; }

    FontMetrics Metrics { get; }

    /// The size of the font's em square in pixels, which is what CSS's font-size sizes; a line
    /// is taller, by the font's ascent, descent and line gap.
    float PixelHeight { get; }

    /// The glyph for a codepoint the font does not have is the MISSING glyph, not a failure: text
    /// renders with a visible box rather than silently losing characters.
    GlyphInfo GetGlyphInfo(int codepoint);

    float GetKerning(int firstCodepoint, int secondCodepoint);

    bool HasGlyph(int codepoint);

    float MeasureString(ReadOnlySpan<char> text);

    /// Measures AND lays out, so a caller that needs both does not walk the string twice.
    float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions);
}
