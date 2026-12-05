using System;
using System.Runtime.InteropServices;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Core.IO;

/// Read, write and seek over a sequence of bytes.
///
/// Read and Write report the count actually transferred, which may fall short at the end of the
/// stream or on error, rather than each returning a Result or throwing. The callers that care
/// about a short transfer are <see cref="BinaryReader"/> and <see cref="BinaryWriter"/>, and they
/// accumulate it into one sticky flag rather than testing every call.
///
/// The Beef made this an abstract CLASS rather than an interface, because a Beef extension on an
/// interface only resolves when the static type IS the interface, so the typed conveniences
/// below would have been unreachable through a FileStream or a
/// <see cref="MemoryStream"/> held as itself, which is how streams are usually held. C# has no
/// such rule: an extension method on an interface resolves through any type that implements it.
/// So the name is honest here and this is an interface, which also leaves a stream free to
/// inherit from something else.
///
/// It is deliberately NOT <see cref="System.IO.Stream"/>. That contract throws where this one
/// answers: a seek out of range is -1 here and an exception there, an unopenable file is
/// <see cref="IsValid"/> false rather than a throwing constructor. The engine above is written
/// against the answering contract. Where a framework consumer needs a real
/// <see cref="System.IO.Stream"/>, an adapter over this is the cheap half of the job; nothing
/// needs one yet, so there is none.
public interface IStream
{
    /// False once the stream is unusable: a file that failed to open, or one closed since.
    bool IsValid { get; }

    int Read(Span<byte> destination);

    int Write(ReadOnlySpan<byte> source);

    /// The new absolute position, or -1 if the target was out of range.
    long Seek(long offset, SeekOrigin origin);

    long Tell();

    long Size();
}

/// One value at a time over any <see cref="IStream"/>.
///
/// Members of the Beef's abstract class; extension methods here, which is what keeps them
/// reachable through a stream held as its own type now that <see cref="IStream"/> is an
/// interface.
public static class StreamExtensions
{
    /// Writes one value as stored. False on a short write.
    ///
    /// The Beef said `where T : struct`, the strongest thing it could say about "trivially
    /// copyable", which still admitted a struct holding a reference. C# can say exactly what was
    /// meant: `unmanaged` is a value type with no managed reference anywhere inside it, so what
    /// goes to the stream is the whole value and never a pointer that will not mean anything when
    /// it is read back.
    public static bool WriteValue<T>(this IStream stream, in T value)
        where T : unmanaged
    {
        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value));
        return stream.Write(bytes) == bytes.Length;
    }

    /// Reads one value as stored. False on a short read.
    ///
    /// The Beef left the value unspecified on a short read; an `out` parameter has to be assigned
    /// on every path, so it is zeroed first and then holds whatever bytes did arrive. Either way
    /// it is not to be read when this returns false.
    public static bool ReadValue<T>(this IStream stream, out T value)
        where T : unmanaged
    {
        value = default;
        Span<byte> bytes = MemoryMarshal.AsBytes(new Span<T>(ref value));
        return stream.Read(bytes) == bytes.Length;
    }
}
