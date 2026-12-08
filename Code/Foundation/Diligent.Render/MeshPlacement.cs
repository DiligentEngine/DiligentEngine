using Diligent.Core;

namespace Diligent.Render;

/// One object's new place, for MeshScene.SetTransforms.
public struct MeshPlacement
{
    public MeshObjectHandle Object = new MeshObjectHandle();
    public Float4x4 World = Float4x4.Identity();
    public AABB LocalBounds = new AABB();

    public MeshPlacement()
    {
    }

    public MeshPlacement(MeshObjectHandle objectHandle, Float4x4 world, AABB localBounds)
    {
        Object = objectHandle;
        World = world;
        LocalBounds = localBounds;
    }
}
