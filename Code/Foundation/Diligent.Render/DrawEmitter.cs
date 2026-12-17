using System;
using Diligent.RHI;

namespace Diligent.Render;

/// Replaying resolved draws into a command sink.
public static class DrawEmitter
{
    /// Emits one resolved draw into any recording surface, a live pass or an off thread bundle
    /// alike.
    ///
    /// It records only what `state`, the encoder's own, says differs from the draw before.
    ///
    /// PURE COMMAND EMISSION: it touches no shared state, so several of these can run at once, each
    /// encoder with its own state. A
    /// draw with no pipeline or no indices is skipped rather than recorded, since the path is
    /// indexed only.
    public static unsafe void EmitDraw(IRenderCommandEncoder encoder, ResolvedDraw draw,
        ref DrawEmitState state)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!draw.Pso.IsValid || !draw.IndexBuffer.IsValid)
        {
            return;
        }

        if (state.TakePipeline(draw.Pso))
        {
            encoder.SetPipeline(draw.Pso);
        }

        if (draw.ViewSet.IsValid && state.View.Take(draw.ViewSet, draw.ViewDynamic, draw.ViewOffset))
        {
            if (draw.ViewDynamic)
            {
                ReadOnlySpan<uint> offset = [draw.ViewOffset];
                encoder.SetBindGroup(0, draw.ViewSet, offset);
            }
            else
            {
                encoder.SetBindGroup(0, draw.ViewSet, default);
            }
        }

        if (draw.DrawSet.IsValid && state.Draw.Take(draw.DrawSet, draw.DrawDynamic, draw.DrawOffset))
        {
            if (draw.DrawDynamic)
            {
                ReadOnlySpan<uint> offset = [draw.DrawOffset];
                encoder.SetBindGroup(1, draw.DrawSet, offset);
            }
            else
            {
                encoder.SetBindGroup(1, draw.DrawSet, default);
            }
        }

        if (draw.MaterialSet.IsValid && state.Material.Take(draw.MaterialSet, false, 0))
        {
            encoder.SetBindGroup(2, draw.MaterialSet, default);
        }

        if (draw.ClusterSet.IsValid && state.Cluster.Take(draw.ClusterSet, false, 0))
        {
            encoder.SetBindGroup(3, draw.ClusterSet, default);
        }

        if ((draw.AlphaThreshold >= 0.0f) && state.TakeAlphaThreshold(draw.AlphaThreshold))
        {
            GpuCutoutPush push = new GpuCutoutPush
            {
                AlphaThreshold = draw.AlphaThreshold,
            };
            encoder.SetPushConstants(ShaderStage.Fragment, 0, (uint)sizeof(GpuCutoutPush), &push);
        }

        if (draw.VertexBuffer0.IsValid && state.Vertex0.Take(draw.VertexBuffer0, draw.VertexOffset0))
        {
            encoder.SetVertexBuffer(0, draw.VertexBuffer0, draw.VertexOffset0);
        }

        if (draw.VertexBuffer1.IsValid && state.Vertex1.Take(draw.VertexBuffer1, draw.VertexOffset1))
        {
            encoder.SetVertexBuffer(1, draw.VertexBuffer1, draw.VertexOffset1);
        }

        if (state.TakeIndex(draw.IndexBuffer, draw.IndexOffset, draw.IndexFormat))
        {
            encoder.SetIndexBuffer(draw.IndexBuffer, draw.IndexFormat, draw.IndexOffset);
        }

        encoder.DrawIndexed(draw.IndexCount, draw.InstanceCount, 0, 0, 0);
    }
}
