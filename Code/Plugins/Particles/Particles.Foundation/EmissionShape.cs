using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// The volume a system spawns into: a tagged shape that answers a position and an outward
/// direction for one particle.
[Reflect]
public struct EmissionShape
{
    // Each measure where its shape uses it (VisibleWhen of the type's raw value: 0 a point, 1 a
    // sphere, 2 a hemisphere, 3 a box, 4 a cone, 5 a ring, 6 a circle, 7 an edge).
    [DisplayName("Shape")]
    public EmissionShapeType Type = EmissionShapeType.Point;

    /// Sphere, hemisphere, cone, ring and circle. For an edge, its half length.
    [VisibleWhen("Type=1,2,4,5,6,7")]
    [Description("An edge's half its length")]
    public float Radius = 1.0f;

    /// A box's half extents.
    [DisplayName("Half Extents")]
    [VisibleWhen("Type=3")]
    public Float3 Extents = new Float3(1, 1, 1);

    /// A cone's half angle, in radians.
    [Description("The cone's half angle, in radians")]
    [VisibleWhen("Type=4")]
    public float Angle = 0.7853982f;

    /// How much of the full turn is used, nought to one, which is what makes an arc rather
    /// than a full ring.
    [Description("How much of the way round it emits")]
    [Range(0, 1, 0.01f)]
    [VisibleWhen("Type=1,2,4,5,6")]
    public float Arc = 1.0f;

    /// Whether a sphere, ring or circle spawns on its SURFACE rather than throughout.
    [DisplayName("From Its Surface")]
    [VisibleWhen("Type=1,2,6")]
    public bool EmitFromShell;

    public EmissionShape()
    {
    }

    public static EmissionShape Point() => new EmissionShape();

    public static EmissionShape Sphere(float radius, bool shell = false) => new EmissionShape
    {
        Type = EmissionShapeType.Sphere,
        Radius = radius,
        EmitFromShell = shell,
    };

    public static EmissionShape Box(Float3 extents) => new EmissionShape
    {
        Type = EmissionShapeType.Box,
        Extents = extents,
    };

    public static EmissionShape Cone(float radius, float angle) => new EmissionShape
    {
        Type = EmissionShapeType.Cone,
        Radius = radius,
        Angle = angle,
    };

    public static EmissionShape Circle(float radius, bool shell = false) => new EmissionShape
    {
        Type = EmissionShapeType.Circle,
        Radius = radius,
        EmitFromShell = shell,
    };

    public static EmissionShape Ring(float radius) => new EmissionShape
    {
        Type = EmissionShapeType.Ring,
        Radius = radius,
    };

    public static EmissionShape Edge(float halfLength) => new EmissionShape
    {
        Type = EmissionShapeType.Edge,
        Radius = halfLength,
    };

    /// One spawn: a position before the emitter's own offset, and a normalised direction.
    public void Sample(ref Diligent.Core.Random rng, out Float3 outPosition,
        out Float3 outDirection)
    {
        float tau = 6.2831853f * Clamp(Arc, 0.0f, 1.0f);

        switch (Type)
        {
            case EmissionShapeType.Sphere:
            case EmissionShapeType.Hemisphere:
            {
                // A uniform point on the sphere comes from a uniform HEIGHT and a uniform angle,
                // not from two uniform angles, which would crowd the poles.
                float cosMin = (Type == EmissionShapeType.Hemisphere) ? 0.0f : -1.0f;
                float z = rng.NextFloat(cosMin, 1.0f);
                float phi = rng.NextFloat(0.0f, tau);
                float r = Sqrt(1.0f - (z * z));
                Float3 direction = new Float3(r * Cos(phi), r * Sin(phi), z);

                // The cube root is what spreads a volume evenly: a uniform radius would crowd
                // the centre, since the outer shells hold more space.
                outPosition = direction * (EmitFromShell
                    ? Radius
                    : Radius * Pow(rng.NextFloat(), 1.0f / 3.0f));
                outDirection = direction;
                break;
            }

            case EmissionShapeType.Box:
                outPosition = new Float3(rng.NextFloat(-Extents.X, Extents.X),
                    rng.NextFloat(-Extents.Y, Extents.Y),
                    rng.NextFloat(-Extents.Z, Extents.Z));
                outDirection = OutwardOrUp(outPosition);
                break;

            case EmissionShapeType.Cone:
            {
                float phi = rng.NextFloat(0.0f, tau);

                // The square root spreads a disc evenly, for the same reason the cube root does
                // a sphere.
                float rr = Radius * Sqrt(rng.NextFloat());
                outPosition = new Float3(rr * Cos(phi), 0.0f, rr * Sin(phi));
                float spread = Sin(Angle);
                outDirection = Normalized(new Float3(spread * Cos(phi), Cos(Angle),
                    spread * Sin(phi)));
                break;
            }

            case EmissionShapeType.Ring:
            {
                float phi = rng.NextFloat(0.0f, tau);
                outPosition = new Float3(Radius * Cos(phi), 0.0f, Radius * Sin(phi));
                outDirection = OutwardOrUp(outPosition);
                break;
            }

            case EmissionShapeType.Circle:
            {
                float phi = rng.NextFloat(0.0f, tau);
                float rr = EmitFromShell ? Radius : Radius * Sqrt(rng.NextFloat());
                outPosition = new Float3(rr * Cos(phi), 0.0f, rr * Sin(phi));
                outDirection = OutwardOrUp(outPosition);
                break;
            }

            case EmissionShapeType.Edge:
                outPosition = new Float3(rng.NextFloat(-Radius, Radius), 0.0f, 0.0f);
                outDirection = Float3.UnitY;
                break;

            default:
                outPosition = Float3.Zero;
                outDirection = Float3.UnitY;
                break;
        }
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("type");
        SerializeEnum(ar, ref Type);
        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "extents", ref Extents);
        SerializeValue(ar, "angle", ref Angle);
        SerializeValue(ar, "arc", ref Arc);
        SerializeValue(ar, "emitFromShell", ref EmitFromShell);
    }

    /// Away from the origin, or straight up when the spawn landed ON it and there is no
    /// outward to speak of.
    private static Float3 OutwardOrUp(Float3 position) =>
        (LengthSquared(position) > 1.0e-6f) ? Normalized(position) : Float3.UnitY;
}
