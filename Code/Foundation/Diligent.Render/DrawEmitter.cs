using System;
using Diligent.RHI;

namespace Diligent.Render;

/// Replaying resolved draws into a command sink.
public static class DrawEmitter
{
    /// Emits one resolved draw into any recording surface, a live pass or an off thread bundle
    /// alike, setting only what differs from the last draw the same state saw.
    ///
    /// PURE COMMAND EMISSION: it touches no shared state, so several of these can run at once, each
    /// with its own encoder and state. A draw with no pipeline or no indices is skipped rather than
    /// recorded, since the path is indexed only.
    public static unsafe void EmitDraw(IRenderCommandEncoder encoder, in ResolvedDraw draw,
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

        EmitGroup(encoder, 0, draw.ViewSet, draw.ViewDynamic, draw.ViewOffset,
            ref state.ViewGroup);
        EmitGroup(encoder, 1, draw.DrawSet, draw.DrawDynamic, draw.DrawOffset,
            ref state.DrawGroup);
        EmitGroup(encoder, 2, draw.MaterialSet, false, 0, ref state.MaterialGroup);
        EmitGroup(encoder, 3, draw.ClusterSet, false, 0, ref state.ClusterGroup);

        if ((draw.AlphaThreshold >= 0.0f) && state.TakeAlphaThreshold(draw.AlphaThreshold))
        {
            GpuCutoutPush push = new GpuCutoutPush
            {
                AlphaThreshold = draw.AlphaThreshold,
            };
            encoder.SetPushConstants(ShaderStage.Fragment, 0, (uint)sizeof(GpuCutoutPush), &push);
        }

        if (draw.VertexBuffer0.IsValid
            && state.Vertex0.Take(draw.VertexBuffer0, draw.VertexOffset0))
        {
            encoder.SetVertexBuffer(0, draw.VertexBuffer0, draw.VertexOffset0);
        }

        if (draw.VertexBuffer1.IsValid
            && state.Vertex1.Take(draw.VertexBuffer1, draw.VertexOffset1))
        {
            encoder.SetVertexBuffer(1, draw.VertexBuffer1, draw.VertexOffset1);
        }

        if (state.TakeIndexBuffer(draw.IndexBuffer, draw.IndexOffset, draw.IndexFormat))
        {
            encoder.SetIndexBuffer(draw.IndexBuffer, draw.IndexFormat, draw.IndexOffset);
        }

        encoder.DrawIndexed(draw.IndexCount, draw.InstanceCount, 0, 0, 0);
    }

    private static void EmitGroup(IRenderCommandEncoder encoder, uint index, BindGroupHandle group,
        bool dynamic, uint offset, ref DrawEmitState.BoundGroup bound)
    {
        if (!group.IsValid || !bound.Take(group, dynamic, offset))
        {
            return;
        }

        if (dynamic)
        {
            ReadOnlySpan<uint> offsets = [offset];
            encoder.SetBindGroup(index, group, offsets);
        }
        else
        {
            encoder.SetBindGroup(index, group, default);
        }
    }
}
