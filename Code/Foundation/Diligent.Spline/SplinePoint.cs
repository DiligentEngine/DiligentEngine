using Diligent.Core;
using Diligent.Core.Serialization;

namespace Diligent.Spline;

/// One authored point: a position and its two handles.
///
/// Handles are RELATIVE to the position and are STORED rather than derived at evaluation time.
/// UpdateAutoHandles resolves the Auto ones after an edit, which is what makes evaluation and
/// serialization deterministic instead of dependent on when they last ran.
public struct SplinePoint
{
    public Float3 Position;

    /// Toward the previous point.
    public Float3 InHandle;

    /// Toward the next point.
    public Float3 OutHandle;

    public SplineHandleMode Mode;

    public SplinePoint(Float3 position, SplineHandleMode mode = SplineHandleMode.Auto)
    {
        Position = position;
        InHandle = Float3.Zero;
        OutHandle = Float3.Zero;
        Mode = mode;
    }

    /// Describes itself, so a type holding a point picks this up through the generated body's
    /// self serializing escape hatch rather than needing Core to know what a spline point is.
    ///
    /// It does NOT implement ISerializable, and the Beef did not declare an interface either: the
    /// generator's self-serializing path calls this method directly on the field, so an interface
    /// would add nothing but a box every time a point was written. That is what DLG0004 is about.
    ///
    /// Serializing.Serialize is spelled out because this type's own member is called Serialize,
    /// and a member wins over an imported one.
    public void Serialize(ISerializer ar)
    {
        ar.Key("position");
        Serializing.Serialize(ar, ref Position);
        ar.Key("in");
        Serializing.Serialize(ar, ref InHandle);
        ar.Key("out");
        Serializing.Serialize(ar, ref OutHandle);
        ar.Key("mode");
        Serializing.SerializeEnum(ar, ref Mode);
    }
}
