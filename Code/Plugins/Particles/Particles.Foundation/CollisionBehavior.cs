using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// Bounces particles off a small set of world planes, spheres and boxes.
///
/// Runs as a behaviour, so it corrects LAST frame's penetration rather than predicting this
/// one: a particle is pushed back to the surface, its inbound normal velocity is reflected by
/// Bounce and its tangential velocity damped by Friction. Optionally it also ages toward
/// death, which is how splashes and sparks die on contact.
///
/// The shape counts are fixed and small on purpose. This is an analytic stand in for a few
/// obvious obstacles, not a physics query.
///
/// Describes ITSELF rather than carrying [Serialized]: the generated body walks every field,
/// and an inline array of shape structs is not something the value dispatcher can write. The
/// hand written body is count bound instead, which is the shape the record wants anyway.
[DisplayName("Collision")]
[Reflect]
public sealed class CollisionBehavior : ParticleBehavior, ISerializable
{
    public const int MaxPlanes = 4;
    public const int MaxSpheres = 4;
    public const int MaxBoxes = 4;

    public Buffer4<CollisionPlane> Planes;
    public Buffer4<CollisionSphere> Spheres;
    public Buffer4<CollisionBox> Boxes;

    /// One by default: the ground at y = 0.
    public int PlaneCount = 1;

    public int SphereCount;
    public int BoxCount;

    /// The particle's own radius, which offsets every surface outward.
    [Description("A particle's, as it meets them")]
    public float Radius;

    /// Normal restitution: nought sticks, one bounces perfectly.
    [Range(0, 1, 0.01f)]
    public float Bounce = 0.5f;

    /// Tangential damping on contact, nought to one.
    [Range(0, 1, 0.01f)]
    public float Friction = 0.1f;

    /// The fraction of its REMAINING life a particle loses per hit, nought to one.
    [Description("The fraction of its life a hit takes")]
    [Range(0, 1, 0.01f)]
    public float LifetimeLoss;

    /// THE SHAPES START AS THEIR OWN DEFAULTS, which the Beef wrote as an array initialiser:
    /// an inline array leaves its elements zeroed, and a zeroed plane has no normal, so each
    /// is set here.
    public CollisionBehavior()
    {
        for (int i = 0; i < MaxPlanes; i++)
        {
            Planes[i] = new CollisionPlane();
        }

        for (int i = 0; i < MaxSpheres; i++)
        {
            Spheres[i] = new CollisionSphere();
        }

        for (int i = 0; i < MaxBoxes; i++)
        {
            Boxes[i] = new CollisionBox();
        }
    }

    public override BehaviorSupport Support => BehaviorSupport.Both;

    public override void DeclareStreams(ParticleStreamContainer streams) =>
        streams.EnsureStream(ParticleStreamId.Velocity, StreamElementType.Float3);

    /// COUNT BOUND, and the counts are clamped on the way in so a malformed record cannot
    /// walk off the fixed arrays.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        SerializeValue(ar, "planeCount", ref PlaneCount);
        SerializeValue(ar, "sphereCount", ref SphereCount);
        SerializeValue(ar, "boxCount", ref BoxCount);
        PlaneCount = Clamp(PlaneCount, 0, MaxPlanes);
        SphereCount = Clamp(SphereCount, 0, MaxSpheres);
        BoxCount = Clamp(BoxCount, 0, MaxBoxes);

        for (int i = 0; i < PlaneCount; i++)
        {
            ar.Key("plane");
            Planes[i].Serialize(ar);
        }

        for (int i = 0; i < SphereCount; i++)
        {
            ar.Key("sphere");
            Spheres[i].Serialize(ar);
        }

