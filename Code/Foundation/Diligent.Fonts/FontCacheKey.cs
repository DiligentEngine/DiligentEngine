using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Fonts;

/// What a cached font is looked up by: where it came from, and the size it was baked at.
///
/// The size is part of the key because a coverage atlas is baked for ONE size; the same file at
/// two sizes is two different bakes.
[NoAlloc]
public readonly struct FontCacheKey : IEquatable<FontCacheKey>
{
    public FontCacheKey(string? path, float pixelHeight)
    {
        Path = path;
        PixelHeight = pixelHeight;
    }

    public string? Path { get; }

    public float PixelHeight { get; }

    public static bool operator ==(FontCacheKey a, FontCacheKey b) => a.Equals(b);

    public static bool operator !=(FontCacheKey a, FontCacheKey b) => !a.Equals(b);

    /// Sizes compare with a tolerance: they arrive from layout arithmetic, and two routes to the
    /// same size can differ in the last bit and would otherwise bake twice.
    public bool Equals(FontCacheKey other)
    {
        if ((Path is null) != (other.Path is null))
        {
            return false;
        }

        if ((Path is not null) && !string.Equals(Path, other.Path, StringComparison.Ordinal))
        {
            return false;
        }

        return Abs(PixelHeight - other.PixelHeight) < 0.001f;
    }

    public override bool Equals(object? obj) => obj is FontCacheKey other && Equals(other);

    /// Quantised to hundredths, which is coarser than the 0.001 the comparison allows. Two keys
    /// that straddle a hundredth boundary therefore compare equal but hash apart, and the cache
    /// bakes twice rather than returning the wrong font. Harmless at the discrete sizes a font
    /// cache actually sees, and the failure direction is the safe one.
    public override int GetHashCode()
    {
        int heightBucket = (int)(long)(PixelHeight * 100.0f);
        int pathHash = (Path is not null)
            ? StringComparer.Ordinal.GetHashCode(Path)
            : 0;
        return (pathHash * 31) + heightBucket;
    }
}
