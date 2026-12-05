using System;
using Diligent.Core.IO;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Tests;

/// A stream that accepts and yields nothing.
///
/// A MemoryStream always accepts a write and a FileStream only refuses once the disk does, so
/// this is the only way to reach BinaryWriter's short-write path from a test.
internal sealed class RefusingStream : IStream
{
    public bool IsValid => true;

    public int Read(Span<byte> destination) => 0;

    public int Write(ReadOnlySpan<byte> source) => 0;

    public long Seek(long offset, SeekOrigin origin) => -1;

    public long Tell() => 0;

    public long Size() => 0;
}
