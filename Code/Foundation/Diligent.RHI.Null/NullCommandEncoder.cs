using System;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// Records nothing, and implements the ray tracing seam so a caller casting to
/// IRayTracingEncoderExt succeeds.
///
/// It OWNS one of each sub encoder and hands the same one back every time. A stub has no per pass
/// state to keep apart, and reusing them keeps the null backend allocation free once a pool
/// exists, which is what a headless test loop wants.
public sealed unsafe class NullCommandEncoder : ICommandEncoder, IRayTracingEncoderExt
{
    private readonly NullRenderPassEncoder m_renderPass = new NullRenderPassEncoder();
    private readonly NullComputePassEncoder m_computePass = new NullComputePassEncoder();
    private readonly NullRenderBundleEncoder m_bundleEncoder = new NullRenderBundleEncoder();
    private readonly NullCommandBuffer m_commandBuffer = new NullCommandBuffer();

    /// The device's counts, BORROWED; null counts nothing.
    private readonly DeviceCounterBlock? m_counters;

    /// Open from the pool's CreateEncoder to Finish.
    public ulong Recording;

    /// The depth stencil view the last pass begun on it attached (Invalid for none), so a test can
    /// see what a pass was given.
    public TextureViewHandle LastDepthStencilView = TextureViewHandle.Invalid;

    /// `pipelines` is the device's table, BORROWED, which the render pass looks bound pipelines up
    /// in; null looks nothing up.
    public NullCommandEncoder(DeviceCounterBlock? counters = null,
        ResourceTable<RenderPipelineTag, NullRenderPipeline>? pipelines = null)
    {
        m_counters = counters;
        m_renderPass.Counters = counters;
        m_renderPass.Pipelines = pipelines;
        m_computePass.Counters = counters;
    }

    /// The pool reaches this to end what it recorded when the pool is reset.
    public NullCommandBuffer CommandBuffer => m_commandBuffer;

    /// The pool reaches this to answer its own CreateRenderBundleEncoder.
    public NullRenderBundleEncoder BundleEncoder => m_bundleEncoder;

    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        m_counters?.RenderPass();
        LastDepthStencilView = desc.DepthStencilAttachment.HasValue
            ? desc.DepthStencilAttachment.Value.View
            : TextureViewHandle.Invalid;
        return m_renderPass;
    }

    public IComputePassEncoder BeginComputePass(string? label = null)
    {
        m_counters?.ComputePass();
        return m_computePass;
    }

    public IRenderBundleEncoder CreateRenderBundleEncoder(RenderBundleDesc desc) =>
        m_bundleEncoder;

    public void Barrier(BarrierGroup group)
    {
    }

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

    public void BeginDebugLabel(string label, float r, float g, float b, float a)
    {
    }

    public void EndDebugLabel()
    {
    }

    public void InsertDebugLabel(string label, float r, float g, float b, float a)
    {
    }

    public ICommandBuffer Finish()
    {
        m_commandBuffer.Recording = Recording;
        Recording = 0;
        return m_commandBuffer;
    }

    // IRayTracingEncoderExt

    public void BuildBottomLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, ReadOnlySpan<AccelStructGeometryTriangles> triangles,
        ReadOnlySpan<AccelStructGeometryAABBs> aabbs)
    {
    }

    public void BuildTopLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, BufferHandle instanceBuffer, ulong instanceOffset,
        uint instanceCount)
    {
    }

    public void SetRayTracingPipeline(RayTracingPipelineHandle pipeline) =>
        m_counters?.PipelineBinds();

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default) => m_counters?.BindGroupBinds();

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
    }

    /// A trace counts as a dispatch.
    public void TraceRays(BufferHandle raygenSBT, ulong raygenOffset, ulong raygenStride,
        BufferHandle missSBT, ulong missOffset, ulong missStride, BufferHandle hitSBT,
        ulong hitOffset, ulong hitStride, uint width, uint height, uint depth) =>
        m_counters?.Dispatches();
}
