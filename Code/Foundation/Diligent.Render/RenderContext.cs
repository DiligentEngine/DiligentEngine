using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Render;

/// The per worker extraction state: one arena and one item list per slot.
///
/// Parallel extraction fills the slots independently, each worker touching only its own, and
/// the merge then gathers them into the snapshot ON ONE THREAD. That is what lets extraction
/// run wide without a lock anywhere in the hot path.
///
/// The slots are separate allocations rather than list elements, so growing the pool never
/// moves an arena a worker is holding a reference to.
public sealed class RenderContext
{
    private readonly List<FrameArena> m_arenas = [];
    private readonly List<List<RenderData?>> m_lists = [];
    private uint m_slots;

    public uint SlotCount => m_slots;

    /// Makes sure the slots exist, then resets every arena and list for a new frame. Once at
    /// the start of a frame, before any extraction.
    public void BeginFrame(uint slotCount)
    {
        uint slots = System.Math.Max(slotCount, 1u);

        while ((uint)m_arenas.Count < slots)
        {
            m_arenas.Add(new FrameArena());
            m_lists.Add([]);
        }

        m_slots = slots;
        for (uint slot = 0; slot < m_slots; slot++)
        {
            m_arenas[(int)slot].Reset();
            m_lists[(int)slot].Clear();
        }
    }

    /// Clears the item lists for a fresh extraction while the ARENAS keep what they hold: a
    /// second extraction in one frame reuses the memory rather than the items.
    public void ResetItems()
    {
        for (uint slot = 0; slot < m_slots; slot++)
        {
            m_lists[(int)slot].Clear();
        }
    }

    public FrameArena Arena(uint slot) => m_arenas[(int)slot];

    public List<RenderData?> Items(uint slot) => m_lists[(int)slot];

    /// Gathers every slot's items into the snapshot, on ONE thread, after the parallel fill.
    public void MergeInto(ExtractedScene outScene)
    {
        ArgumentNullException.ThrowIfNull(outScene);

        for (uint slot = 0; slot < m_slots; slot++)
        {
            foreach (RenderData? item in m_lists[(int)slot])
            {
                outScene.AddExternal(item);
            }
        }
    }
}
