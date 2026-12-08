using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Render;

/// Sorting a view's draw list by its keys.
///
/// The Beef file also carries the MESH BATCH member key helpers (MemberKey, MemberDepthBits,
/// SortMemberKeys and SplitByWeight). They are covered by MeshSceneTests, which needs MeshRenderer,
/// so they land with that layer rather than here without their cases.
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
}
