using System;
using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.RenderGraph.Tests;

/// A command encoder that RECORDS the barriers and stubs the rest.
///
/// The barrier solver's whole job is deciding what to emit, so what it emitted is the thing to
/// assert on. A real backend would swallow that decision into a command buffer.
internal sealed class RecordingEncoder : ICommandEncoder
{
    public List<TextureBarrier> TextureBarriers { get; } = [];

    public List<BufferBarrier> BufferBarriers { get; } = [];

    /// Each render pass begun, as it was described: the attachments' views.
    public List<RenderPassDesc> RenderPasses { get; } = [];

    /// How many separate groups were flushed, which is how many pipeline stalls there are.
    public int GroupCount { get; set; }

    /// When set, render passes begin on this encoder, so a whole graph can execute through.
    /// BORROWED.
    public ICommandEncoder? Inner { get; set; }

    /// When set, a render target moved to shader read is logged here as "target->shader-read",
    /// beside whatever the passes log. BORROWED.
    public List<string>? Log { get; set; }

    public void Clear()
    {
        TextureBarriers.Clear();
        RenderPasses.Clear();
        BufferBarriers.Clear();
        GroupCount = 0;
    }

    public void Barrier(BarrierGroup group)
    {
        GroupCount++;
        foreach (TextureBarrier barrier in group.TextureBarriers)
        {
            TextureBarriers.Add(barrier);
            if ((Log != null) && (barrier.OldState == ResourceState.RenderTarget)
                && (barrier.NewState == ResourceState.ShaderRead))
            {
                Log.Add("target->shader-read");
            }
        }

        foreach (BufferBarrier barrier in group.BufferBarriers)
        {
            BufferBarriers.Add(barrier);
        }
    }

    // ---- everything else is a stub: none of it is what these tests are about ----

    /// The Beef answered null without an Inner; the interface here says a pass, so a call with
    /// nothing behind it is the mistake it sounds like rather than a null to trip over later.
    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        RenderPasses.Add(desc);
        return (Inner != null)
            ? Inner.BeginRenderPass(desc)
            : throw new InvalidOperationException("RecordingEncoder has no Inner encoder");
    }

    public IComputePassEncoder BeginComputePass(string? label = null) =>
        (Inner != null)
            ? Inner.BeginComputePass(label)
            : throw new InvalidOperationException("RecordingEncoder has no Inner encoder");

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc) => null;

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
    }

    public void Blit(TextureHandle src, TextureHandle dst)
    {
    }

    public void GenerateMipmaps(TextureHandle texture)
    {
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
    }

    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count, BufferHandle dst,
        ulong dstOffset)
    {
    }

    public void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
    }

    public void EndDebugLabel()
    {
    }

    public void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
    }

    public ICommandBuffer Finish() =>
        throw new NotSupportedException("RecordingEncoder records nothing to submit");
}
