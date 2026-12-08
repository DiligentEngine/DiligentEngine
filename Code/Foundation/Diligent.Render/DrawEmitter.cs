using System;
using Diligent.RHI;

namespace Diligent.Render;

/// Replaying resolved draws into a command sink.
public static class DrawEmitter
{
    /// Emits one resolved draw into any recording surface, a live pass or an off thread bundle
    /// alike.
    ///
    /// PURE COMMAND EMISSION: it touches no shared state, so several of these can run at once. A
    /// draw with no pipeline or no indices is skipped rather than recorded, since the path is
    /// indexed only.
    public static unsafe void EmitDraw(IRenderCommandEncoder encoder, ResolvedDraw draw)
    {
        ArgumentNullException.ThrowIfNull(encoder);

        if (!draw.Pso.IsValid || !draw.IndexBuffer.IsValid)
        {
            return;
        }

        encoder.SetPipeline(draw.Pso);

        if (draw.ViewSet.IsValid)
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

        if (draw.DrawSet.IsValid)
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

        if (draw.MaterialSet.IsValid)
        {
            encoder.SetBindGroup(2, draw.MaterialSet, default);
        }

        if (draw.ClusterSet.IsValid)
        {
            encoder.SetBindGroup(3, draw.ClusterSet, default);
        }

        if (draw.AlphaThreshold >= 0.0f)
        {
            GpuCutoutPush push = new GpuCutoutPush
            {
                AlphaThreshold = draw.AlphaThreshold,
            };
            encoder.SetPushConstants(ShaderStage.Fragment, 0, (uint)sizeof(GpuCutoutPush), &push);
        }

        if (draw.VertexBuffer0.IsValid)
        {
            encoder.SetVertexBuffer(0, draw.VertexBuffer0, draw.VertexOffset0);
        }

        if (draw.VertexBuffer1.IsValid)
        {
            encoder.SetVertexBuffer(1, draw.VertexBuffer1, draw.VertexOffset1);
        }

        encoder.SetIndexBuffer(draw.IndexBuffer, draw.IndexFormat, draw.IndexOffset);
        encoder.DrawIndexed(draw.IndexCount, draw.InstanceCount, 0, 0, 0);
    }
}
