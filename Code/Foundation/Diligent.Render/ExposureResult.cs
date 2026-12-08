using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// What the exposure measurement leaves behind: the adapted value as a graph handle, so the
/// tonemap's read is a proper edge, and the raw view and a generation for its bind group.
public struct ExposureResult
{
    public RGHandle Handle = default;
    public TextureViewHandle View = TextureViewHandle.Invalid;

    /// Bumps when the underlying texture changes, so a cached bind group knows to rebuild.
    public ulong Generation = 0;

    public ExposureResult()
    {
    }
}
