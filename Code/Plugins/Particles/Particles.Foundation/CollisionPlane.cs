using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A world space half space. A point with Dot(Normal, p) below Distance is BEHIND the plane,
/// which is what counts as penetrating it.
public struct CollisionPlane
{
    public Float3 Normal = new Float3(0, 1, 0);
    public float Distance;

    public CollisionPlane()
    {
    }

    public CollisionPlane(Float3 normal, float distance)
    {
        Normal = normal;
        Distance = distance;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "normal", ref Normal);
        SerializeValue(ar, "distance", ref Distance);
    }
}
