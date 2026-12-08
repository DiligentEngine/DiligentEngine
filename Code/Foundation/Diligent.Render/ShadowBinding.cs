using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// What the shadow passes expose to the forward pass.
public struct ShadowBinding
{
    /// The cascade depth ARRAY, holding every view's layers.
    public TextureViewHandle SampleView = TextureViewHandle.Invalid;

    /// Declared as a read, which orders the cascade writes ahead of the shading.
    public RGHandle Handle = RGHandle.Invalid;

    /// THIS view's cascades.
    public ShadowCascades Cascades = new ShadowCascades();

    /// And its first layer of the shared array.
    public uint LayerBase = 0;

    public bool Valid = false;

    /// The local light atlas: ONE physical atlas shared by every view, with its tile space and
    /// its entry buffer PARTITIONED PER SCENE, because an editor renders several scenes side
    /// by side in one frame and extraction assigns each caster's index relative to its scene.
    public RGHandle AtlasHandle = RGHandle.Invalid;
    public bool AtlasValid = false;
    public uint LocalShadowEntryBase = 0;

    public ShadowBinding()
    {
    }

    public bool HasCascades => Valid && SampleView.IsValid;

    /// True whenever the cascade map EXISTS this frame, even for a view whose scene has no
    /// directional caster.
    ///
    /// The set is bound frame globally and the shader samples it unconditionally, so EVERY
    /// pass has to declare the read: one that does not executes against layers another view's
    /// cascade pass has just left in an attachment layout.
    public bool MapBound => SampleView.IsValid;
}
