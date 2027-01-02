namespace Diligent.Render;

using Diligent.Core;
using Diligent.RHI;
using Diligent.Scenes;

/// Everything a SCENE overlay source needs to draw into one view's output.
///
/// Scene tier content is scoped to a scene's rendered output, a heads up display canvas or a
/// billboard: a source registers once, and a shared per view pass calls it with that view's
/// real camera, so the same UI renders wherever the scene renders and projects correctly in
/// each.
///
/// CONSTRUCT IT WITH `new`: the view projection defaults to the identity and the target format
/// to BGRA8Unorm.
public struct SceneOverlayView
{
    /// The scene's identity, a value the renderer never looks inside. A source holding per scene
    /// state matches on it. A value, not the scene: a view kept past its scene must not keep the
    /// scene alive.
    public SceneKey SceneKey = SceneKey.None;

    /// The view's UNJITTERED camera, since overlay content must not swim with the temporal
    /// jitter the scene pass uses.
    public Float4x4 ViewProjection = Float4x4.Identity();
    public Float3 CameraPosition = new Float3(0, 0, 0);

    /// The view's sub rectangle within the target.
    public int ViewportX;
    public int ViewportY;
    public uint ViewportWidth;
    public uint ViewportHeight;

    /// The whole target's extent, in pixels.
    public uint TargetWidth;
    public uint TargetHeight;

    public TextureFormat TargetFormat = TextureFormat.BGRA8Unorm;

    /// The pass draws through a UNORM view of an sRGB target (TargetFormat is that view's), for
    /// a camera that blends encoded (ViewSettings.EncodedBlending): overlays keep colours encoded
    /// and blend them so. False: the target as it is, linear light.
    public bool EncodedTarget;

    /// The pass's depth stencil format, or undefined for a colour only pass. A source may
    /// record stencil work only when this is set AND matches what its own pipelines were
    /// built against.
    public TextureFormat DepthStencilFormat = TextureFormat.Undefined;

    public uint FrameIndex;

    public SceneOverlayView()
    {
    }
}
