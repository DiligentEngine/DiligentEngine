using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A world space sphere particles bounce off.
public struct CollisionSphere
{
    public Float3 Center = new Float3(0, 0, 0);
    public float Radius = 1.0f;

    public CollisionSphere()
    {
    }

    public CollisionSphere(Float3 center, float radius)
    {
        Center = center;
        Radius = radius;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "center", ref Center);
        SerializeValue(ar, "radius", ref Radius);
    }
}