        for (int i = 0; i < BoxCount; i++)
        {
            ar.Key("box");
            Boxes[i].Serialize(ar);
        }

        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "bounce", ref Bounce);
        SerializeValue(ar, "friction", ref Friction);
        SerializeValue(ar, "lifetimeLoss", ref LifetimeLoss);
        ar.EndObject();
    }

    public override void Update(ParticleStreamContainer streams,
        ref ParticleUpdateContext context)
    {
        ArgumentNullException.ThrowIfNull(streams);

        CPUStream<Float3>? positions = streams.Positions;
        CPUStream<Float3>? velocities = streams.Velocities;
        if ((positions == null) || (velocities == null))
        {
            return;
        }

        CPUStream<float>? ages = streams.Ages;
        CPUStream<float>? lifetimes = streams.Lifetimes;
        int planes = Min(PlaneCount, MaxPlanes);
        int spheres = Min(SphereCount, MaxSpheres);
        int boxes = Min(BoxCount, MaxBoxes);

        for (int i = 0; i < streams.AliveCount; i++)
        {
            for (int p = 0; p < planes; p++)
            {
                CollisionPlane plane = Planes[p];
                float penetration = Dot(plane.Normal, positions[i]) - plane.Distance - Radius;
                if (penetration < 0.0f)
                {
                    Resolve(ref positions[i], ref velocities[i], plane.Normal, penetration,
                        ages, lifetimes, i);
                }
            }

            for (int s = 0; s < spheres; s++)
            {
                CollisionSphere sphere = Spheres[s];
                Float3 delta = positions[i] - sphere.Center;
                float distance = Length(delta);
                float penetration = distance - sphere.Radius - Radius;

                // A particle at the exact centre has no contact normal to push along.
                if ((penetration < 0.0f) && (distance > 1.0e-4f))
                {
                    Resolve(ref positions[i], ref velocities[i], delta / distance, penetration,
                        ages, lifetimes, i);
                }
            }

            for (int b = 0; b < boxes; b++)
            {
                CollisionBox shape = Boxes[b];
                Float3 delta = positions[i] - shape.Center;
                Float3 extents = new Float3(shape.HalfExtents.X + Radius,
                    shape.HalfExtents.Y + Radius, shape.HalfExtents.Z + Radius);
                Float3 absolute = new Float3(Abs(delta.X), Abs(delta.Y), Abs(delta.Z));
                if ((absolute.X >= extents.X) || (absolute.Y >= extents.Y)
                    || (absolute.Z >= extents.Z))
                {
                    continue;
                }

                // Inside: leave along the axis it is LEAST deep on, which is the nearest
                // face and so the shortest way out.
                float px = extents.X - absolute.X;
                float py = extents.Y - absolute.Y;
                float pz = extents.Z - absolute.Z;
                Float3 normal;
                float depth;
                if ((px <= py) && (px <= pz))
                {
                    normal = new Float3((delta.X < 0.0f) ? -1.0f : 1.0f, 0.0f, 0.0f);
                    depth = px;
                }
                else if (py <= pz)
                {
                    normal = new Float3(0.0f, (delta.Y < 0.0f) ? -1.0f : 1.0f, 0.0f);
                    depth = py;
                }
                else
                {
                    normal = new Float3(0.0f, 0.0f, (delta.Z < 0.0f) ? -1.0f : 1.0f);
                    depth = pz;
                }

                Resolve(ref positions[i], ref velocities[i], normal, -depth, ages, lifetimes, i);
            }
        }
    }

    /// Pushes a penetrating particle out along the contact normal and reflects the part of
    /// its velocity that was heading in.
    private void Resolve(ref Float3 position, ref Float3 velocity, Float3 normal,
        float penetration, CPUStream<float>? ages, CPUStream<float>? lifetimes, int index)
    {
        // Penetration is negative, so this ADDS along the normal.
        position -= normal * penetration;

        float normalSpeed = Dot(velocity, normal);

        // Already leaving. Reflecting here would pull it back in and make a particle that
        // sticks to the surface jitter.
        if (normalSpeed >= 0.0f)
        {
            return;
        }

        Float3 normalVelocity = normal * normalSpeed;
        Float3 tangentVelocity = velocity - normalVelocity;
        velocity = (tangentVelocity * (1.0f - Friction)) - (normalVelocity * Bounce);

        if ((LifetimeLoss > 0.0f) && (ages != null) && (lifetimes != null))
        {
            ages[index] += (lifetimes[index] - ages[index]) * LifetimeLoss;
        }
    }
}
