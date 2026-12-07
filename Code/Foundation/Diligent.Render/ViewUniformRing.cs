using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;
using Diligent.RHI;

namespace Diligent.Render;

/// A renderer's per view uniforms (camera matrices and the like), one dynamic offset slot per
/// distinct view a frame.
///
/// A renderer resolves several runs per view, and a slot per run used up a fixed ring within one
/// view. The same bytes asked for again this frame get the slot already written. A frame that asks
/// for more views than the ring holds gets no slot for the rest, and the next frame's ring holds
/// that many (the first time logged): the ring cannot grow while the frame's draws already name
/// its buffer.
public sealed unsafe class ViewUniformRing : IDisposable
{
    private readonly DynamicUniformRing m_ring;
    private readonly string m_label;
    private readonly ulong m_slotSize;
    private readonly List<Written> m_written = [];
    private readonly List<byte> m_bytes = [];

    /// Slots the next BeginFrame reserves.
    private uint m_wanted;

    /// Distinct views asked for this frame.
    private uint m_asked;
    private bool m_overflowLogged;

    /// `slotSize` is the dynamic uniform stride (aligned as the adapter demands); `minViews` what
    /// the ring holds from the start.
    public ViewUniformRing(IDevice device, uint framesInFlight, ulong slotSize, uint minViews,
        string label)
    {
        m_ring = new DynamicUniformRing(device, framesInFlight, slotSize,
            BufferUsage.Uniform | BufferUsage.CopyDst, label);
        m_label = label;
        m_slotSize = slotSize;
        m_wanted = System.Math.Max(minViews, 1u);
    }

    public BufferHandle Buffer => m_ring.Buffer;

    /// Bumps on growth.
    public uint Generation => m_ring.Generation;

    public uint SlotsPerFrame => m_ring.SlotsPerFrame;

    public uint FrameSlots => m_ring.FrameAllocatedSlots;

    /// Starts a frame: the ring holds every view the last frame asked for, and `extraViews` this
    /// frame adds on top (a probe capture's faces, which cannot wait a frame for their slots).
    public bool BeginFrame(uint frameIndex, uint extraViews = 0)
    {
        if (!m_ring.Reserve(m_wanted + extraViews))
        {
            return false;
        }

        m_ring.BeginFrame(frameIndex);
        m_written.Clear();
        m_bytes.Clear();
        m_asked = 0;
        return true;
    }

    /// The byte offset of the slot holding `size` bytes at `data` this frame: the one already
    /// written with them, else a new one. False when the frame's slots are exhausted.
    public bool SlotFor(void* data, uint size, out uint byteOffset)
    {
        byteOffset = 0;

        ReadOnlySpan<byte> wanted = new ReadOnlySpan<byte>(data, (int)size);
        Span<byte> kept = CollectionsMarshal.AsSpan(m_bytes);
        foreach (Written written in m_written)
        {
            if ((written.Size == size)
                && kept.Slice((int)written.At, (int)size).SequenceEqual(wanted))
            {
                byteOffset = written.ByteOffset;
                return true;
            }
        }

        m_asked++;
        if (m_asked > m_wanted)
        {
            if (!m_overflowLogged)
            {
                GlobalLogger.Log(LogLevel.Warning, $"{m_label}: {m_asked} views this frame, the ring holds {m_wanted}; it grows next frame");
                m_overflowLogged = true;
            }

            m_wanted = m_asked;
        }

        DynamicUniformRange range = (size <= m_slotSize) ? m_ring.Allocate() : default;
        if (!range.Ok)
        {
            return false;
        }

        wanted.CopyTo(new Span<byte>(range.Ptr, (int)size));

        int at = m_bytes.Count;
        m_bytes.AddRange(wanted);
        m_written.Add(new Written
        {
            At = (uint)at,
            Size = size,
            ByteOffset = range.ByteOffset,
        });

        byteOffset = range.ByteOffset;
        return true;
    }

    public void EndFrame() => m_ring.EndFrame();

    public void Dispose() => m_ring.Dispose();

    private struct Written
    {
        /// The bytes' start in m_bytes, a CPU copy: the mapping may be write combined.
        public uint At;
        public uint Size;
        public uint ByteOffset;
    }
}
