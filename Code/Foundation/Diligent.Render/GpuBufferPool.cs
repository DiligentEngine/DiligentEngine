using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.RHI;

namespace Diligent.Render;

/// A chunked GPU buffer sub allocator.
///
/// Hands out ranges within large shared chunks rather than a buffer per allocation, which is what
/// keeps a scene of a thousand meshes from being a thousand buffers. A range given back (Free,
/// once the GPU is done with it) is reused by a later allocation that fits; otherwise allocations
/// bump forward, and growth ADDS a chunk rather than reallocating: an existing range keeps the
/// buffer it was given, so growing never invalidates one somebody is still drawing from.
public sealed class GpuBufferPool : IDisposable
{
    private readonly IDevice m_device;
    private readonly BufferUsage m_usage;
    private readonly ulong m_chunkSize;
    private readonly string m_label;

    private readonly List<Chunk> m_chunks = [];
    private readonly List<Range> m_free = [];
    private int m_current;

    public GpuBufferPool(IDevice device, BufferUsage usage, ulong chunkSize, string label)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_usage = usage;
        m_chunkSize = chunkSize;
        m_label = label;
    }

    public int ChunkCount => m_chunks.Count;

    /// Bytes given back and waiting to be reused.
    public ulong FreeBytes
    {
        get
        {
            ulong total = 0;
            foreach (Range range in m_free)
            {
                total += range.Size;
            }

            return total;
        }
    }

    /// Sub allocates from a range given back that it fits in, else from the current chunk, adding
    /// one when it does not fit.
    public GpuBufferAlloc Allocate(ulong size, ulong alignment)
    {
        if (size == 0)
        {
            return default;
        }

        // What freed ranges left is reused first, rather than leaked behind the bump pointer.
        Span<Range> free = CollectionsMarshal.AsSpan(m_free);
        for (int i = 0; i < free.Length; i++)
        {
            ref Range range = ref free[i];
            ulong aligned = AlignUp(range.Offset, alignment);
            ulong end = range.Offset + range.Size;
            if ((aligned + size) > end)
            {
                continue;
            }

            GpuBufferAlloc result = new GpuBufferAlloc(range.Buffer, aligned);
            if (aligned > range.Offset)
            {
                // The alignment gap stays free in front, and any tail behind becomes its own range.
                BufferHandle buffer = range.Buffer;
                range.Size = aligned - range.Offset;
                if ((aligned + size) < end)
                {
                    m_free.Add(new Range
                    {
                        Buffer = buffer,
                        Offset = aligned + size,
                        Size = end - (aligned + size),
                    });
                }
            }
            else if ((aligned + size) < end)
            {
                range.Offset = aligned + size;
                range.Size = end - range.Offset;
            }
            else
            {
                // RemoveAtFast in the Beef: the order of free ranges carries no meaning.
                m_free[i] = m_free[^1];
                m_free.RemoveAt(m_free.Count - 1);
            }

            return result;
        }

        if (m_chunks.Count != 0)
        {
            ref Chunk chunk = ref CollectionsMarshal.AsSpan(m_chunks)[m_current];
            ulong aligned = AlignUp(chunk.Used, alignment);
            if ((aligned + size) <= chunk.Size)
            {
                chunk.Used = aligned + size;
                return new GpuBufferAlloc(chunk.Buffer, aligned);
            }
        }

        // A single allocation larger than a chunk gets a chunk of its own.
        if (!AddChunk(System.Math.Max(size, m_chunkSize)))
        {
            return default;
        }

        ref Chunk added = ref CollectionsMarshal.AsSpan(m_chunks)[m_current];
        added.Used = size;
        return new GpuBufferAlloc(added.Buffer, 0);
    }

    /// Gives a range back for reuse. The caller frees it only once no frame in flight reads it.
    public void Free(GpuBufferAlloc alloc, ulong size)
    {
        if (!alloc.Ok || (size == 0))
        {
            return;
        }

        // Merged with a free neighbour in the same buffer, so freed ranges do not crumble.
        Span<Range> free = CollectionsMarshal.AsSpan(m_free);
        for (int i = 0; i < free.Length; i++)
        {
            ref Range range = ref free[i];
            if (range.Buffer != alloc.Buffer)
            {
                continue;
            }

            if ((range.Offset + range.Size) == alloc.Offset)
            {
                range.Size += size;
                return;
            }

            if ((alloc.Offset + size) == range.Offset)
            {
                range.Offset = alloc.Offset;
                range.Size += size;
                return;
            }
        }

        m_free.Add(new Range { Buffer = alloc.Buffer, Offset = alloc.Offset, Size = size });
    }

    public void Clear()
    {
        m_free.Clear();
        Span<Chunk> chunks = CollectionsMarshal.AsSpan(m_chunks);
        for (int i = 0; i < chunks.Length; i++)
        {
            if (chunks[i].Buffer.IsValid)
            {
                m_device.DestroyBuffer(ref chunks[i].Buffer);
            }
        }

        m_chunks.Clear();
        m_current = 0;
    }

    /// DISPOSABLE where the Beef had a destructor: the chunks are device buffers, and a finalizer
    /// is the wrong place to reach back into the device.
    public void Dispose() => Clear();

    private static ulong AlignUp(ulong value, ulong alignment)
    {
        if (alignment <= 1)
        {
            return value;
        }

        return (value + alignment - 1) / alignment * alignment;
    }

    private bool AddChunk(ulong size)
    {
        BufferDesc desc = new BufferDesc
        {
            Size = size,
            Usage = m_usage,
            Memory = MemoryLocation.GpuOnly,
            Label = m_label,
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            return false;
        }

        m_chunks.Add(new Chunk { Buffer = buffer, Used = 0, Size = size });
        m_current = m_chunks.Count - 1;
        return true;
    }

    private struct Chunk
    {
        public BufferHandle Buffer;
        public ulong Used;
        public ulong Size;
    }

    /// A range given back and waiting to be reused.
    private struct Range
    {
        public BufferHandle Buffer;
        public ulong Offset;
        public ulong Size;
    }
}
