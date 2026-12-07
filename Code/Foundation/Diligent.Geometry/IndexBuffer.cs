using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Geometry;

/// A format tagged index buffer, 16 or 32 bit, held as raw bytes so it uploads to a GPU index
/// buffer verbatim.
///
/// The write cursor is what lets the primitive builders and importers stream indices in: size it
/// once with Resize, then Add or AddTriangle without tracking a position.
public sealed class IndexBuffer
{
    private readonly List<byte> m_data = [];
    private readonly Format m_format;
    private uint m_count;
    private uint m_writePos;

    public IndexBuffer(Format format = Format.U32) => m_format = format;

    public enum Format : byte
    {
        U16,
        U32,
    }

    public Format IndexFormat => m_format;

    public uint IndexSize => (m_format == Format.U16) ? 2u : 4u;

    public uint Count => m_count;

    public uint DataSize => m_count * IndexSize;

    /// The raw bytes, empty when there are no indices.
    ///
    /// The Beef handed back a `uint8*`, null when empty, because the caller passes it straight to
    /// an upload. A span carries the length with it, so the null case is simply an empty span and
    /// a caller cannot read past the count by accident.
    public ReadOnlySpan<byte> RawData =>
        (m_count > 0) ? CollectionsMarshal.AsSpan(m_data)[..(int)DataSize] : default;

    public void Reserve(uint count)
    {
        int needed = (int)(count * IndexSize);
        while (m_data.Count < needed)
        {
            m_data.Add(0);
        }
    }

    /// Sets the logical count, growing storage, and rewinds the append cursor.
    public void Resize(uint count)
    {
        m_count = count;
        Reserve(count);
        m_writePos = 0;
    }

    public void Clear()
    {
        m_count = 0;
        m_writePos = 0;
    }

    /// Out of range writes are dropped rather than trapping: a malformed mesh should render wrong,
    /// not take the process down.
    public void Set(uint index, uint value)
    {
        if (index >= m_count)
        {
            return;
        }

        int offset = (int)(index * IndexSize);
        Span<byte> bytes = CollectionsMarshal.AsSpan(m_data);
        if (m_format == Format.U16)
        {
            BitConverter.TryWriteBytes(bytes[offset..], (ushort)value);
        }
        else
        {
            BitConverter.TryWriteBytes(bytes[offset..], value);
        }
    }

    public uint Get(uint index)
    {
        if (index >= m_count)
        {
            return 0;
        }

        int offset = (int)(index * IndexSize);
        ReadOnlySpan<byte> bytes = CollectionsMarshal.AsSpan(m_data);
        return (m_format == Format.U16)
            ? BitConverter.ToUInt16(bytes[offset..])
            : BitConverter.ToUInt32(bytes[offset..]);
    }

    /// Appends through the internal cursor. Resize first: this writes into the space the count
    /// already covers and does nothing once it is full.
    public void Add(uint value)
    {
        if (m_writePos >= m_count)
        {
            return;
        }

        Set(m_writePos, value);
        m_writePos++;
    }

    public void AddTriangle(uint a, uint b, uint c)
    {
        Add(a);
        Add(b);
        Add(c);
    }
}
