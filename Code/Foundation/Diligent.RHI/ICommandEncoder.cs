using System;

namespace Diligent.RHI;

/// Records GPU work: passes, barriers, copies, queries and debug labels.
///
/// Ray tracing support is asked for by CASTING to IRayTracingEncoderExt, which an encoder
/// implements only if it has it.
public interface ICommandEncoder
{
    IRenderPassEncoder BeginRenderPass(RenderPassDesc desc);

    IComputePassEncoder BeginComputePass(string? label = null);

    /// Begins a bundle on THIS encoder's pool. A convenience for the pool's own call: the bundle
    /// is owned by the pool and lives until its next reset. Null when the backend has no bundles.
    IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc);

    void Barrier(BarrierGroup group);

    /// One texture between two states. Provided here rather than left to callers because a single
    /// transition is the overwhelmingly common case and building a group by hand for it is noise.
    void TransitionTexture(TextureHandle texture, ResourceState oldState, ResourceState newState)
    {
        TextureBarrier barrier = new TextureBarrier();
        barrier.Texture = texture;
        barrier.OldState = oldState;
        barrier.NewState = newState;

        // The one barrier lives on this frame's stack, as the Beef's did, which is why
        // BarrierGroup keeps spans where the other descriptors hold memory: a convenience called
        // once per transition must not allocate.
        Span<TextureBarrier> one = stackalloc TextureBarrier[1];
        one[0] = barrier;

        scoped BarrierGroup group = new BarrierGroup();
        group.TextureBarriers = one;
        Barrier(group);
    }

    void TransitionBuffer(BufferHandle buffer, ResourceState oldState, ResourceState newState)
    {
        BufferBarrier barrier = new BufferBarrier();
        barrier.Buffer = buffer;
        barrier.OldState = oldState;
        barrier.NewState = newState;

        Span<BufferBarrier> one = stackalloc BufferBarrier[1];
        one[0] = barrier;

        scoped BarrierGroup group = new BarrierGroup();
        group.BufferBarriers = one;
        Barrier(group);
    }

    void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst, ulong dstOffset,
        ulong size);

    void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region);

    void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region);

    void CopyTextureToTexture(TextureHandle src, TextureHandle dst, TextureCopyRegion region);

    /// A SCALED copy, unlike CopyTextureToTexture, so source and destination need not match in
    /// size.
    void Blit(TextureHandle src, TextureHandle dst);

    void GenerateMipmaps(TextureHandle texture);

    /// Resolves a multisampled texture into a single sampled one.
    void ResolveTexture(TextureHandle src, TextureHandle dst);

    void ResetQuerySet(QuerySetHandle querySet, uint first, uint count);

    void WriteTimestamp(QuerySetHandle querySet, uint index);

    /// Counts pipeline statistics (DeviceFeatures.PipelineStatisticsQueries) into query index of
    /// a PipelineStatistics set, from Begin to End, both outside any pass (one may span whole
    /// passes). One statistics query at a time: they do not nest.
    void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index);

    void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index);

    /// Copies query results into a buffer, which is how they are read back: count results from
    /// dstOffset, each IDevice.QueryResultSize(type) bytes apart.
    void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count, BufferHandle dst,
        ulong dstOffset);

    void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1);

    void EndDebugLabel();

    void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1);

    /// Ends recording and returns the immutable buffer to submit.
    ICommandBuffer Finish();
}
