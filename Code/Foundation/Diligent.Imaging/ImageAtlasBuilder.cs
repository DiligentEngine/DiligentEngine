using System;
using System.Collections.Generic;

namespace Diligent.Imaging;

/// Packs several images into one atlas texture, by shelf packing.
///
/// Shelf packing rather than anything cleverer: entry counts here are small, the images are
/// sorted tallest first so the shelves stay tight, and the space wasted at the end of a row costs
/// far less than a better packer's complexity would.
///
/// The images being packed are NOT owned; the caller keeps them alive until Build.
public sealed class ImageAtlasBuilder
{
    private readonly List<AtlasEntry> m_entries = [];
    private readonly Dictionary<string, RectI> m_regions = new Dictionary<string, RectI>(
        StringComparer.Ordinal);

    private readonly uint m_minSize;
    private readonly uint m_maxSize;
    private readonly uint m_padding;
    private Image? m_atlas;
    private bool m_built;

    /// Sizes are rounded up to powers of two, since that is what a texture wants. Padding is the
    /// gap between packed images, which stops a sampler bleeding one into the next.
    public ImageAtlasBuilder(uint minSize = 256, uint maxSize = 4096, uint padding = 1)
    {
        m_minSize = NextPowerOfTwo(minSize);
        m_maxSize = NextPowerOfTwo(maxSize);
        m_padding = padding;
    }

    /// The built atlas, or null until Build has succeeded. THE BUILDER OWNS it.
    public Image? Atlas => m_built ? m_atlas : null;

    public int EntryCount => m_entries.Count;

    /// Adds an image to pack under a name. The image is NOT owned.
    public void AddImage(string name, ImageData? image)
    {
        if (image is null)
        {
            return;
        }

        m_entries.Add(new AtlasEntry { Name = name, Image = image });
    }

    /// The pixel space region of a packed image, or false when there is no such name.
    public bool GetRegion(string name, out RectI region) => m_regions.TryGetValue(name, out region);

    /// Packs everything added into one RGBA8 atlas, growing the atlas until it fits.
    public bool Build()
    {
        if (m_entries.Count == 0)
        {
            // A one pixel transparent atlas rather than nothing, so a consumer that binds the
            // result unconditionally still has something valid to bind.
            m_atlas = new Image(1, 1, PixelFormat.RGBA8);
            m_built = true;
            return true;
        }

        SortByHeightDescending();

        for (uint size = m_minSize; size <= m_maxSize; size *= 2)
        {
            if (TryPack(size, size))
            {
                m_built = true;
                return true;
            }
        }

        // It does not fit even at the largest size allowed, which is a real answer: the caller has
        // to split the atlas or raise the limit.
        return false;
    }

    /// Wrapping arithmetic on purpose: a zero input decrements to all ones, the shifts fill it,
    /// and the increment wraps back to zero before the clamp lifts it to one. Plain arithmetic
    /// would trap at both ends, so the block says unchecked at the site rather than relying on the
    /// project's default.
    private static uint NextPowerOfTwo(uint value)
    {
        unchecked
        {
            uint n = value - 1;
            n |= n >> 1;
            n |= n >> 2;
            n |= n >> 4;
            n |= n >> 8;
            n |= n >> 16;
            n += 1;
            return (n > 1) ? n : 1;
        }
    }

    /// Tallest first, so each shelf holds images of a similar height and little is wasted above
    /// the short ones.
    ///
    /// The Beef's insertion sort, kept rather than handed to List.Sort: it is stable, so two
    /// images of the same height keep the order they were added in, and the packing is therefore
    /// the same every run. List.Sort is unstable.
    private void SortByHeightDescending()
    {
        for (int i = 1; i < m_entries.Count; i++)
        {
            AtlasEntry key = m_entries[i];
            uint keyHeight = key.Image.Height;
            int j = i;
            while ((j > 0) && (m_entries[j - 1].Image.Height < keyHeight))
            {
                m_entries[j] = m_entries[j - 1];
                j--;
            }

            m_entries[j] = key;
        }
    }

    private bool TryPack(uint atlasWidth, uint atlasHeight)
    {
        m_regions.Clear();

        uint x = m_padding;
        uint y = m_padding;
        uint rowHeight = 0;

        foreach (AtlasEntry entry in m_entries)
        {
            uint width = entry.Image.Width;
            uint height = entry.Image.Height;

            // Past the right edge, so start a new shelf.
            if (x + width + m_padding > atlasWidth)
            {
                x = m_padding;
                y += rowHeight + m_padding;
                rowHeight = 0;
            }

            if (y + height + m_padding > atlasHeight)
            {
                return false;
            }

            m_regions[entry.Name] = new RectI((int)x, (int)y, (int)width, (int)height);

            x += width + m_padding;
            if (height > rowHeight)
            {
                rowHeight = height;
            }
        }

        m_atlas = new Image(atlasWidth, atlasHeight, PixelFormat.RGBA8);

        foreach (AtlasEntry entry in m_entries)
        {
            if (!GetRegion(entry.Name, out RectI region))
            {
                continue;
            }

            // Only RGBA8 sources are copied. Converting is not the packer's decision to make, and
            // copying another format's bytes raw would garble it.
            if (entry.Image.Format != PixelFormat.RGBA8)
            {
                continue;
            }

            ReadOnlySpan<byte> source = entry.Image.PixelData;
            int sourceStride = (int)entry.Image.Width * 4;
            int destinationStride = (int)atlasWidth * 4;
            Span<byte> destination = m_atlas.PixelData;

            for (uint row = 0; row < entry.Image.Height; row++)
            {
                int sourceOffset = (int)row * sourceStride;
                int destinationOffset = ((region.Y + (int)row) * destinationStride)
                    + (region.X * 4);

                if ((sourceOffset + sourceStride <= source.Length)
                    && (destinationOffset + sourceStride <= destination.Length))
                {
                    source.Slice(sourceOffset, sourceStride)
                        .CopyTo(destination.Slice(destinationOffset, sourceStride));
                }
            }
        }

        return true;
    }
}
