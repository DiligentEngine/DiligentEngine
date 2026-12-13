using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using static Diligent.Core.Math;

namespace Terrain;

/// The editable terrain splat weights: the TOP FOUR blend model.
///
/// Two equal sized rasters over the terrain's zero to one footprint hold, per texel, up to
/// four (palette index, weight) pairs. A slot is unused exactly when its weight is zero, and
/// the BASE layer implicitly owns whatever the weights do not: an all zero raster is a valid
/// pure base surface by construction, so nothing needs seeding.
///
/// This is the CPU SOURCE OF TRUTH, the way the heightfield is. The GPU textures are derived
/// from it and keyed by identity and version.
public sealed class SplatWeights
{
    /// Layers blended per TEXEL.
    ///
    /// The palette itself is unbounded up to what an eight bit index holds, which is 256:
    /// exactly the minimum array layer count the graphics API guarantees. Do not widen the
    /// index without checking that limit.
    public const uint SlotCount = 4;

    private static long s_nextUid;

    /// Four palette indices per texel, row major.
    private readonly List<byte> m_indices = [];

    /// Four weights per texel, row major, summing to at most 255.
    private readonly List<byte> m_weights = [];

    private readonly int m_width;
    private readonly int m_height;
    private ulong m_version = 1;

    public SplatWeights()
    {
    }

    /// An all zero pair of rasters, which is pure BASE everywhere.
    public SplatWeights(int width, int height)
    {
        m_width = width;
        m_height = height;

        int bytes = width * height * (int)SlotCount;
        Resize(m_indices, bytes);
        Resize(m_weights, bytes);
    }

    /// Unique per INSTANCE. A GPU cache keys on this and the version, never on the
    /// reference: a freed raster's address can come back as a fresh one at an equal version.
    public ulong Uid { get; } = NextUid();

    public bool IsEmpty => (m_width <= 0) || (m_height <= 0);

    public int Width => m_width;

    public int Height => m_height;

    /// A monotonic edit generation, starting at one. Bumped after a paint so the GPU splat
    /// textures re-upload.
    public ulong Version => m_version;

    public Span<byte> Indices => CollectionsMarshal.AsSpan(m_indices);

    public Span<byte> Weights => CollectionsMarshal.AsSpan(m_weights);

    public static ulong NextUid() => (ulong)Interlocked.Increment(ref s_nextUid);

    public void BumpVersion() => m_version++;

    /// The texel clamped, slot masked accessors. A slot means something only when its weight
    /// is above zero.
    public byte SlotIndex(int x, int y, uint slot) => m_indices[TexelOffset(x, y) + (int)(slot & 3)];

    public byte SlotWeight(int x, int y, uint slot) => m_weights[TexelOffset(x, y) + (int)(slot & 3)];

    /// What this texel gives a PALETTE layer, or zero when no slot holds it.
    public byte WeightOfLayer(int x, int y, uint paletteIndex)
    {
        int at = TexelOffset(x, y);
        for (int k = 0; k < (int)SlotCount; k++)
        {
            if ((m_weights[at + k] > 0) && (m_indices[at + k] == paletteIndex))
            {
                return m_weights[at + k];
            }
        }

        return 0;
    }

    /// The implicit BASE weight at a texel, which is whatever the slots left over.
    public byte BaseWeight(int x, int y)
    {
        int at = TexelOffset(x, y);
        int sum = 0;
        for (int k = 0; k < (int)SlotCount; k++)
        {
            sum += m_weights[at + k];
        }

        return (byte)((sum >= 255) ? 0 : (255 - sum));
    }

    /// Where a texel's four slots begin, with the coordinates clamped into the raster.
    public int TexelOffset(int x, int y)
    {
        int cx = Clamp(x, 0, m_width - 1);
        int cy = Clamp(y, 0, m_height - 1);
        return ((cy * m_width) + cx) * (int)SlotCount;
    }

    /// The Beef's List.Resize: grow with zeroes.
    private static void Resize(List<byte> list, int count)
    {
        list.Capacity = count;
        while (list.Count < count)
        {
            list.Add(0);
        }
    }
}
