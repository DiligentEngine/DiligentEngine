using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// The ambient the forward lit a view's scene with, which a GI hit replaces: the scene's SH sky
/// (when its environment lighting is active; else none) scaled by its diffuse dimmer, plus the
/// flat fill, and the camera's world matrix to take the G-buffer's view space normal to world
/// space, where the SH sky is.
public struct SsgiSky
{
    /// The scene's SH9 irradiance; invalid is none.
    public BufferHandle ShBuffer = BufferHandle.Invalid;

    /// Read by the composite, which orders the SH bake ahead of it.
    public RGHandle ShHandle = RGHandle.Invalid;

    /// The environment context's, a key of the composite's bind group.
    public ulong Generation = 0;

    /// The environment's sky lighting dimmer.
    public float IblDiffuse = 1.0f;

    /// The flat fill, linear.
    public Float3 Ambient = new Float3(0.0f, 0.0f, 0.0f);

    public Float4x4 ViewToWorld = Float4x4.Identity();

    public SsgiSky()
    {
    }
}
