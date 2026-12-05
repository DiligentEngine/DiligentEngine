using System;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.IO;

/// An <see cref="IStream"/> over a growable in-memory buffer.
///
/// The buffer is owned. <see cref="Bytes"/> hands out a view of it, valid until the next write.
///
/// The Beef held a `List&lt;uint8&gt;` and drove its capacity by hand, because its Reserve
/// allocates exactly what it is asked for. That is an array with a length and geometric growth,
/// which is what this is; there is no behaviour in the Beef's list that the engine was using.
public sealed class MemoryStream : IStream
{
    private byte[] m_data = [];
    private int m_length;
    private long m_position;

    public bool IsValid => true;

    /// The bytes written so far, whatever the current position is.
    public Span<byte> Bytes => m_data.AsSpan(0, m_length);

    public int Read(Span<byte> destination)
    {
        int available = m_length - (int)m_position;
        int toRead = destination.Length;
        if (toRead > available)
        {
            toRead = available;
        }

        if (toRead > 0)
        {
            m_data.AsSpan((int)m_position, toRead).CopyTo(destination);
            m_position += toRead;
        }

        return toRead;
    }

    public int Write(ReadOnlySpan<byte> source)
    {
        int bytes = source.Length;
        if (bytes == 0)
        {
            return 0;
        }

        int end = (int)m_position + bytes;
        if (end > m_length)
        {
            // Grow the capacity geometrically, so a run of small writes stays amortised constant.
            // Resizing to the exact end on every write would make a byte at a time serialization
            // of a large blob quadratic.
            if (end > m_data.Length)
            {
                int capacity = m_data.Length == 0 ? 64 : m_data.Length;
                while (capacity < end)
                {
                    capacity *= 2;
                }

                Array.Resize(ref m_data, capacity);
            }

            m_length = end;
        }

        source.CopyTo(m_data.AsSpan((int)m_position));
        m_position += bytes;
        return bytes;
    }

    public long Seek(long offset, SeekOrigin origin)
    {
        long from;
        switch (origin)
        {
            case SeekOrigin.Begin:
                from = 0;
                break;
            case SeekOrigin.Current:
                from = m_position;
                break;
            case SeekOrigin.End:
                from = m_length;
                break;
            default:
                // The Beef's switch was exhaustive because Beef insists on it. C# admits an enum
                // value that is none of the three, and a seek that cannot be made sense of is
                // refused rather than guessed at.
                return -1;
        }

        long target = from + offset;
        if (target < 0 || target > m_length)
        {
            return -1;
        }

        m_position = target;
        return target;
    }

    public long Tell() => m_position;

    public long Size() => m_length;

    public void Clear()
    {
        m_length = 0;
        m_position = 0;
    }
}
