using System;
using Diligent.Core;

namespace Diligent.VG;

/// Effects drawn under text (VGContext.SetTextEffects), in the text's own pixels: a shadow, then a
/// glow, then an outline, then the glyphs. The glow and the outline, and a shadow's blur, read a
/// distance-field font's true distance; a coverage font draws a shadow's offset copy only. They
/// reach as far past the edge as the field holds: half the atlas's distance range, in its bake's
/// pixels (2 px for the default 4-texel range at the bake size), and what asks for more is scaled
/// down to fit.
[NoAlloc]
public struct TextEffects : IEquatable<TextEffects>
{
    /// Pixels past the edge; 0 for none.
    public float OutlineWidth;

    public Color OutlineColor;

    /// The shadow's offset from the text, in pixels.
    public Float2 ShadowOffset;

    /// The width of the shadow's soft edge, in pixels; 0 for hard.
    public float ShadowBlur;

    /// Transparent: no shadow.
    public Color ShadowColor;

    /// How far the glow fades out past the edge; 0 for none.
    public float GlowRadius;

    public Color GlowColor;

    /// No effects, but with the colours the Beef's field initialisers gave them: opaque black for
    /// an outline and opaque white for a glow, so turning one on by setting its width alone draws
    /// what it did there. C# runs no constructor for `default`, where both would be transparent.
    public TextEffects()
    {
        OutlineWidth = 0.0f;
        OutlineColor = new Color(0.0f, 0.0f, 0.0f, 1.0f);
        ShadowOffset = Float2.Zero;
        ShadowBlur = 0.0f;
        ShadowColor = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        GlowRadius = 0.0f;
        GlowColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);
    }

    public readonly bool HasOutline => (OutlineWidth > 0.0f) && (OutlineColor.A > 0.0f);

    public readonly bool HasShadow => (ShadowColor.A > 0.0f)
        && ((ShadowOffset.X != 0.0f) || (ShadowOffset.Y != 0.0f) || (ShadowBlur > 0.0f));

    public readonly bool HasGlow => (GlowRadius > 0.0f) && (GlowColor.A > 0.0f);

    public readonly bool Any => HasOutline || HasShadow || HasGlow;

    public static bool operator ==(TextEffects a, TextEffects b) => a.Equals(b);

    /// The Beef declared only `==`, which Beef derives the other from. C# wants both said.
    public static bool operator !=(TextEffects a, TextEffects b) => !a.Equals(b);

    public readonly bool Equals(TextEffects other) =>
        (OutlineWidth == other.OutlineWidth) && (OutlineColor == other.OutlineColor)
        && (ShadowOffset == other.ShadowOffset) && (ShadowBlur == other.ShadowBlur)
        && (ShadowColor == other.ShadowColor) && (GlowRadius == other.GlowRadius)
        && (GlowColor == other.GlowColor);

    public override readonly bool Equals(object? obj) => obj is TextEffects other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(OutlineWidth, OutlineColor,
        ShadowOffset, ShadowBlur, ShadowColor, GlowRadius, GlowColor);
}
