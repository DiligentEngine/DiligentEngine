using Diligent.RHI;

namespace Diligent.Render;

/// How a render target's resource state is handled.
///
/// The default is the host managed back buffer, which the presenting code owns. An OFFSCREEN
/// target instead gives its texture, so the graph can barrier it, along with the state it is
/// in now and the state to leave it in: shader read to sample it next, copy source to blit it.
///
/// CONSTRUCT IT WITH `new`: both states default to RenderTarget, which is not the zero value.
public struct TargetState
{
    public TextureHandle Texture = TextureHandle.Invalid;
    public ResourceState CurrentState = ResourceState.RenderTarget;
    public ResourceState FinalState = ResourceState.RenderTarget;

    /// The target viewed in its sRGB or UNORM twin format, when its owner made one: what a camera
    /// that blends encoded draws its post tonemap pass and scene overlays through.
    public TextureViewHandle AlternateView = TextureViewHandle.Invalid;

    public TargetState()
    {
    }

    public TargetState(TextureHandle texture, ResourceState currentState,
        ResourceState finalState)
    {
        Texture = texture;
        CurrentState = currentState;
        FinalState = finalState;
    }
}
