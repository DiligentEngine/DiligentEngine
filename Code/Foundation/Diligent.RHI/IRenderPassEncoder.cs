using System;

namespace Diligent.RHI;

/// Records draws inside a render pass: the shared surface, plus the pass level dynamic state,
/// queries, bundle execution, and ending the pass.
///
/// Mesh shader support is asked for by CASTING to IMeshShaderPassExt, which an encoder implements
/// only if it has it.
public interface IRenderPassEncoder : IRenderCommandEncoder
{
    void SetViewport(float x, float y, float width, float height, float minDepth = 0.0f,
        float maxDepth = 1.0f);

    /// Clipped to the pass's render area: a rect reaching past the target (a world space UI panel
    /// half off screen) draws what is on it.
    void SetScissor(int x, int y, uint width, uint height);

    /// The colour BlendFactor.Constant reads.
    void SetBlendConstant(float r, float g, float b, float a);

    void SetStencilReference(uint reference);

    /// Replays pre recorded bundles into this pass, in order. The pass must have been begun with
    /// RenderPassContents.SecondaryCommandBuffers.
    void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles);

    void WriteTimestamp(QuerySetHandle querySet, uint index);

    void BeginOcclusionQuery(QuerySetHandle querySet, uint index);

    void EndOcclusionQuery(QuerySetHandle querySet, uint index);

    void End();
}
