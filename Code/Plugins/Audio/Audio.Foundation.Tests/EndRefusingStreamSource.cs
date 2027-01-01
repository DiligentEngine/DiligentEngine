using System;
using Diligent.Core.IO;

namespace Diligent.Audio.Tests;

/// A source whose streams refuse a seek to their end or past it, as some containers' decoders
/// refuse a seek to a clip's very end: what a seek the decoder cannot take looks like.
internal sealed class EndRefusingStreamSource : IAudioStreamSource
{
    private readonly IAudioStreamSource m_inner;

    public EndRefusingStreamSource(IAudioStreamSource inner) => m_inner = inner;

    public IStream OpenStream() => new EndRefusingStream(m_inner.OpenStream());

    private sealed class EndRefusingStream : IStream, IDisposable
    {
        private readonly IStream m_inner;

        public EndRefusingStream(IStream inner) => m_inner = inner;

        public bool IsValid => m_inner.IsValid;

        public int Read(Span<byte> destination) => m_inner.Read(destination);

        public int Write(ReadOnlySpan<byte> source) => m_inner.Write(source);

        public long Seek(long offset, System.IO.SeekOrigin origin)
        {
            long target = origin switch
            {
                System.IO.SeekOrigin.Current => m_inner.Tell() + offset,
                System.IO.SeekOrigin.End => m_inner.Size() + offset,
                _ => offset,
            };
            return (target >= m_inner.Size()) ? -1 : m_inner.Seek(target, System.IO.SeekOrigin.Begin);
        }

        public long Tell() => m_inner.Tell();

        public long Size() => m_inner.Size();

        public void Dispose() => (m_inner as IDisposable)?.Dispose();
    }
}
