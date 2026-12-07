using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Render;

/// A pass's per-view state, one entry for each (view, frame in flight): a frame's views each get
/// their own, however many a frame has (split screen, render-texture cameras, probe faces), and the
/// table grows when a frame has more than it has seen. A fixed table indexed modulo its size gave
/// two views one entry, and the second destroyed a bind group the first's commands, recorded
/// earlier in the frame, still used.
public sealed class ViewSlots<T>
    where T : struct
{
    private readonly List<T> m_entries = [];
    private uint m_frames = 1;

    /// How many views the table holds now.
    public uint Views => (uint)(m_entries.Count / (int)m_frames);

    /// Every entry, for the owner to release what each holds.
    public Span<T> All => CollectionsMarshal.AsSpan(m_entries);

    /// How many frames are in flight (each view has that many entries). Set before first use.
    public void SetFramesInFlight(uint frames) => m_frames = (frames == 0) ? 1 : frames;

    /// `view`'s entry for frame `frame`, the table grown to hold the view.
    public ref T At(uint view, uint frame)
    {
        int index = ((int)view * (int)m_frames) + (int)(frame % m_frames);
        if (index >= m_entries.Count)
        {
            int grown = ((int)view + 1) * (int)m_frames;
            while (m_entries.Count < grown)
            {
                m_entries.Add(default);
            }
        }

        return ref CollectionsMarshal.AsSpan(m_entries)[index];
    }

    public void Clear() => m_entries.Clear();
}
