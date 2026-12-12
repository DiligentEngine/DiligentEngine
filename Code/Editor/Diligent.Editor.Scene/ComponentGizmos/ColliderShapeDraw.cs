using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// A collider's shape parameters, gathered from whichever component carries them.
public struct ColliderShapeDraw
{
    public ShapeKind Shape = ShapeKind.Box;
    public Float3 HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
    public float Radius = 0.5f;
    public float HalfHeight = 0.5f;
    public float PlaneHalfExtent = 1000.0f;
    public CollisionShape? Cooked;
    public Diligent.Heightfield.Heightfield? Heightfield;

    public ColliderShapeDraw()
    {
    }
}
