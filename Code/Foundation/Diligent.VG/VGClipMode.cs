namespace Diligent.VG;

/// How a draw command is clipped.
public enum VGClipMode
{
    None,

    /// A rectangle, which the hardware applies for free.
    Scissor,

    /// An arbitrary path, accumulated into the stencil.
    Stencil,
}
