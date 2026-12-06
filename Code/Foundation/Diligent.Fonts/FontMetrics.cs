using Diligent.Core;

namespace Diligent.Fonts;

/// A whole font's metrics at one pixel size.
[NoAlloc]
public struct FontMetrics
{
    /// Above the baseline, positive.
    public float Ascent;

    /// Below the baseline, and NEGATIVE, following the font formats.
    public float Descent;

    /// The designer's extra leading between lines, on top of the ascent and descent.
    public float LineGap;

    /// Derived, never passed in: ascent minus descent plus gap. Descent being negative is why
    /// this SUBTRACTS it.
    public float LineHeight;

    public float PixelHeight;

    /// Font units to pixels at this size.
    public float Scale;

    public TextDecorationMetrics Decorations;

    /// A scale of 1 rather than 0, which would collapse every glyph, and decorations with a
    /// thickness. The Beef said this in field initialisers as well as here; a C# `default` runs no
    /// constructor, so <see cref="Default"/> is the way to ask for it.
    public FontMetrics()
    {
        Ascent = 0.0f;
        Descent = 0.0f;
        LineGap = 0.0f;
        LineHeight = 0.0f;
        PixelHeight = 0.0f;
        Scale = 1.0f;
        Decorations = new TextDecorationMetrics();
    }

    public FontMetrics(float ascent, float descent, float lineGap, float pixelHeight, float scale)
    {
        Ascent = ascent;
        Descent = descent;
        LineGap = lineGap;
        LineHeight = ascent - descent + lineGap;
        PixelHeight = pixelHeight;
        Scale = scale;
        Decorations = TextDecorationMetrics.FromFontMetrics(ascent, pixelHeight);
    }

    /// For a font that carries its own decoration metrics rather than derived ones.
    public FontMetrics(float ascent, float descent, float lineGap, float pixelHeight, float scale,
        TextDecorationMetrics decorations)
    {
        Ascent = ascent;
        Descent = descent;
        LineGap = lineGap;
        LineHeight = ascent - descent + lineGap;
        PixelHeight = pixelHeight;
        Scale = scale;
        Decorations = decorations;
    }

    public static FontMetrics Default() => new FontMetrics(0, 0, 0, 0, 1.0f);
}
