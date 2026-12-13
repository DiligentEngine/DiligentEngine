using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A world space axis aligned box particles bounce off.
public struct CollisionBox
{
    public Float3 Center = new Float3(0, 0, 0);
    public Float3 HalfExtents = new Float3(0.5f, 0.5f, 0.5f);

    public CollisionBox()
    {
    }

    public CollisionBox(Float3 center, Float3 halfExtents)
    {
        Center = center;
        HalfExtents = halfExtents;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "center", ref Center);
        SerializeValue(ar, "halfExtents", ref HalfExtents);
    }
}
