using System;
using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;

namespace Diligent.Core.IO;

/// Typed binary output over a stream.
///
/// It carries a sticky ok flag rather than returning a Result per call: a short write sets it
/// false and it never recovers, so a caller can write a whole record and test once at the end.
/// Everything after a failure still runs, and still fails.
///
/// The stream is borrowed and must outlive the writer.
public sealed class BinaryWriter
{
    /// How long a string can be, in UTF-8 bytes, before its encoding buffer is rented rather than
    /// taken from the stack.
    private const int StackBytes = 256;

    private readonly IStream m_stream;
    private bool m_ok = true;

    public BinaryWriter(IStream stream)
    {
        m_stream = stream;
    }

    public bool IsOk => m_ok;

    /// Raw bytes. Sticks to not-ok on a short write.
    public bool WriteBytes(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0)
        {
            return m_ok;
        }

        if (m_stream.Write(data) != data.Length)
        {
            m_ok = false;
        }

        return m_ok;
    }

    /// One value, as stored. See <see cref="StreamExtensions.WriteValue"/> on why `unmanaged` is
    /// what the Beef's `struct` constraint was reaching for.
    public bool Write<T>(in T value)
        where T : unmanaged =>
        WriteBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value)));

    /// A string, length prefixed with a uint count of UTF-8 bytes.
    ///
    /// The wire format is the Beef's unchanged, because files written by one have to be readable
    /// by the other. What changed is that the Beef's string was already UTF-8 and went out by
    /// memcpy, while a C# string is UTF-16 and has to be encoded on the way: the prefix counts
    /// the encoded bytes, never the chars.
    public bool WriteString(ReadOnlySpan<char> value)
    {
        int byteCount = Encoding.UTF8.GetByteCount(value);
        _ = Write((uint)byteCount);
        if (byteCount == 0)
        {
            return m_ok;
        }

        byte[]? rented = byteCount > StackBytes ? ArrayPool<byte>.Shared.Rent(byteCount) : null;
        try
        {
            Span<byte> scratch = rented is null ? stackalloc byte[StackBytes] : rented;
            Span<byte> bytes = scratch[..byteCount];
            _ = Encoding.UTF8.GetBytes(value, bytes);
            return WriteBytes(bytes);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }
}
