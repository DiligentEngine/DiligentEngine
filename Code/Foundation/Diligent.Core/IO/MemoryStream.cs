namespace Diligent.Core.IO;

using System;
using SeekOrigin = System.IO.SeekOrigin;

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

        long end = m_position + bytes;
        if (end > m_length)
        {
            if (end > m_data.Length)
            {
                int capacity = GrownCapacity(m_data.Length, end);
                if (capacity < 0)
                {
                    // Past what one array holds: a short write, which the caller reads as failure.
                    return 0;
                }

                Array.Resize(ref m_data, capacity);
            }

            m_length = (int)end;
        }

        source.CopyTo(m_data.AsSpan((int)m_position));
        m_position += bytes;
        return bytes;
    }

    /// The capacity a buffer of `current` bytes grows to so that `end` bytes fit, -1 when no array
    /// holds that many. Geometric, so a run of small writes stays amortised constant: resizing to
    /// the exact end on every write would make a byte at a time serialization of a large blob
    /// quadratic. Counted in `long`, since doubling an `int` past 1 GiB wraps to a negative and
    /// then to zero, which never reaches the end.
    internal static int GrownCapacity(int current, long end)
    {
        if (end > Array.MaxLength)
        {
            return -1;
        }

        long capacity = current == 0 ? 64 : current;
        while (capacity < end)
        {
            capacity *= 2;
        }

        return (int)System.Math.Min(capacity, Array.MaxLength);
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
