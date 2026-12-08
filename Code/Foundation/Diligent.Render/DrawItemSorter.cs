using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Render;

/// Sorting a view's draw list by its keys, and a mesh scene batch's visible members by theirs.
public static class DrawItemSorter
{
    /// A least significant digit radix sort, ascending, in eight passes of eight bits.
    ///
    /// Linear and STABLE, which matters: two draws with equal keys keep the order extraction gave
    /// them, so a frame does not flicker between two orderings of the same scene. The scratch
    /// buffer is the caller's and is reused between frames rather than allocated per frame; what it
    /// holds afterwards is not defined.
    public static void RadixSortDrawItems(List<DrawItem> items, List<DrawItem> scratch)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(scratch);

        int count = items.Count;
        if (count < 2)
        {
            return;
        }

        CollectionsMarshal.SetCount(scratch, count);

        Span<DrawItem> source = CollectionsMarshal.AsSpan(items);
        Span<DrawItem> destination = CollectionsMarshal.AsSpan(scratch);

        Span<int> counts = stackalloc int[256];
        for (int shift = 0; shift < 64; shift += 8)
        {
            counts.Clear();
            for (int i = 0; i < count; i++)
            {
                counts[(int)((source[i].Key >> shift) & 0xFF)]++;
            }

            int total = 0;
            for (int bucket = 0; bucket < 256; bucket++)
            {
                int inBucket = counts[bucket];
                counts[bucket] = total;
                total += inBucket;
            }

            for (int i = 0; i < count; i++)
            {
                int bucket = (int)((source[i].Key >> shift) & 0xFF);
                destination[counts[bucket]++] = source[i];
            }

            Span<DrawItem> swap = source;
            source = destination;
            destination = swap;
        }

        // Eight passes is an even number, so the result is back in the caller's list and there is
        // nothing to copy.
    }

    /// A mesh scene batch's visible member, as MeshRenderer groups it: its level of detail in the
    /// top byte, its view depth below that (24 bits, MemberDepthBits; nought when not sorted by
    /// depth), and its index among the batch's members in the low half. Sorted ascending, a
    /// batch's members come by level and, within a level, nearest first.
    public static ulong MemberKey(uint level, uint member, uint depthBits = 0) =>
        ((ulong)level << 56) | ((ulong)(depthBits & 0xFFFFFF) << 32) | member;

    public static uint MemberKeyLevel(ulong key) => (uint)(key >> 56);

    public static uint MemberKeyIndex(ulong key) => (uint)key;

    /// A member's view depth as MemberKey sorts it: the depth of its sphere's centre along the
    /// view's forward (-z in right handed view space), nought at or behind the camera. A positive
    /// float's bits order as its value does; the top 24 of its 31 keep 16 bits of mantissa.
    ///
    /// The Beef read the bits through a pointer; SingleToUInt32Bits is the same reinterpretation
    /// without the unsafe block.
    public static uint MemberDepthBits(Float4 sphere, Float4x4 view)
    {
        float depth = -TransformPoint(new Float3(sphere.X, sphere.Y, sphere.Z), view).Z;
        return (depth > 0.0f) ? (BitConverter.SingleToUInt32Bits(depth) >> 7) : 0;
    }

    /// Sorts one batch's member keys (MemberKey) by level and, `byDepth`, by the depth within a
    /// level, nearest first, as a camera view's draw list orders an instanced run's items: the GPU
    /// draws a run's instances in order, so near ones fill depth first and hide the rest.
    ///
    /// Without it (shadow casters, not sorted by depth as the items' are not) the members keep
    /// their order within a level. STABLE either way. `scratch` is as long as `keys`; what it
    /// holds afterwards is not defined. Touches nothing but `keys` and `scratch`, so batches with
    /// regions of their own sort apart across the job system.
    public static void SortMemberKeys(Span<ulong> keys, Span<ulong> scratch, bool byDepth)
    {
        int count = keys.Length;
        if (count < 2)
        {
            return;
        }

        bool levels = false;
        for (int i = 0; i < count; i++)
        {
            levels |= MemberKeyLevel(keys[i]) != 0;
        }

        // Least significant digit radix, a byte a pass, over the depth's three bytes (byDepth) and
        // the level's (when any member is past the first level).
        Span<ulong> source = keys;
        Span<ulong> destination = scratch[..count];
        bool inScratch = false;
        int first = byDepth ? 32 : 56;
        int end = levels ? 64 : 56;
        Span<int> counts = stackalloc int[256];
        for (int shift = first; shift < end; shift += 8)
        {
            counts.Clear();
            for (int i = 0; i < count; i++)
            {
                counts[(int)((source[i] >> shift) & 0xFF)]++;
            }

            int total = 0;
            for (int bucket = 0; bucket < 256; bucket++)
            {
                int inBucket = counts[bucket];
                counts[bucket] = total;
                total += inBucket;
            }

            for (int i = 0; i < count; i++)
            {
                ulong key = source[i];
                destination[counts[(int)((key >> shift) & 0xFF)]++] = key;
            }

            Span<ulong> swap = source;
            source = destination;
            destination = swap;
            inScratch = !inScratch;
        }

        // An odd number of passes ends in `scratch`. The Beef compared the two pointers; the flag
        // says the same thing of two spans.
        if (inScratch)
        {
            source.CopyTo(keys);
        }
    }

    /// Splits items [0, count) into consecutive ranges of about `target` work each, one job a
    /// range: a range closes once its items' weightOf(i) reach `target`, so many light items (a
    /// scene of one member batches) share a job instead of costing one each, and a heavy item has
    /// one to itself. `starts` gets each range's first item, then `count`; empty when there are
    /// none.
    public static void SplitByWeight(uint count, uint target, Func<uint, uint> weightOf,
        List<uint> starts)
    {
        ArgumentNullException.ThrowIfNull(weightOf);
        ArgumentNullException.ThrowIfNull(starts);

        starts.Clear();
        if (count == 0)
        {
            return;
        }

        uint weight = 0;
        starts.Add(0);
        for (uint i = 0; i < count; i++)
        {
            if (weight >= target)
            {
                starts.Add(i);
                weight = 0;
            }

            weight += weightOf(i);
        }

        starts.Add(count);
    }
}
