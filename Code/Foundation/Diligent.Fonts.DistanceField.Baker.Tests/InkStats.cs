using System;

namespace Diligent.Fonts.DistanceField.Baker.Tests;

/// Where the ink sits inside one glyph's cell.
///
/// A distance field cannot be checked texel against texel like a coverage bitmap, because what it
/// stores is a distance rather than an opacity. What CAN be checked is where the inside of the
/// glyph falls, and that is enough to catch the two mistakes that matter: a vertical flip, and a
/// reversed winding that turns the glyph into its own cutout.
internal struct InkStats
{
    public int CellWidth;
    public int CellHeight;

    /// Texels reading as inside the glyph.
    public int Total;
    public int TopHalf;
    public int BottomHalf;
    public int MinRow;
    public int MaxRow;
    public int MinColumn;
    public int MaxColumn;

    /// A texel is inside when the median of the three channels is past the midpoint. The MEDIAN,
    /// not any one channel: that is how a multi-channel field is decoded, and reading a single
    /// channel would report the sharp-corner data as ink.
    public static InkStats Analyze(IFontAtlas atlas, int codepoint)
    {
        InkStats stats = default;
        if (!atlas.TryGetRegion(atlas.GlyphFor(codepoint), out AtlasRegion region)
            || region.IsEmpty)
        {
            return stats;
        }

        stats.CellWidth = region.Width;
        stats.CellHeight = region.Height;
        stats.MinRow = stats.CellHeight;
        stats.MaxRow = -1;
        stats.MinColumn = stats.CellWidth;
        stats.MaxColumn = -1;

        Span<byte> pixels = atlas.PixelData;
        int atlasWidth = (int)atlas.Width;

        for (int row = 0; row < stats.CellHeight; row++)
        {
            for (int column = 0; column < stats.CellWidth; column++)
            {
                int index = (((region.Y + row) * atlasWidth) + region.X + column) * 4;
                if (Median(pixels[index], pixels[index + 1], pixels[index + 2]) <= 127)
                {
                    continue;
                }

                stats.Total++;
                if (row < (stats.CellHeight / 2))
                {
                    stats.TopHalf++;
                }
                else
                {
                    stats.BottomHalf++;
                }

                stats.MinRow = System.Math.Min(stats.MinRow, row);
                stats.MaxRow = System.Math.Max(stats.MaxRow, row);
                stats.MinColumn = System.Math.Min(stats.MinColumn, column);
                stats.MaxColumn = System.Math.Max(stats.MaxColumn, column);
            }
        }

        return stats;
    }

    /// Texels in the SOFT band, neither clearly inside nor clearly outside.
    ///
    /// This is what the range controls: the field falls from outside to inside over roughly
    /// `pxRange` texels, and that ramp is what the shader antialiases with. A field whose range
    /// is wrong still has the right interior, so only the width of this band shows it.
    public static int CountTransitionTexels(IFontAtlas atlas, int codepoint)
    {
        if (!atlas.TryGetRegion(atlas.GlyphFor(codepoint), out AtlasRegion region)
            || region.IsEmpty)
        {
            return 0;
        }

        Span<byte> pixels = atlas.PixelData;
        int atlasWidth = (int)atlas.Width;
        int band = 0;

        for (int row = 0; row < region.Height; row++)
        {
            for (int column = 0; column < region.Width; column++)
            {
                int index = (((region.Y + row) * atlasWidth) + region.X + column) * 4;
                int median = Median(pixels[index], pixels[index + 1], pixels[index + 2]);
                if ((median > 64) && (median < 192))
                {
                    band++;
                }
            }
        }

        return band;
    }

    public static int Median(int a, int b, int c)
        => System.Math.Max(System.Math.Min(a, b), System.Math.Min(System.Math.Max(a, b), c));
}
