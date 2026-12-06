using System;
using System.Globalization;

namespace Diligent.RHI.Validation;

/// Watches a command encoder: its recording state, that passes are closed before it finishes,
/// that debug labels balance, and what the copy and query calls are handed.
public sealed unsafe class ValidatedCommandEncoder : ICommandEncoder, IRayTracingEncoderExt
{
    private readonly ICommandEncoder m_inner;
    private readonly IRayTracingEncoderExt? m_innerRayTracing;

    /// The device under the layer, BORROWED: what a handle names is asked of it.
    private readonly IDevice m_device;

    private EncoderState m_state = EncoderState.Recording;
    private ValidatedRenderPassEncoder? m_renderPass;
    private ValidatedComputePassEncoder? m_computePass;
    private ValidatedRenderBundleEncoder? m_bundleEncoder;

    private int m_openDebugLabels;
    private bool m_rayTracingPipelineBound;

    /// The open pipeline statistics query, if any.
    private QuerySetHandle m_statisticsQuery = QuerySetHandle.Invalid;
    private uint m_statisticsIndex;

    public ValidatedCommandEncoder(ICommandEncoder inner, IDevice device)
    {
        m_inner = inner;
        m_device = device;
        m_innerRayTracing = inner as IRayTracingEncoderExt;
    }

    public ICommandEncoder Inner => m_inner;

    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        if (NotRecording("BeginRenderPass"))
        {
            return null!;
        }

        // A pass with nothing attached renders nowhere, which is almost always a descriptor that
        // was built but never filled in.
        if (desc.ColorAttachments.IsEmpty && (desc.DepthStencilAttachment == null))
        {
            ValidationLog.Warn(
                "CommandEncoder.BeginRenderPass: no colour or depth attachment");
        }

