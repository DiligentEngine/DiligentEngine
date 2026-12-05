using System;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.IO;

/// Buffers reads and writes over another stream, to cut the number of small transfers.
///
/// It buffers in one direction at a time. Switching direction, or seeking, syncs the buffer
/// first: pending writes are flushed, and an unread prefetch is given back to the underlying
/// stream by seeking backwards over it.
///
/// The underlying stream is borrowed and must outlive this one.
///
/// DISPOSE IT, or flush it by hand. The Beef flushed what it held from its destructor, which ran
/// when the stream was deleted; nothing here runs at a known time, so the flush is
/// <see cref="Dispose"/>'s. There is deliberately no finalizer: it would run after the borrowed
/// stream may already be gone, and writing into that is worse than not writing at all.
public sealed class BufferedStream : IStream, IDisposable
{
    private enum Mode
    {
        None,
        Read,
        Write,
    }

    private readonly IStream m_stream;
    private readonly byte[] m_buffer;

    /// Writing: bytes pending in the buffer. Reading: the cursor into it.
    private int m_pos;

    /// Reading: how many bytes of the buffer are valid.
    private int m_len;

    private Mode m_mode;

    /// The underlying stream took less than a flush gave it.
    private bool m_failed;

    public BufferedStream(IStream stream, int bufferSize = 4096)
    {
        m_stream = stream;
        m_buffer = new byte[bufferSize <= 0 ? 1 : bufferSize];
    }

    public bool IsValid => m_stream.IsValid;

    /// Whether a write to the underlying stream has fallen short since this stream was made.
    public bool Failed => m_failed;

    public void Dispose() => _ = FlushWrites();

    /// Pushes pending writes down to the underlying stream. False when the stream took less than
    /// it was given, now or on an earlier flush (a full disk, a closed file): the bytes past what
    /// it took are lost.
    public bool Flush() => FlushWrites() && !m_failed;

    public int Write(ReadOnlySpan<byte> source)
    {
        if (m_mode == Mode.Read)
        {
            SyncForSeek();
        }

        m_mode = Mode.Write;

        ReadOnlySpan<byte> rest = source;
        while (!rest.IsEmpty)
        {
            int space = m_buffer.Length - m_pos;
            int chunk = rest.Length < space ? rest.Length : space;
            rest[..chunk].CopyTo(m_buffer.AsSpan(m_pos));
            m_pos += chunk;
            rest = rest[chunk..];

            // The stream refused what was buffered: this write is not all there.
            if (m_pos == m_buffer.Length && !FlushBuffer())
            {
                return 0;
            }
        }

        return m_failed ? 0 : source.Length;
    }

    public int Read(Span<byte> destination)
    {
        if (m_mode == Mode.Write)
        {
            _ = FlushWrites();
        }

        m_mode = Mode.Read;

        int produced = 0;
        while (produced < destination.Length)
        {
            if (m_pos == m_len)
            {
                m_len = m_stream.Read(m_buffer);
                m_pos = 0;
                if (m_len == 0)
                {
                    break; // end of the underlying stream
                }
            }

            int available = m_len - m_pos;
            int want = destination.Length - produced;
            int chunk = want < available ? want : available;
            m_buffer.AsSpan(m_pos, chunk).CopyTo(destination[produced..]);
            m_pos += chunk;
            produced += chunk;
        }

        return produced;
    }

    public long Seek(long offset, SeekOrigin origin)
    {
        SyncForSeek();
        return m_stream.Seek(offset, origin);
    }

    public long Tell()
    {
        long position = m_stream.Tell();
        if (m_mode == Mode.Write)
        {
            return position + m_pos;
        }

        if (m_mode == Mode.Read)
        {
            return position - (m_len - m_pos);
        }

        return position;
    }

    /// Does not account for pending writes that would extend the underlying stream.
    public long Size() => m_stream.Size();

    /// Pushes the pending bytes down and empties the buffer, leaving the direction alone. Called
    /// when the buffer fills mid-write, where the write is still going. False when the stream
    /// took less than the buffered bytes (remembered in m_failed, so a caller that checks only at
    /// the end still hears of it).
    private bool FlushBuffer()
    {
        bool written = true;
        if (m_pos > 0)
        {
            written = m_stream.Write(m_buffer.AsSpan(0, m_pos)) == m_pos;
            m_failed |= !written;
        }

        m_pos = 0;
        return written;
    }

    /// Ends the write, pushing anything pending down first.
    private bool FlushWrites()
    {
        bool written = true;
        if (m_mode == Mode.Write)
        {
            written = FlushBuffer();
        }

        m_pos = 0;
        m_len = 0;
        m_mode = Mode.None;
        return written;
    }

    /// Leaves the underlying position where the caller of this stream believes it to be.
    private void SyncForSeek()
    {
        if (m_mode == Mode.Write)
        {
            _ = FlushWrites();
        }
        else if (m_mode == Mode.Read)
        {
            // Hand back whatever was prefetched but never read.
            int unread = m_len - m_pos;
            if (unread > 0)
            {
                _ = m_stream.Seek(-unread, SeekOrigin.Current);
            }
        }

        m_pos = 0;
        m_len = 0;
        m_mode = Mode.None;
    }
}
