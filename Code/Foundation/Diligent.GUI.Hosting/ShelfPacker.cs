using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.GUI;

// ShelfPacker: where the picture baker's atlas puts each picture on a page. Rows (shelves) across
// the page, each as tall as the first picture it took; a picture goes on the lowest shelf it fits
// that wastes the least height (at most a third more than it needs), else on a new shelf under the
// last. A page only fills: what goes leaves its place empty until the atlas packs its page anew
// (Reset), as a font atlas does. Pure arithmetic, no device.

/// A place on a page: its top left corner in pixels.
public readonly struct PackedPlace : IEquatable<PackedPlace>
{
    public PackedPlace(uint x, uint y)
    {
        X = x;
        Y = y;
    }

    public uint X { get; }

    public uint Y { get; }

    public static bool operator ==(PackedPlace left, PackedPlace right) => left.Equals(right);

    public static bool operator !=(PackedPlace left, PackedPlace right) => !left.Equals(right);

    public bool Equals(PackedPlace other) => (X == other.X) && (Y == other.Y);

    public override bool Equals(object? obj) => (obj is PackedPlace other) && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y);
}

public sealed class ShelfPacker
{
    private readonly List<Shelf> m_shelves = [];

    /// Under the last shelf.
    private uint m_top;

    private ulong m_area;

    public ShelfPacker(uint width, uint height)
    {
        Width = width;
        Height = height;
    }

    public uint Width { get; }

    public uint Height { get; }

    /// The pixels placed since the page was last emptied.
    public ulong AreaUsed => m_area;

    /// A place for `width` by `height` pixels (the caller's gutter included): its top left corner,
    /// or null when the page has no room left for it.
    public PackedPlace? Place(uint width, uint height)
    {
        if ((width == 0) || (height == 0) || (width > Width) || (height > Height))
        {
            return null;
        }

        int best = -1;
        for (int i = 0; i < m_shelves.Count; i++)
        {
            Shelf shelf = m_shelves[i];

            // Widened, so a tall picture's four thirds do not wrap.
            if ((shelf.Height >= height) && ((ulong)shelf.Height * 3 <= (ulong)height * 4)
                && ((ulong)shelf.Used + width <= Width)
                && ((best < 0) || (shelf.Height < m_shelves[best].Height)))
            {
                best = i;
            }
        }

        if (best < 0)
        {
            if ((ulong)m_top + height > Height)
            {
                return null;
            }

            m_shelves.Add(new Shelf(m_top, height));
            m_top += height;
            best = m_shelves.Count - 1;
        }

        // By reference, as the Beef's `ref` did: a shelf is a value and the one in the list is the
        // one that must learn what it took.
        ref Shelf taken = ref CollectionsMarshal.AsSpan(m_shelves)[best];
        PackedPlace at = new PackedPlace(taken.Used, taken.Top);
        taken.Used += width;
        m_area += (ulong)width * height;
        return at;
    }

    /// Empties the page: every place free again.
    public void Reset()
    {
        m_shelves.Clear();
        m_top = 0;
        m_area = 0;
    }

    private struct Shelf
    {
        public Shelf(uint top, uint height)
        {
            Top = top;
            Height = height;
            Used = 0;
        }

        public uint Top { get; }

        public uint Height { get; }

        /// Across, from the left.
        public uint Used { get; set; }
    }
}
