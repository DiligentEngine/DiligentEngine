using System;
using Diligent.Core.IO;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Serialization;

/// A stream that forwards to a target that can be swapped underneath it.
///
/// <see cref="BinarySerializer"/>'s reader and writer are bound to one of these once, so entering
/// a framed region can redirect every transfer into a sub-stream without rebinding them.
public sealed class RedirectStream : IStream
{
    public IStream? Target { get; set; }

    public bool IsValid => Target is not null && Target.IsValid;

    public int Read(Span<byte> destination) => Target?.Read(destination) ?? 0;

    public int Write(ReadOnlySpan<byte> source) => Target?.Write(source) ?? 0;

    public long Seek(long offset, SeekOrigin origin) => Target?.Seek(offset, origin) ?? -1;

    public long Tell() => Target?.Tell() ?? -1;

    public long Size() => Target?.Size() ?? -1;
}
