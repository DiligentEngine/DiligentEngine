using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// The auto exposure inputs the tone map reads: the exposure pass's adapted luminance, and
/// the window it is clamped into.
///
/// An invalid view, or the flag being off, disables it.
public struct TonemapAutoExposure
{
    public bool Enabled = false;

    /// Declared as a read, which orders this after the measure pass.
    public RGHandle Handle = RGHandle.Invalid;

    public TextureViewHandle View = TextureViewHandle.Invalid;
    public ulong Generation = 0;

    /// The middle grey the image is exposed toward.
    public float Key = 0.18f;

    /// The clamp, as LINEAR multipliers.
    public float MinExposure = 0.0625f;
    public float MaxExposure = 16.0f;

    public TonemapAutoExposure()
    {
    }
}
