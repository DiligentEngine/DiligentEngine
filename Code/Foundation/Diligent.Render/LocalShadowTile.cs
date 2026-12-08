using Diligent.Core;

namespace Diligent.Render;

/// One local light's tile in the shadow atlas: where it sits, what it looks along, and the
/// sphere its casters are culled against.
public struct LocalShadowTile
{
    public Float4x4 ViewProjection = Float4x4.Identity();
    public uint X = 0;
    public uint Y = 0;
    public uint Width = 0;
    public uint Height = 0;

    /// The light's own position and reach, which is what a caster is tested against.
    public Float3 CullCenter = new Float3(0, 0, 0);
    public float CullRadius = 0.0f;

    public LocalShadowTile()
    {
    }
}
