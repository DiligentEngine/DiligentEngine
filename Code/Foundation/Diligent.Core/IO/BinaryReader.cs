using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace Diligent.Core.IO;

/// Typed binary input over a stream.
///
/// The mirror of <see cref="BinaryWriter"/>, with the same sticky ok flag: a short read sets it
/// false and it stays false, so a whole record can be read and tested once.
///
/// The stream is borrowed and must outlive the reader.
public sealed class BinaryReader
{
    /// Whether a count up to this is taken on trust. See <see cref="Holds"/>.
    private const ulong TrustedCount = 4096;

    /// How long a string can be, in UTF-8 bytes, before its decoding buffer is rented rather
    /// than taken from the stack.
    private const int StackBytes = 256;

    private readonly IStream m_stream;
    private bool m_ok = true;

    public BinaryReader(IStream stream)
    {
        m_stream = stream;
    }

    public bool IsOk => m_ok;

    /// Raw bytes. Sticks to not-ok on a short read; once failed it reads nothing more and hands
    /// back zeros, so a count read after the failure is 0 and a loop over it ends.
    public bool ReadBytes(Span<byte> data)
    {
        if (data.Length == 0)
        {
            return m_ok;
        }

        if (!m_ok)
        {
            data.Clear();
            return false;
        }

        if (m_stream.Read(data) != data.Length)
        {
            m_ok = false;
        }

        return m_ok;
    }

    /// One value, as stored. Zero when the reader had already failed, and whatever arrived of it
    /// when this read is the one that comes up short.
    public bool Read<T>(out T value)
        where T : unmanaged
    {
        value = default;
        return ReadBytes(MemoryMarshal.AsBytes(new Span<T>(ref value)));
    }

    /// A string written by <see cref="BinaryWriter.WriteString"/>. Empty rather than half filled
    /// when the read fails, which a C# string gives for nothing: there is no buffer to leave a
    /// fragment in.
    public bool ReadString(out string value)
    {
        value = string.Empty;

        uint length = 0;
        if (!Read(out length))
        {
            return false;
        }

        if (length == 0)
        {
            return m_ok;
        }

        // A count longer than what is left cannot be real. Sizing the buffer to it first would be
        // trusting a corrupt file about its own size, and a large enough garbage count takes the
        // process down before the short read is ever reported.
        if (!Holds(length))
        {
            m_ok = false;
            return false;
        }

        // A span cannot be longer than int.MaxValue, so a count past that is refused even on a
        // stream long enough to hold it. The Beef needed no such ceiling: its `int` is the
        // machine's word, so a uint count always fitted one.
        if (length > int.MaxValue)
        {
            m_ok = false;
            return false;
        }

        byte[]? rented = length > StackBytes ? ArrayPool<byte>.Shared.Rent((int)length) : null;
        try
        {
            Span<byte> scratch = rented is null ? stackalloc byte[StackBytes] : rented;
            Span<byte> bytes = scratch[..(int)length];

            // The length came off the stream, so it is only as trustworthy as the file. Read it
            // in one transfer against the buffer we actually sized, and let a short read report
            // itself, rather than trusting the count enough to loop on it.
            if (!ReadBytes(bytes))
            {
                return false;
            }

            value = Encoding.UTF8.GetString(bytes);
            return m_ok;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// Whether <paramref name="count"/> items of at least a byte each can still be in the stream.
    /// A count beyond the bytes left is a misread (a record written in another layout), not data:
    /// trusting it reserves gigabytes and reads past the end millions of times. A count up to
    /// <see cref="TrustedCount"/> passes without asking the stream (a file stream's size and
    /// position are two system calls), since reading it out costs little before the end stops it.
    public bool Holds(ulong count)
    {
        if (count <= TrustedCount)
        {
            return true;
        }

        long size = m_stream.Size();
        long at = m_stream.Tell();
        return size < 0 || at < 0 || count <= (ulong)(size > at ? size - at : 0);
    }
}
