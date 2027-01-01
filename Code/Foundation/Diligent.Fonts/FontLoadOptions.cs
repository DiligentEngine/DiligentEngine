using Diligent.Core;

namespace Diligent.Fonts;

/// What to load a font as: the size, the codepoint range to bake, and the atlas to bake into.
///
/// The range matters as much as the size. An atlas holds what was asked for and nothing else, so
/// a range that misses the text produces a page of missing glyph boxes rather than a load
/// failure.
[NoAlloc]
public struct FontLoadOptions
{
    /// The em square's size in pixels, as CSS's font-size.
    public float PixelHeight;

    /// Space.
    public int FirstCodepoint;

    /// Tilde: the printable ASCII range.
    public int LastCodepoint;

    public uint AtlasWidth;

    public uint AtlasHeight;

    /// Rasterise larger and downsample, which is what keeps small text from looking chunky.
    public byte OversampleX;

    public byte OversampleY;

    /// Blank texels around each glyph, so a linear sample near an edge does not pick up its
    /// neighbour.
    public byte Padding;

    public AtlasMode AtlasMode;

    /// A distance-field atlas's spread, in texels of the bake: the field reads half of it either
    /// side of an edge, so text effects (VG TextEffects) reach that far out. Wider costs precision
    /// in the 8-bit field, and atlas space in the padding it takes.
    public float DistanceFieldRange;

    /// Every default the Beef stated in field initialisers. A C# `default` runs no constructor, so
    /// these options are always asked for as `new FontLoadOptions()` or
    /// <see cref="Default"/>; a default struct would bake a zero sized atlas of nothing.
    public FontLoadOptions()
    {
        PixelHeight = 32.0f;
        FirstCodepoint = 32;
        LastCodepoint = 126;
        AtlasWidth = 512;
        AtlasHeight = 512;
        OversampleX = 2;
        OversampleY = 2;
        Padding = 2;
        AtlasMode = AtlasMode.Coverage;
        DistanceFieldRange = 4.0f;
    }

    /// Inclusive of both ends, so the default ASCII range is 95 characters and not 94.
    public readonly int CharacterCount => LastCodepoint - FirstCodepoint + 1;

    public static FontLoadOptions Default() => new FontLoadOptions();

    /// Latin-1 rather than ASCII, in a bigger atlas to hold it.
    public static FontLoadOptions ExtendedLatin()
    {
        FontLoadOptions o = new FontLoadOptions
        {
            LastCodepoint = 255,
            AtlasWidth = 1024,
            AtlasHeight = 1024,
        };

        return o;
    }

    /// Small text, which needs far less atlas.
    public static FontLoadOptions Small()
    {
        FontLoadOptions o = new FontLoadOptions
        {
            PixelHeight = 16.0f,
            AtlasWidth = 256,
            AtlasHeight = 256,
        };

        return o;
    }

    public static FontLoadOptions Large()
    {
        FontLoadOptions o = new FontLoadOptions
        {
            PixelHeight = 64.0f,
            AtlasWidth = 1024,
            AtlasHeight = 1024,
        };

        return o;
    }

    /// A distance field atlas: baked once and sampled crisp at any scale.
    ///
    /// No oversampling, because the field is analytic rather than rasterised, and wider padding to
    /// hold the distance spread.
    public static FontLoadOptions DistanceField()
    {
        FontLoadOptions o = new FontLoadOptions
        {
            AtlasMode = AtlasMode.DistanceField,
            OversampleX = 1,
            OversampleY = 1,
            Padding = 4,
        };

        return o;
    }
}
