using Diligent.Core;

namespace Diligent.Physics;

/// What a ray or a shape sweep found.
public struct RayHit
{
    public BodyId Body;
    public ulong UserData;
    public Float3 Position;
    public Float3 Normal;
    public float Fraction;

    /// The material slot of the face that was hit, for a cooked TRIANGLE MESH: whatever the
    /// cooker stored per triangle, which is the source mesh's own slot. Nought otherwise.
    public uint Surface;

    public RayHit()
    {
        Body = new BodyId();
        UserData = 0;
        Position = new Float3(0, 0, 0);
        Normal = new Float3(0, 0, 0);
        Fraction = 1.0f;
        Surface = 0;
    }
}
