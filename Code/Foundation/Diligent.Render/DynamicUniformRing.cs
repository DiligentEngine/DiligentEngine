using System;
using Diligent.Core.Logging;
using Diligent.RHI;

namespace Diligent.Render;

/// A per frame ring of uniform or storage slots.
///
/// The buffer is divided into one region per frame in flight, and a frame writes only into its
/// own: the GPU may still be reading the region two frames back, and a single region would be
/// rewritten under it.
public sealed unsafe class DynamicUniformRing : IDisposable
{
    private readonly IDevice m_device;
    private readonly BufferUsage m_usage;
    private readonly string m_label;
    private readonly uint m_framesInFlight;
    private readonly ulong m_slotSize;

    private BufferHandle m_buffer = BufferHandle.Invalid;
    private byte* m_mapped;

    private uint m_slotsPerFrame;

    /// This frame's region: frameIndex % framesInFlight.
    private uint m_frameSlot;
    private uint m_frameBase;
    private uint m_cursor;
    private uint m_generation;
    private bool m_inFrame;

    /// The first exhaustion is logged, once.
    private bool m_exhaustionLogged;

    /// SetDynamicWindow.
    private bool m_dynamicWindow;

    /// `slotSize` is the per allocation stride, which a dynamic offset uniform needs aligned to
    /// what the adapter demands and a storage ring can leave as the struct's own size.
    public DynamicUniformRing(IDevice device, uint framesInFlight, ulong slotSize,
        BufferUsage usage = BufferUsage.Uniform | BufferUsage.CopyDst, string label = "ring")
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_usage = usage;
        m_label = label;
        m_framesInFlight = System.Math.Max(framesInFlight, 1u);
        m_slotSize = slotSize;
    }

    /// Slots allocated so far this frame: nought outside a frame, and nought when untouched.
    public uint FrameAllocatedSlots => m_cursor;

    /// Whether this frame's first allocation has mapped the buffer yet.
    public bool IsMappedThisFrame => m_mapped != null;

    public BufferHandle Buffer => m_buffer;

    public ulong SlotSize => m_slotSize;

    public ulong ByteCapacity => m_framesInFlight * (ulong)m_slotsPerFrame * m_slotSize;

    /// Bumped on every reallocation, which is what a cache over this buffer keys on.
    public uint Generation => m_generation;

    public uint SlotsPerFrame => m_slotsPerFrame;

    /// The bytes of one frame's region: the size of the window a draw binds at a dynamic offset.
    public ulong RegionBytes => m_slotsPerFrame * m_slotSize;

    /// Makes sure each frame's region holds at least this many slots. Grows by REALLOCATING (the
    /// device frees the old buffer once no frame in flight uses it), and never shrinks.
    public bool Reserve(uint slotsPerFrame)
    {
        if ((slotsPerFrame <= m_slotsPerFrame) && m_buffer.IsValid)
        {
            return true;
        }

        uint wanted = System.Math.Max(slotsPerFrame, 1u);

        Release();

        // A ring bound as a dynamic window (SetDynamicWindow) has one more region at its end, so a
        // window of a whole region's bytes fits whatever offset in the last frame's region a draw
        // binds it at.
        ulong regions = m_framesInFlight + (m_dynamicWindow ? 1UL : 0UL);

        BufferDesc desc = new BufferDesc
        {
            Size = regions * wanted * m_slotSize,
            Usage = m_usage,
            Memory = MemoryLocation.CpuToGpu,
            Label = m_label,
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            m_buffer = BufferHandle.Invalid;
            return false;
        }

        m_buffer = buffer;
        m_slotsPerFrame = wanted;
        m_generation++;
        return true;
    }

    /// Selects this frame's region.
    ///
    /// The buffer is mapped LAZILY, by the first allocation, so a ring nothing writes this frame
    /// never maps, flushes or compares anything. On a backend that emulates mapping with a CPU
    /// shadow, WebGPU, an unconditional map and unmap was a full buffer compare per ring per
    /// frame: about 145 MB of it in a scene using none of the skinning, terrain, sprite or
    /// particle rings.
    public void BeginFrame(uint frameIndex)
    {
        m_frameSlot = frameIndex % m_framesInFlight;
        m_frameBase = m_frameSlot * m_slotsPerFrame;
        m_cursor = 0;
        m_mapped = null;
        m_inFrame = true;
    }

    /// A run of contiguous slots in this frame's region.
    ///
    /// A refusal when the region is exhausted: the ring NEVER grows mid frame, since that would
    /// move the buffer out from under the draws already recorded against it.
    ///
    /// `alignBytes` (nought: none) starts the run at a byte offset that is a multiple of it, the
    /// slots skipped to get there unused: a run a draw binds as a dynamic storage offset must start
    /// on the device's storage offset alignment.
    public DynamicUniformRange AllocateRange(uint count, uint alignBytes = 0)
    {
        if (!m_inFrame || !m_buffer.IsValid || (count == 0))
        {
            return default;
        }

        if (alignBytes > m_slotSize)
        {
            ulong at = (m_frameBase + m_cursor) * m_slotSize;
            ulong aligned = (at + alignBytes - 1) / alignBytes * alignBytes;
            m_cursor += (uint)((aligned - at + m_slotSize - 1) / m_slotSize);
        }

        if ((m_cursor + count) > m_slotsPerFrame)
        {
            // What the caller meant to draw with these slots is not drawn this frame. A ring its
            // owner grows says so too; a fixed one says it here, once.
            if (!m_exhaustionLogged)
            {
                GlobalLogger.Log(LogLevel.Warning, $"{m_label}: the ring is full ({m_slotsPerFrame} slots a frame); a request for {count} was dropped");
                m_exhaustionLogged = true;
            }

            return default;
        }

        if (m_mapped == null)
        {
            // The first write this frame.
            m_mapped = (byte*)m_device.Map(m_buffer);
            if (m_mapped == null)
            {
                return default;
            }
        }

        uint slot = m_frameBase + m_cursor;
        m_cursor += count;

        ulong byteOffset = slot * m_slotSize;
        return new DynamicUniformRange(slot, (uint)byteOffset, m_mapped + byteOffset);
    }

    public DynamicUniformRange Allocate() => AllocateRange(1);

    /// Room for `count` more slots this frame: true when this frame's region has them, after
    /// growing every region to `count` (Reserve) when nothing has been written this frame yet. An
    /// owner that knows a frame's need before its first write asks here, so the frame that first
    /// needs more is drawn whole rather than dropped while the ring catches up.
    public bool MakeRoom(uint count)
    {
        if (m_buffer.IsValid && ((m_cursor + count) <= m_slotsPerFrame))
        {
            return true;
        }

        if (!m_inFrame || (m_cursor != 0) || (m_mapped != null) || !Reserve(count))
        {
            return false;
        }

        m_frameBase = m_frameSlot * m_slotsPerFrame;
        return true;
    }

    /// Flushes exactly the slots this frame wrote, a no-op on a coherent mapping and a window
    /// upload on the emulated one, then unmaps.
    public void EndFrame()
    {
        if ((m_mapped != null) && m_buffer.IsValid)
        {
            if (m_cursor > 0)
            {
                m_device.FlushRange(m_buffer, m_frameBase * m_slotSize, m_cursor * m_slotSize);
            }

            m_device.Unmap(m_buffer);
        }

        m_mapped = null;
        m_inFrame = false;
    }

    /// The ring is bound as a dynamic window of RegionBytes at each run's offset (a storage buffer
    /// read per draw at its own range): its buffer gets one more region at the end so that window
    /// always fits. Set before the first Reserve.
    public void SetDynamicWindow(bool on) => m_dynamicWindow = on;

    /// DISPOSABLE where the Beef had a destructor, as GpuBufferPool is.
    public void Dispose() => Release();

    private void Release()
    {
        if (m_buffer.IsValid)
        {
            m_device.DestroyBuffer(ref m_buffer);
        }

        m_mapped = null;
    }
}
