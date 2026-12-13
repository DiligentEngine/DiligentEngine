using Diligent.Core;

namespace Particles;

/// Maps a type to its stream tag, so typed access can be CHECKED rather than a blind cast.
public static class StreamElement
{
    /// The tag for T, or null for a type no stream holds.
    public static StreamElementType? Of<T>()
    {
        if (typeof(T) == typeof(float))
        {
            return StreamElementType.Float;
        }

        if (typeof(T) == typeof(Float2))
        {
            return StreamElementType.Float2;
        }

        if (typeof(T) == typeof(Float3))
        {
            return StreamElementType.Float3;
        }

        if (typeof(T) == typeof(Float4))
        {
            return StreamElementType.Float4;
        }

        if (typeof(T) == typeof(int))
        {
            return StreamElementType.Int32;
        }

        return null;
    }
}
