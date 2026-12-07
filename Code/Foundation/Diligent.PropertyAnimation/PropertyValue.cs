using Diligent.Core;

namespace Diligent.PropertyAnimation;

/// What a track animates.
///
/// A float, a vector and a colour are PER COMPONENT SCALAR CURVES; a rotation is keyframed
/// quaternions, spherically interpolated. Never per component Euler angles: interpolating those
/// independently does not describe the rotation between two orientations at all.
public enum TrackValueKind : byte
{
    Float,
    Float3,
    Quat,
    Color,
}

public static class TrackValueKinds
{
    /// How many scalar channels a kind drives. A rotation drives NONE: it uses its own keys rather
    /// than curves.
    ///
    /// The Beef put this on the enum itself, which C# cannot do, so it is an extension here rather
    /// than a property.
    public static uint ChannelCount(this TrackValueKind kind) =>
        kind switch
        {
            TrackValueKind.Float => 1,
            TrackValueKind.Float3 => 3,
            TrackValueKind.Color => 4,
            _ => 0,
        };
}

/// One sampled property value.
///
/// A PLAIN VALUE rather than a boxed one: every kind a track animates fits in four floats, so a
/// sample costs nothing to make and nothing to free. Sampling happens per track per frame, and a
/// boxed value would allocate for anything wider than a machine word.
public struct PropertyValue
{
    public TrackValueKind Kind;

    /// The channels, as many as the kind uses. A rotation stores its four components here.
    public Float4 Channels;

    /// False for a target that could not be read at all, which is what tells a merge to fall back
    /// to nought rather than to a value that was never there.
    public bool HasValue;

    public PropertyValue()
    {
        Kind = TrackValueKind.Float;
        Channels = new Float4(0, 0, 0, 0);
        HasValue = false;
    }

    /// Nothing at all, which is what an unresolved binding or an unreadable target answers.
    ///
    /// `new`, not `default`: the field initialisers are the empty value, and `default` would
    /// happen to agree today while silently diverging the moment one of them changes.
    public static PropertyValue Empty => new PropertyValue();

    public readonly float Scalar => Channels.X;

    public readonly Float3 Vector => new Float3(Channels.X, Channels.Y, Channels.Z);

    public readonly Color Color => new Color(Channels.X, Channels.Y, Channels.Z, Channels.W);

    public readonly Quaternion Rotation =>
        new Quaternion(Channels.X, Channels.Y, Channels.Z, Channels.W);

    public static PropertyValue FromFloat(float value) =>
        new PropertyValue
        {
            Kind = TrackValueKind.Float,
            Channels = new Float4(value, 0, 0, 0),
            HasValue = true,
        };

    public static PropertyValue FromFloat3(Float3 value) =>
        new PropertyValue
        {
            Kind = TrackValueKind.Float3,
            Channels = new Float4(value.X, value.Y, value.Z, 0),
            HasValue = true,
        };

    public static PropertyValue FromColor(Color value) =>
        new PropertyValue
        {
            Kind = TrackValueKind.Color,
            Channels = new Float4(value.R, value.G, value.B, value.A),
            HasValue = true,
        };

    public static PropertyValue FromQuaternion(Quaternion value) =>
        new PropertyValue
        {
            Kind = TrackValueKind.Quat,
            Channels = new Float4(value.X, value.Y, value.Z, value.W),
            HasValue = true,
        };
}

/// One rotation keyframe. The segments between them are spherically interpolated, along the
/// shorter arc.
public struct QuatKey
{
    public float Time;
    public Quaternion Value;

    public QuatKey()
    {
        Time = 0.0f;
        Value = Quaternion.Identity;
    }

    public QuatKey(float time, Quaternion value)
    {
        Time = time;
        Value = value;
    }
}
