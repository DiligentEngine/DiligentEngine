using Diligent.RHI;

namespace Diligent.VG.Renderer;

/// What the HOST's render target looks like.
///
/// Both values apply to EVERY pipeline, not only the stencil ones: a pipeline must match the pass
/// it is used in, so one pipeline declaring the attachment and another not is a mismatch rather
/// than an optimisation.
public struct VGTargetConfig
{
    /// Above one means the host renders into a multisampled target and resolves it itself.
    public uint SampleCount = 1;

    /// Anything but Undefined means the pass carries that attachment, with the stencil cleared to
    /// zero by the host. That is what unlocks the stencil then cover fills.
    public TextureFormat DepthStencilFormat = TextureFormat.Undefined;

    /// Encoded: the target format given to Initialize is the UNORM twin of an sRGB target (a view
    /// of it), and the shaders keep colours encoded (VGBlendSpace).
    public VGBlendSpace BlendSpace = VGBlendSpace.Linear;

    public VGTargetConfig()
    {
    }
}
