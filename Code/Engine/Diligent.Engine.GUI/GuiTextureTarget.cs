using Diligent.GUI;
using Diligent.RHI;
using Diligent.Scenes;
using Diligent.VG.Renderer;

namespace Diligent.Engine.GUI;

/// A texture a canvas or a panel draws into: the sampled texture, and the multisampled colour and
/// stencil its pass resolves from (none: a plain pass straight into it). The render state's.
public sealed class GuiTextureTarget
{
    /// Whose: the texture root it is drawn from. Compared, never followed.
    public SceneRoot? Root;

    /// BORROWED, compared by identity only: the scene may be gone by the sweep.
    public Scene? Scene;

    public EntityHandle Entity = EntityHandle.Invalid;

    public TextureHandle Texture = TextureHandle.Invalid;

    public TextureViewHandle View = TextureViewHandle.Invalid;

    /// Disposed by the render state before the device goes (GuiRenderState.Release).
    public VGPassTargets Pass { get; } = new VGPassTargets();

    public bool Multisampled;

    public uint Width;

    public uint Height;

    public ResourceState State = ResourceState.Undefined;

    /// Drawn this frame; an unseen one goes at the end of RenderTextures.
    public bool Seen;
}
