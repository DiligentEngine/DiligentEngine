using System;
using System.Threading;

namespace Diligent.Imaging;

/// What every kind of image data can answer, whether it owns its pixels or points at someone
/// else's.
///
/// An abstract class rather than an interface because the instance id below needs state. The
/// Beef's other reason, that a Beef extension on an interface only resolves through the
/// interface's own static type, has no C# counterpart.
public abstract class ImageData
{
    private static long s_nextInstanceId;

    /// A process unique id, minted per constructed instance.
    ///
    /// A GPU cache keys on THIS, never on the image reference. The Beef's reason was that after a
    /// delete the allocator can hand a new image the same address, so a pointer-only key serves
    /// the dead image's texture; a reference cannot dangle here, but keying on one roots the
    /// image for as long as the cache lives, and `RuntimeHelpers.GetHashCode` is not unique. An
    /// id is a key a cache can hold without owning what it describes.
    public ulong InstanceId { get; } = (ulong)Interlocked.Increment(ref s_nextInstanceId);

    public abstract uint Width { get; }

    public abstract uint Height { get; }

    public abstract PixelFormat Format { get; }

    public abstract ImageColorSpace ColorSpace { get; }

    public abstract Span<byte> PixelData { get; }
}
