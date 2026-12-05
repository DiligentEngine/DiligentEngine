using System;
using Diligent.Core.IO;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Tests;

/// Passes everything to the stream underneath and counts the reads that reach it, so a test can
/// see a reader stop rather than only that it failed.
///
/// Its user is in the serialization tests, which arrive with that module; it lives here with the
/// stream it wraps, as it did in the Beef.
internal sealed class CountingStream : IStream
{
    private readonly IStream m_inner;

    public CountingStream(IStream inner)
    {
        m_inner = inner;
    }

    public int Reads { get; private set; }

    public bool IsValid => m_inner.IsValid;

    public int Read(Span<byte> destination)
    {
        Reads++;
        return m_inner.Read(destination);
    }

    public int Write(ReadOnlySpan<byte> source) => m_inner.Write(source);

    public long Seek(long offset, SeekOrigin origin) => m_inner.Seek(offset, origin);

    public long Tell() => m_inner.Tell();

    public long Size() => m_inner.Size();
}
