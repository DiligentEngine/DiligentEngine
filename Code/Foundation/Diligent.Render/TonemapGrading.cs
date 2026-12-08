using Diligent.RHI;

namespace Diligent.Render;

/// The display referred grading table, applied after the tone map operator.
///
/// A static cooked texture, whose IDENTITY keys the bind group cache rather than its pointer.
/// A table of fewer than two slices, or an invalid view, disables it.
public struct TonemapGrading
{
    public TextureViewHandle View = TextureViewHandle.Invalid;
    public ulong Uid = 0;
    public float LutSize = 0.0f;
    public float Intensity = 1.0f;

    public TonemapGrading()
    {
    }
}
