using System;
using Diligent.Core.IO;

namespace Diligent.Audio.Tests;

/// A re-openable source over bytes already in memory, which is what a pak facing adapter does
/// over a mounted archive.
///
/// Each open answers an INDEPENDENT stream, because two voices of one clip must not share a
/// cursor.
internal sealed class MemoryStreamSource : IAudioStreamSource
{
    private readonly byte[] m_bytes;

    public MemoryStreamSource(ReadOnlySpan<byte> bytes) => m_bytes = bytes.ToArray();

    public IStream OpenStream()
    {
        MemoryStream stream = new MemoryStream();
        if (stream.Write(m_bytes) != m_bytes.Length)
        {
            throw new InvalidOperationException("the scratch stream refused its own bytes");
        }

        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        return stream;
    }
}
