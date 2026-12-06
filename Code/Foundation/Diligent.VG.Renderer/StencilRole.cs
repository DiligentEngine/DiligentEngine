namespace Diligent.VG.Renderer;

/// Which part of stencil then cover a pipeline plays.
public enum StencilRole : byte
{
    /// An ordinary colour draw.
    None,

    /// Colour masked; the front face increments and the back decrements, so the stencil counts
    /// the WINDING.
    WriteNonZero,

    /// Colour masked; both faces invert, so the stencil holds the PARITY.
    WriteEvenOdd,

    /// Draw where the stencil says inside, and zero or restore it behind.
    Cover,

    /// Colour masked; turns accumulated winding into the clip mask bit.
    ClipApply,

    /// Colour masked; erases the clip mask over its bounds.
    ClipClear,
}