        ColorAttachmentList attachments = desc.ColorAttachments;
        for (int i = 0; i < attachments.Count; i++)
        {
            if (!attachments[i].View.IsValid)
            {
                ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                    $"CommandEncoder.BeginRenderPass: colour attachment {i} view is null"));
                return null!;
            }
        }

        IRenderPassEncoder inner = m_inner.BeginRenderPass(desc);
        if (inner == null)
        {
            return null!;
        }

        m_state = EncoderState.InRenderPass;
        m_renderPass = new ValidatedRenderPassEncoder(inner, this);
        return m_renderPass;
    }

    public IComputePassEncoder BeginComputePass(string? label = null)
    {
        if (NotRecording("BeginComputePass"))
        {
            return null!;
        }

        IComputePassEncoder inner = m_inner.BeginComputePass(label);
        if (inner == null)
        {
            return null!;
        }

        m_state = EncoderState.InComputePass;
        m_computePass = new ValidatedComputePassEncoder(inner, this);
        return m_computePass;
    }

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        if (NotRecording("CreateRenderBundleEncoder"))
        {
            return null;
        }

        IRenderBundleEncoder? inner = m_inner.CreateRenderBundleEncoder(desc);
        if (inner == null)
        {
            return null;
        }

        m_bundleEncoder = new ValidatedRenderBundleEncoder(inner);
        return m_bundleEncoder;
    }

    public void Barrier(BarrierGroup group)
    {
        if (NotRecording("Barrier"))
        {
            return;
        }

        m_inner.Barrier(group);
    }

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
        if (NotRecording("CopyBufferToBuffer"))
        {
            return;
        }

        if (!src.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyBufferToBuffer: src is null");
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyBufferToBuffer: dst is null");
            return;
        }

        if (size == 0)
        {
            ValidationLog.Warn("CommandEncoder.CopyBufferToBuffer: size is zero");
        }

        m_inner.CopyBufferToBuffer(src, srcOffset, dst, dstOffset, size);
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
        if (NotRecording("CopyBufferToTexture"))
        {
            return;
        }

        if (!src.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyBufferToTexture: src is null");
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyBufferToTexture: dst is null");
            return;
        }

        m_inner.CopyBufferToTexture(src, dst, region);
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
        if (NotRecording("CopyTextureToBuffer"))
        {
            return;
        }

        if (!src.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyTextureToBuffer: src is null");
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyTextureToBuffer: dst is null");
            return;
        }

        m_inner.CopyTextureToBuffer(src, dst, region);
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
        if (NotRecording("CopyTextureToTexture"))
        {
            return;
        }

        if (!src.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyTextureToTexture: src is null");
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.CopyTextureToTexture: dst is null");
            return;
        }

        m_inner.CopyTextureToTexture(src, dst, region);
    }

    public void Blit(TextureHandle src, TextureHandle dst)
    {
        if (NotRecording("Blit"))
        {
            return;
        }

        if (!src.IsValid || !dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.Blit: src or dst is null");
            return;
        }

        m_inner.Blit(src, dst);
    }

    public void GenerateMipmaps(TextureHandle texture)
    {
        if (NotRecording("GenerateMipmaps"))
        {
            return;
        }

        if (!texture.IsValid)
        {
            ValidationLog.Error("CommandEncoder.GenerateMipmaps: texture is null");
            return;
        }

        m_inner.GenerateMipmaps(texture);
    }

    public void ResolveTexture(TextureHandle src, TextureHandle dst)
    {
        if (NotRecording("ResolveTexture"))
        {
            return;
        }

        if (!src.IsValid || !dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.ResolveTexture: src or dst is null");
            return;
        }

        m_inner.ResolveTexture(src, dst);
    }

    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
        if (NotRecording("ResetQuerySet"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("CommandEncoder.ResetQuerySet: querySet is null");
            return;
        }

        m_inner.ResetQuerySet(querySet, first, count);
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        if (NotRecording("WriteTimestamp"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("CommandEncoder.WriteTimestamp: querySet is null");
            return;
        }

        m_inner.WriteTimestamp(querySet, index);
    }

    /// Statistics queries do not nest, and are counted outside any pass.
    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        if (NotRecording("BeginPipelineStatisticsQuery"))
        {
            return;
        }

        QuerySetDesc? described = querySet.IsValid ? m_device.Describe(querySet) : null;
        if ((described == null) || (described.Value.Type != QueryType.PipelineStatistics))
        {
            ValidationLog.Error(
                "CommandEncoder.BeginPipelineStatisticsQuery: needs a PipelineStatistics query set");
            return;
        }

        if (m_statisticsQuery.IsValid)
        {
            ValidationLog.Error(
                "CommandEncoder.BeginPipelineStatisticsQuery: one is already open (they do not nest)");
            return;
        }

        m_statisticsQuery = querySet;
        m_statisticsIndex = index;
        m_inner.BeginPipelineStatisticsQuery(querySet, index);
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        if (NotRecording("EndPipelineStatisticsQuery"))
        {
            return;
        }

        if (!querySet.IsValid || (querySet != m_statisticsQuery) || (index != m_statisticsIndex))
        {
            ValidationLog.Error(
                "CommandEncoder.EndPipelineStatisticsQuery: does not match the open query");
            return;
        }

        m_statisticsQuery = QuerySetHandle.Invalid;
        m_inner.EndPipelineStatisticsQuery(querySet, index);
    }

    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count, BufferHandle dst,
        ulong dstOffset)
    {
        if (NotRecording("ResolveQuerySet"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("CommandEncoder.ResolveQuerySet: querySet is null");
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.ResolveQuerySet: dst is null");
            return;
        }

        m_inner.ResolveQuerySet(querySet, first, count, dst, dstOffset);
    }

    public void BeginDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
        if (Finished("BeginDebugLabel"))
        {
            return;
        }

        m_openDebugLabels++;
        m_inner.BeginDebugLabel(label, r, g, b, a);
    }

    /// Labels NEST, so an unmatched end pops something the caller did not open, and every label
    /// after it is attributed to the wrong scope in a capture.
    public void EndDebugLabel()
    {
        if (Finished("EndDebugLabel"))
        {
            return;
        }

        if (m_openDebugLabels == 0)
        {
            ValidationLog.Error("CommandEncoder.EndDebugLabel: no matching begin");
            return;
        }

        m_openDebugLabels--;
        m_inner.EndDebugLabel();
    }

    public void InsertDebugLabel(string label, float r = 0, float g = 0, float b = 0, float a = 1)
    {
        if (Finished("InsertDebugLabel"))
        {
            return;
        }

        m_inner.InsertDebugLabel(label, r, g, b, a);
    }

    /// Finishing with a pass still open produces a command buffer a backend will reject, or worse
    /// accept: the checks here name which pass rather than leaving a driver error.
    public ICommandBuffer Finish()
    {
        if (m_state == EncoderState.Finished)
        {
            ValidationLog.Error("CommandEncoder.Finish: already finished");
            return null!;
        }

        if (m_state == EncoderState.InRenderPass)
        {
            ValidationLog.Error("CommandEncoder.Finish: a render pass is still open");
            return null!;
        }

        if (m_state == EncoderState.InComputePass)
        {
            ValidationLog.Error("CommandEncoder.Finish: a compute pass is still open");
            return null!;
        }

        if (m_openDebugLabels > 0)
        {
            ValidationLog.Warn(string.Create(CultureInfo.InvariantCulture,
                $"CommandEncoder.Finish: {m_openDebugLabels} debug label(s) were not closed"));
        }

        if (m_statisticsQuery.IsValid)
        {
            ValidationLog.Error(
                "CommandEncoder.Finish: a pipeline statistics query is still open");
        }

        m_state = EncoderState.Finished;
        return m_inner.Finish();
    }

    // ---- IRayTracingEncoderExt ----

    public void BuildBottomLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, ReadOnlySpan<AccelStructGeometryTriangles> triangles,
        ReadOnlySpan<AccelStructGeometryAABBs> aabbs)
    {
        if (NotRecording("BuildBottomLevelAccelStruct"))
        {
            return;
        }

        if (!dst.IsValid)
        {
            ValidationLog.Error("CommandEncoder.BuildBottomLevelAccelStruct: dst is null");
            return;
        }

        if (!scratchBuffer.IsValid)
        {
            ValidationLog.Error(
                "CommandEncoder.BuildBottomLevelAccelStruct: scratch buffer is null");
            return;
        }

        if (!RayTracingAvailable("BuildBottomLevelAccelStruct"))
        {
            return;
        }

        m_innerRayTracing!.BuildBottomLevelAccelStruct(dst, scratchBuffer, scratchOffset,
            triangles, aabbs);
    }

    public void BuildTopLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, BufferHandle instanceBuffer, ulong instanceOffset,
        uint instanceCount)
    {
        if (NotRecording("BuildTopLevelAccelStruct"))
        {
            return;
        }

        if (!dst.IsValid || !scratchBuffer.IsValid || !instanceBuffer.IsValid)
        {
            ValidationLog.Error(
                "CommandEncoder.BuildTopLevelAccelStruct: a required argument is null");
            return;
        }

        if (!RayTracingAvailable("BuildTopLevelAccelStruct"))
        {
            return;
        }

        m_innerRayTracing!.BuildTopLevelAccelStruct(dst, scratchBuffer, scratchOffset,
            instanceBuffer, instanceOffset, instanceCount);
    }

    public void SetRayTracingPipeline(RayTracingPipelineHandle pipeline)
    {
        if (NotRecording("SetRayTracingPipeline"))
        {
            return;
        }

        if (!pipeline.IsValid)
        {
            ValidationLog.Error("CommandEncoder.SetRayTracingPipeline: pipeline is null");
            return;
        }

        if (!RayTracingAvailable("SetRayTracingPipeline"))
        {
            return;
        }

        m_rayTracingPipelineBound = true;
        m_innerRayTracing!.SetRayTracingPipeline(pipeline);
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        if (Finished("SetBindGroup"))
        {
            return;
        }

        if (!group.IsValid)
        {
            ValidationLog.Error("CommandEncoder.SetBindGroup: group is null");
            return;
        }

        if (!m_rayTracingPipelineBound)
        {
            ValidationLog.Warn("CommandEncoder.SetBindGroup: no ray tracing pipeline is bound");
        }

        if (!RayTracingAvailable("SetBindGroup"))
        {
            return;
        }

        m_innerRayTracing!.SetBindGroup(index, group, dynamicOffsets);
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (Finished("SetPushConstants"))
        {
            return;
        }

        if (!m_rayTracingPipelineBound)
        {
            ValidationLog.Warn(
                "CommandEncoder.SetPushConstants: no ray tracing pipeline is bound");
        }

        if (data == null)
        {
            ValidationLog.Error("CommandEncoder.SetPushConstants: data is null");
            return;
        }

        if (!RayTracingAvailable("SetPushConstants"))
        {
            return;
        }

        m_innerRayTracing!.SetPushConstants(stages, offset, size, data);
    }

    public void TraceRays(BufferHandle raygenSBT, ulong raygenOffset, ulong raygenStride,
        BufferHandle missSBT, ulong missOffset, ulong missStride,
        BufferHandle hitSBT, ulong hitOffset, ulong hitStride,
        uint width, uint height, uint depth = 1)
    {
        if (NotRecording("TraceRays"))
        {
            return;
        }

        if (!m_rayTracingPipelineBound)
        {
            ValidationLog.Error("CommandEncoder.TraceRays: no ray tracing pipeline is bound");
            return;
        }

        if (!raygenSBT.IsValid)
        {
            ValidationLog.Error("CommandEncoder.TraceRays: the ray generation table is null");
            return;
        }

        if (!RayTracingAvailable("TraceRays"))
        {
            return;
        }

        m_innerRayTracing!.TraceRays(raygenSBT, raygenOffset, raygenStride, missSBT, missOffset,
            missStride, hitSBT, hitOffset, hitStride, width, height, depth);
    }

    /// Called by a pass encoder when it ends, which returns the encoder to recording.
    public void OnPassEnded()
    {
        if (m_state != EncoderState.Finished)
        {
            m_state = EncoderState.Recording;
        }
    }

    // ---- guards ----

    private bool Finished(string operation)
    {
        if (m_state != EncoderState.Finished)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"CommandEncoder.{operation}: the encoder is already finished"));
        return true;
    }

    /// True when the operation must NOT go ahead.
    ///
    /// Most of the encoder's surface is legal only while plainly recording: a copy, a barrier or a
    /// second pass begun while a pass is open is invalid, and naming which state it is actually in
    /// is what makes the mistake findable.
    private bool NotRecording(string operation)
    {
        if (m_state == EncoderState.Finished)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"CommandEncoder.{operation}: the encoder is already finished"));
            return true;
        }

        if (m_state != EncoderState.Recording)
        {
            string openPass = (m_state == EncoderState.InRenderPass)
                ? "a render pass is open" : "a compute pass is open";
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"CommandEncoder.{operation}: expected to be recording, but {openPass}"));
            return true;
        }

        return false;
    }

    private bool RayTracingAvailable(string operation)
    {
        if (m_innerRayTracing != null)
        {
            return true;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"CommandEncoder.{operation}: the inner encoder does not support ray tracing"));
        return false;
    }
}
