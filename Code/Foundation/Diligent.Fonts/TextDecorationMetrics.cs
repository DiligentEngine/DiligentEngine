using Diligent.Core;

namespace Diligent.Fonts;

/// Where to draw an underline or a strikethrough, and how thick.
[NoAlloc]
public struct TextDecorationMetrics
{
    public float UnderlinePosition;
    public float UnderlineThickness;
    public float StrikethroughPosition;
    public float StrikethroughThickness;

    /// The Beef gave the two thicknesses a field initialiser of 1, which its parameterless
    /// constructor repeated. A C# `default` runs no constructor, so the thicknesses are stated at
    /// every entry point that makes one instead: here, and in <see cref="FromFontMetrics"/>.
    public TextDecorationMetrics()
    {
        UnderlinePosition = 0.0f;
        UnderlineThickness = 1.0f;
        StrikethroughPosition = 0.0f;
        StrikethroughThickness = 1.0f;
    }

    public TextDecorationMetrics(float underlinePosition, float underlineThickness,
        float strikethroughPosition, float strikethroughThickness)
    {
        UnderlinePosition = underlinePosition;
        UnderlineThickness = underlineThickness;
        StrikethroughPosition = strikethroughPosition;
        StrikethroughThickness = strikethroughThickness;
    }

    /// Decorations derived from the size, for a font that does not carry its own.
    ///
    /// A thickness of at least one pixel, because a hairline that rounds to zero is a decoration
    /// that disappears at small sizes.
    ///
    /// The strikethrough is placed from the ASCENT rather than from the pixel height, so it sits
    /// across the middle of the letters rather than across the middle of the line box; it comes
    /// out negative because up is negative from the baseline.
    public static TextDecorationMetrics FromFontMetrics(float ascent, float pixelHeight)
    {
        float underlinePos = pixelHeight * 0.12f;
        float thickness = (pixelHeight * 0.05f > 1.0f) ? (pixelHeight * 0.05f) : 1.0f;
        float strikePos = -ascent * 0.35f;
        return new TextDecorationMetrics(underlinePos, thickness, strikePos, thickness);
    }
}
