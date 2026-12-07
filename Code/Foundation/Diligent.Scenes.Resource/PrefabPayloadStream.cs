using System;
using Diligent.Core.IO;

namespace Diligent.Scenes.Resource;

/// A read-only stream over a loaded prefab's payload, which it BORROWS: what
/// PrefabResource.OpenPayload hands out, so a spawn reads the prefab with no copy and no disk.
///
/// The bytes belong to the resource. A reload or an eviction parks the replaced resource for the
/// frames still in flight, so a stream opened and spent within a frame outlives nothing it reads.
///
/// IDISPOSABLE where the Beef had a destructor. Its destructor told PrefabPayloads that the
/// spawn had finished with the prefab, which is how the open chain that refuses a prefab nesting
/// itself is counted; C# has no deterministic destructor, so every caller that the Beef wrote
/// `defer delete` for disposes this instead, and a finalizer would be the wrong place for it
/// because the count has to drop when the spawn ends rather than whenever a collection runs.
public sealed class PrefabPayloadStream : IStream, IDisposable
{
    private readonly ReadOnlyMemory<byte> m_bytes;
    private long m_position;

    /// Set when PrefabPayloads opened this for a spawn: told when the stream is disposed, which
    /// is when that spawn has finished with the prefab.
    private PrefabPayloads? m_openIn;
    private Guid m_prefabId;

    public PrefabPayloadStream(ReadOnlyMemory<byte> bytes) => m_bytes = bytes;

    public bool IsValid => true;

    public void Dispose()
    {
        PrefabPayloads? openIn = m_openIn;
        m_openIn = null;
        openIn?.Closed(m_prefabId);
    }

    public int Read(Span<byte> destination)
    {
        int available = m_bytes.Length - (int)m_position;
        int count = System.Math.Min(destination.Length, available);
        if (count > 0)
        {
            m_bytes.Span.Slice((int)m_position, count).CopyTo(destination);
            m_position += count;
        }

        return count;
    }

    /// Read-only: nothing is written.
    public int Write(ReadOnlySpan<byte> source) => 0;

    public long Seek(long offset, System.IO.SeekOrigin origin)
    {
        long start = origin switch
        {
            System.IO.SeekOrigin.Begin => 0,
            System.IO.SeekOrigin.Current => m_position,
            _ => m_bytes.Length,
        };

        long target = start + offset;
        if ((target < 0) || (target > m_bytes.Length))
        {
            return -1;
        }

        m_position = target;
        return target;
    }

    public long Tell() => m_position;

    public long Size() => m_bytes.Length;

    internal void OpenedIn(PrefabPayloads payloads, Guid prefabId)
    {
        m_openIn = payloads;
        m_prefabId = prefabId;
    }
}
