namespace Diligent.RHI;

public struct PrimitiveState
{
    public PrimitiveTopology Topology = PrimitiveTopology.TriangleList;
    public FrontFace FrontFace = FrontFace.CCW;
    public CullMode CullMode = CullMode.None;
    public FillMode FillMode = FillMode.Solid;

    /// When false, geometry outside the depth range is CLAMPED rather than clipped, which is what
    /// a shadow caster past the near plane needs. Requires the depth clamp feature.
    public bool DepthClipEnabled = true;

    public PrimitiveState()
    {
    }
}
