using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// A chunked bump allocator for ONE frame's render data.
///
/// Everything allocated from it is valid until the reset, which keeps the chunks for the next frame
/// rather than handing them back: a renderer that allocated and freed the same few megabytes every
/// frame would spend its time in the allocator.
///
/// NO DESTRUCTORS ARE RUN. Only trivially destructible data goes in here, and the reset simply
/// rewinds the cursor.
///
/// The Beef implemented `ITypedAllocator` so a class instance could be made in it
/// (`new:arena T()`), and ExtractedScene allocated every RenderData that way. C# has no such
/// protocol and cannot place an object anywhere but the managed heap, so the typed half of this is
/// gone: what remains is raw byte allocation, which is what the snapshot's AddArray needs, and the
/// items are ordinary objects the snapshot's list keeps alive.
public sealed class FrameArena : IDisposable
{
    private const int DefaultChunkSize = 64 * 1024;

    /// At least what any render data needs, a four by four matrix being the widest.
    private const int ChunkAlign = 16;

    private readonly List<Chunk> m_chunks = [];
    private readonly int m_chunkSize;

    /// The chunk being filled.
    private int m_current;

    /// The bump cursor within it.
    private int m_offset;

    public FrameArena(int chunkSize = DefaultChunkSize) => m_chunkSize = chunkSize;

    public int ChunkCount => m_chunks.Count;

    public unsafe void* Allocate(int size, int alignment)
    {
        if (size <= 0)
        {
            return null;
        }

        int align = Max(alignment, 1);

        if (m_chunks.Count != 0)
        {
            Chunk current = m_chunks[m_current];
            int aligned = Align(m_offset, align);
            if ((aligned + size) <= current.Size)
            {
                m_offset = aligned + size;
                return current.Data + aligned;
            }

            // This chunk is full, so try the ones already allocated before making another: a frame
            // that peaked last time has them lying ready.
            for (int i = m_current + 1; i < m_chunks.Count; i++)
            {
                if (size <= m_chunks[i].Size)
                {
                    m_current = i;
                    m_offset = size;
                    return m_chunks[i].Data;
                }
            }
        }

        // A single allocation larger than a chunk gets a chunk of its own.
        if (!AddChunk(Max(m_chunkSize, Align(size, ChunkAlign))))
        {
            return null;
        }

        m_current = m_chunks.Count - 1;
        m_offset = size;
        return m_chunks[m_current].Data;
    }

    /// Rewinds to the first chunk, KEEPING every chunk for the next frame.
    public void Reset()
    {
        m_current = 0;
        m_offset = 0;
    }

    /// DISPOSABLE where the Beef had a destructor: the chunks are unmanaged, so something has to
    /// free them, and a finalizer would do it at an hour of the collector's choosing.
    public unsafe void Dispose()
    {
        foreach (Chunk chunk in m_chunks)
        {
            // AlignedFree, to pair with the AlignedAlloc below: mixing the two is undefined.
            NativeMemory.AlignedFree(chunk.Data);
        }

        m_chunks.Clear();
        m_current = 0;
        m_offset = 0;
    }

    private static int Align(int value, int alignment) =>
        (value + alignment - 1) & ~(alignment - 1);

    private unsafe bool AddChunk(int size)
    {
        // Aligned rather than plain, because the Beef's malloc answered at least a sixteen byte
        // boundary in practice and the first allocation out of a chunk assumes the chunk is as
        // aligned as it asked for.
        byte* data = (byte*)NativeMemory.AlignedAlloc((nuint)size, ChunkAlign);
        if (data == null)
        {
            return false;
        }

        m_chunks.Add(new Chunk { Data = data, Size = size });
        return true;
    }

    private unsafe struct Chunk
    {
        public byte* Data;
        public int Size;
    }
}
