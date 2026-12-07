using System;
using System.Collections.Generic;

namespace Diligent.Fonts.DistanceField.Baker;

/// A shelf packer: cells go left to right along a row, and a new row starts below the tallest
/// cell of the last one.
///
/// A GUTTER is left between cells. The atlas starts zeroed, which reads as fully outside the
/// glyph, so the gutter guarantees that bilinear sampling at a cell's UV edge blends into empty
/// space rather than into the neighbour. Without it, magnified text shows flickering seams where
/// one glyph's field bleeds into the next.
internal struct RowPacker
{
    public const uint CellGutter = 2;

    private uint m_cursorX;
    private uint m_cursorY;
    private uint m_rowHeight;

    public RowPacker(uint atlasWidth, uint atlasHeight)
    {
        AtlasWidth = atlasWidth;
        AtlasHeight = atlasHeight;
        m_cursorX = 0;
        m_cursorY = 0;
        m_rowHeight = 0;
        UsedWidth = 0;
        UsedHeight = 0;
    }

    public uint AtlasWidth { get; }

    public uint AtlasHeight { get; }

    /// The extent the packed cells reach, which is the atlas the cells actually need.
    public uint UsedWidth { get; private set; }

    public uint UsedHeight { get; private set; }

    /// Places a cell, or returns false when the atlas is full or the cell is wider than it.
    ///
    /// Deterministic: the same sequence of sizes always lands in the same places, which is what
    /// lets the expensive field generation run out of order afterwards without moving anything.
    public bool TryPack(uint width, uint height, out uint x, out uint y)
    {
        x = 0;
        y = 0;

        if ((m_cursorX + width) > AtlasWidth)
        {
            m_cursorX = 0;
            m_cursorY += m_rowHeight + CellGutter;
            m_rowHeight = 0;
        }

        if ((width > AtlasWidth) || ((m_cursorY + height) > AtlasHeight))
        {
            return false;
        }

        x = m_cursorX;
        y = m_cursorY;
        m_cursorX += width + CellGutter;
        if (height > m_rowHeight)
        {
            m_rowHeight = height;
        }

        UsedWidth = System.Math.Max(UsedWidth, x + width);
        UsedHeight = System.Math.Max(UsedHeight, y + height);
        return true;
    }
}

/// Sizing an atlas to its cells: the asset's atlas size is a maximum, and a Latin set at 48 px
/// needs a fraction of 1024 x 1024, every texel of which ships.
internal static class AtlasSizing
{
    /// Atlas sides are rounded up to this, so the atlas stays block compressible (4x4 blocks).
    public const uint SideMultiple = 4;

    /// The narrowest width tried.
    public const uint SmallestTriedWidth = 64;

    public static uint RoundUp(uint value, uint multiple) => (value + multiple - 1) / multiple * multiple;

    /// Packs every cell, in order, into an atlas `width` wide and at most `maxHeight` tall: each
    /// cell's place (when `outPositions` is given, one per cell) and the atlas size the cells
    /// need, rounded up to SideMultiple. False if they do not all fit.
    public static bool PackAll(ReadOnlySpan<(uint Width, uint Height)> cells, uint width,
        uint maxHeight, List<(uint X, uint Y)>? outPositions, out uint outWidth,
        out uint outHeight)
    {
        outWidth = 0;
        outHeight = 0;
        RowPacker packer = new RowPacker(width, maxHeight);
        foreach ((uint Width, uint Height) cell in cells)
        {
            if (!packer.TryPack(cell.Width, cell.Height, out uint x, out uint y))
            {
                return false;
            }

            outPositions?.Add((x, y));
        }

        outWidth = RoundUp(packer.UsedWidth, SideMultiple);
        outHeight = RoundUp(packer.UsedHeight, SideMultiple);
        return (outWidth <= width) && (outHeight <= maxHeight);
    }

    /// The width (at most `maxWidth`) whose packing needs the smallest atlas, the squarer one on
    /// a tie: powers of two from SmallestTriedWidth, then the maximum itself. The packing is
    /// metrics only, so trying several widths costs nothing beside the field generation. False if
    /// the cells do not fit at all.
    public static bool ChooseWidth(ReadOnlySpan<(uint Width, uint Height)> cells, uint maxWidth,
        uint maxHeight, out uint outWidth)
    {
        outWidth = 0;
        ulong bestArea = 0;
        uint bestSkew = 0;
        bool found = false;
        for (uint width = SmallestTriedWidth; ; width *= 2)
        {
            uint tried = System.Math.Min(width, maxWidth);
            if (PackAll(cells, tried, maxHeight, null, out uint w, out uint h))
            {
                ulong area = (ulong)w * h;
                uint skew = (w > h) ? (w - h) : (h - w);
                if (!found || (area < bestArea) || ((area == bestArea) && (skew < bestSkew)))
                {
                    found = true;
                    bestArea = area;
                    bestSkew = skew;
                    outWidth = tried;
                }
            }

            if (tried >= maxWidth)
            {
                break;
            }
        }

        return found;
    }
}
