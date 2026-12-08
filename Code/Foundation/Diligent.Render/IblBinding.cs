using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// What the image based lighting precompute exposes to the forward pass.
///
/// The products are PER SCENE, since one frame may render several scenes each with their own
/// environment, and the generation is unique across all of them, so a bind group cache can key on
/// it alone rather than on which scene it came from.
///
/// The graph handles are declared as reads, which is what orders any precompute writes ahead of the
/// shading and barriers them readable.
public struct IblBinding
{
    /// The spherical harmonic diffuse irradiance.
    public BufferHandle ShBuffer = BufferHandle.Invalid;

    /// The prefiltered specular cube, whose mip level stands for roughness.
    public TextureViewHandle PrefilterView = TextureViewHandle.Invalid;

    /// The split sum approximation's lookup table.
    public TextureViewHandle BrdfView = TextureViewHandle.Invalid;

    public float MaxLod = 0.0f;
    public ulong Generation = 0;

    public RGHandle PrefilterHandle = RGHandle.Invalid;
    public RGHandle BrdfHandle = RGHandle.Invalid;
    public RGHandle ShHandle = RGHandle.Invalid;

    public bool Valid = false;

    public IblBinding()
    {
    }
}
