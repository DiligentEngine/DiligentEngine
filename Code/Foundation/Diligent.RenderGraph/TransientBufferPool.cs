namespace Diligent.RenderGraph;

using System;
using System.Collections.Generic;
using Diligent.RHI;

/// Keeps GPU buffers alive between frames so the transient buffers can reuse them, as the
/// texture pool does for targets.
///
/// Matching is by the EXACT size and usage. An entry nothing has asked for in a few frames is let
/// go. The graph's buffers are written on the GPU's queue (no usage maps them), so a buffer
/// reused the next frame is ordered after the frame that used it last.
public sealed class TransientBufferPool : IDisposable
{
    private readonly IDevice m_device;
    private readonly List<Entry> m_pool = [];

    public TransientBufferPool(IDevice device)
    {
        m_device = device;
    }

    /// How long an unwanted entry is kept, as the texture pool's.
    public int MaxUnusedFrames { get; set; } = 4;

    public int Count => m_pool.Count;

    /// Takes a matching buffer out of the pool.
    public bool TryAcquire(RGBufferDesc desc, out BufferHandle outBuffer)
    {
        for (int i = 0; i < m_pool.Count; i++)
        {
            if ((m_pool[i].Desc.Size != desc.Size) || (m_pool[i].Desc.Usage != desc.Usage))
            {
                continue;
            }

            outBuffer = m_pool[i].Buffer;
            m_pool.RemoveAt(i);
            return true;
        }

        outBuffer = BufferHandle.Invalid;
        return false;
    }

    public void ReturnToPool(RGBufferDesc desc, BufferHandle buffer) =>
        m_pool.Add(new Entry(desc, buffer));

    /// Ages the pool, freeing whatever has gone unwanted for too long.
    public void EndFrame()
    {
        for (int i = m_pool.Count - 1; i >= 0; i--)
        {
            Entry entry = m_pool[i];
            entry.UnusedFrames++;
            m_pool[i] = entry;

            if (entry.UnusedFrames <= MaxUnusedFrames)
            {
                continue;
            }

            BufferHandle buffer = entry.Buffer;
            m_device.DestroyBuffer(ref buffer);
            m_pool.RemoveAt(i);
        }
    }

    public void DestroyAll()
    {
        foreach (Entry entry in m_pool)
        {
            BufferHandle buffer = entry.Buffer;
            m_device.DestroyBuffer(ref buffer);
        }

        m_pool.Clear();
    }

    public void Dispose() => DestroyAll();

    private struct Entry
    {
        public RGBufferDesc Desc;
        public BufferHandle Buffer;
        public int UnusedFrames;

        public Entry(RGBufferDesc desc, BufferHandle buffer)
        {
            Desc = desc;
            Buffer = buffer;
            UnusedFrames = 0;
        }
    }
}
