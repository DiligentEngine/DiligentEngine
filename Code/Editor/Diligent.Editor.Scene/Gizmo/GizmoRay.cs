using Diligent.Core;

namespace Diligent.Editor.Scene;

public struct GizmoRay
{
    public Float3 Origin = Float3.Zero;
    public Float3 Direction = new Float3(0.0f, 0.0f, -1.0f);

    public GizmoRay()
    {
    }

    public GizmoRay(Float3 origin, Float3 direction)
    {
        Origin = origin;
        Direction = direction;
    }
}
