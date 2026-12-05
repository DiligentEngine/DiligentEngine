using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core.IO;
using BinaryReader = Diligent.Core.IO.BinaryReader;
using BinaryWriter = Diligent.Core.IO.BinaryWriter;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.Serialization;

/// A positional binary backend: values as stored, in the order they are described.
///
/// Names and object scopes carry nothing here and are inherited as no-ops, so a Serialize body
/// keys every field uniformly and only a text backend pays attention. Arrays are length prefixed.
public sealed class BinarySerializer : Serializer
{
    private readonly RedirectStream m_redirect = new RedirectStream();
    private readonly BinaryReader m_reader;
    private readonly BinaryWriter m_writer;
    private readonly List<Frame> m_frames = [];

    public BinarySerializer(IStream stream, SerializeMode mode)
        : base(mode)
    {
        m_redirect.Target = stream;
        m_reader = new BinaryReader(m_redirect);
        m_writer = new BinaryWriter(m_redirect);
    }

    /// The binary layout of a scalar run IS its raw bytes, so a list of them moves as one blob
    /// rather than one virtual call per element.
    public override bool BulkScalarArrays => true;

    public override void BeginArray(ref uint count)
    {
        Scalar(MemoryMarshal.AsBytes(new Span<uint>(ref count)), ScalarKind.UInt32);

        // Every element takes at least a byte, so a count the bytes left cannot hold is a misread:
        // fail here and read none, rather than reserve it and loop to the end.
        if (IsReading && !m_reader.Holds(count))
        {
            Fail(ErrorCode.Internal);
            count = 0;
        }
    }

    public override void Scalar(Span<byte> value, ScalarKind kind)
    {
        // A bool read is a byte checked: a byte other than 0 or 1 copied into a bool is not a
        // value a bool holds, and such a byte here means the stream is not what was written.
        if (kind == ScalarKind.Bool && IsReading)
        {
            Span<byte> one = stackalloc byte[1];
            RawBytes(one);
            if (one[0] > 1)
            {
                Fail(ErrorCode.Internal);
                one[0] = 0;
            }

            value[0] = one[0];
            return;
        }

        RawBytes(value[..kind.Size()]);
    }

    public override void Blob(Span<byte> data) => RawBytes(data);

    /// The raw sixteen bytes rather than the thirty six character string: a guid appears once per
    /// stored object, so the difference is not marginal.
    ///
    /// Its own memory, as the Beef wrote it, which is the same sixteen bytes in the same order
    /// here: both languages lay a guid out as Windows does, and both targets are little endian.
    public override void GuidValue(ref Guid value) =>
        RawBytes(MemoryMarshal.AsBytes(new Span<Guid>(ref value)));

    public override void Text(ref string value)
    {
        if (IsWriting)
        {
            if (!m_writer.WriteString(value))
            {
                Fail(ErrorCode.Internal);
            }
        }
        else if (!m_reader.ReadString(out value))
        {
            Fail(ErrorCode.Internal);
        }
    }

    /// Writing redirects everything enclosed into a fresh buffer, which End emits as a uint length
    /// followed by the bytes. Reading takes that length, pulls exactly that many bytes into a
    /// bounded buffer and reads from it, so End can discard whatever the caller did not consume
    /// and land on the next region either way.
    public override void BeginFramedRegion()
    {
        MemoryStream buffer = new MemoryStream();
        if (IsReading)
        {
            if (!m_reader.Read(out uint length))
            {
                Fail(ErrorCode.Internal);
                length = 0;
            }

            // A length the bytes left cannot hold is a misread, not a frame: fail and read none,
            // rather than allocate it (up to 4 GB) before the short read says so.
            if (length > 0 && !m_reader.Holds(length))
            {
                Fail(ErrorCode.Internal);
                length = 0;
            }

            if (length > 0)
            {
                byte[] raw = ArrayPool<byte>.Shared.Rent((int)length);
                try
                {
                    Span<byte> bytes = raw.AsSpan(0, (int)length);
                    if (!m_reader.ReadBytes(bytes))
                    {
                        Fail(ErrorCode.Internal);
                    }

                    _ = buffer.Write(bytes);
                    _ = buffer.Seek(0, SeekOrigin.Begin);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(raw);
                }
            }
        }

        m_frames.Add(new Frame(m_redirect.Target, buffer));
        m_redirect.Target = buffer;
    }

    public override void EndFramedRegion()
    {
        if (m_frames.Count == 0)
        {
            return;
        }

        Frame frame = m_frames[^1];
        m_frames.RemoveAt(m_frames.Count - 1);

        // Restored BEFORE emitting, so the length and bytes reach the outer stream.
        m_redirect.Target = frame.Previous;

        if (!IsWriting)
        {
            return;
        }

        Span<byte> bytes = frame.Buffer.Bytes;
        uint length = (uint)bytes.Length;
        if (!m_writer.Write(length) || (length > 0 && !m_writer.WriteBytes(bytes)))
        {
            Fail(ErrorCode.Internal);
        }
    }

    /// Binary needs an active frame to know where the unknown region ends, so this is false
    /// outside one and the caller drops the section with a warning.
    public override bool RawRemainder(List<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(blob);

        if (m_frames.Count == 0)
        {
            return false;
        }

        if (IsWriting)
        {
            if (blob.Count > 0 && !m_writer.WriteBytes(CollectionsMarshal.AsSpan(blob)))
            {
                Fail(ErrorCode.Internal);
                return false;
            }

            return true;
        }

        MemoryStream buffer = m_frames[^1].Buffer;
        long size = buffer.Size();
        long position = buffer.Tell();
        int remaining = size > position ? (int)(size - position) : 0;

        blob.Clear();
        if (remaining > 0)
        {
            CollectionsMarshal.SetCount(blob, remaining);
            if (!m_reader.ReadBytes(CollectionsMarshal.AsSpan(blob)))
            {
                Fail(ErrorCode.Internal);
                return false;
            }
        }

        return true;
    }

    private void RawBytes(Span<byte> data)
    {
        if (data.Length == 0)
        {
            return;
        }

        if (IsWriting)
        {
            if (!m_writer.WriteBytes(data))
            {
                Fail(ErrorCode.Internal);
            }
        }
        else if (!m_reader.ReadBytes(data))
        {
            Fail(ErrorCode.Internal);
        }
    }

    /// One open framed region: where to put the bytes back, and the buffer holding them. The Beef
    /// also had to delete that buffer, from the destructor for a region a caller left open.
    private readonly struct Frame
    {
        public Frame(IStream? previous, MemoryStream buffer)
        {
            Previous = previous;
            Buffer = buffer;
        }

        public IStream? Previous { get; }

        public MemoryStream Buffer { get; }
    }
}
