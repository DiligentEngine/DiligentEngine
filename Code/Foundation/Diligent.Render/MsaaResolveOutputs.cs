using Diligent.RenderGraph;

namespace Diligent.Render;

/// The single sampled depth and auxiliary targets the post stack consumes when a view is
/// multisampled.
public struct MsaaResolveOutputs
{
    public RGHandle Depth = RGHandle.Invalid;
    public RGHandle Normal = RGHandle.Invalid;
    public RGHandle Velocity = RGHandle.Invalid;
    public RGHandle Material = RGHandle.Invalid;
    public RGHandle Albedo = RGHandle.Invalid;

    public MsaaResolveOutputs()
    {
    }

    public bool Valid => Depth.IsValid;
}
