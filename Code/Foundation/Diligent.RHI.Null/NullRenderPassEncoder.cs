using System;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// Records nothing, and implements the mesh shader seam so a caller casting to IMeshShaderPassExt
/// succeeds. That is what lets a mesh shader path be exercised headlessly rather than skipped.
public sealed unsafe class NullRenderPassEncoder : IRenderPassEncoder, IMeshShaderPassExt
{
    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    /// The device's pipelines, BORROWED, when a pool of a device made it: a bound pipeline is
    /// looked up as a GPU backend looks it up, so a stale one is reported here too.
    public ResourceTable<RenderPipelineTag, NullRenderPipeline>? Pipelines;

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        Counters?.PipelineBinds();
        Pipelines?.Get(pipeline);
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default) => Counters?.BindGroupBinds();

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0) => Counters?.Draws();

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0) => Counters?.Draws();

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0) => Counters?.Draws(drawCount);

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0) => Counters?.Draws(drawCount);

    public void SetViewport(float x, float y, float width, float height, float minDepth = 0.0f,
        float maxDepth = 1.0f)
    {
    }

    public void SetScissor(int x, int y, uint width, uint height)
    {
    }

    public void SetBlendConstant(float r, float g, float b, float a)
    {
    }

    public void SetStencilReference(uint reference)
    {
    }

    /// A bundle's recorded work counts each time it runs.
    public void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles)
    {
        if (Counters == null)
        {
            return;
        }

        foreach (IRenderBundle bundle in bundles)
        {
            if (bundle is NullRenderBundle recorded)
            {
                recorded.Counts.AddTo(Counters);
            }
        }
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
    }

    public void BeginOcclusionQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void EndOcclusionQuery(QuerySetHandle querySet, uint index)
    {
    }

    public void End()
    {
    }

    // IMeshShaderPassExt

    public void SetMeshPipeline(MeshPipelineHandle pipeline) => Counters?.PipelineBinds();

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) =>
        Counters?.Draws();

    public void DrawMeshTasksIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0) => Counters?.Draws(drawCount);

    /// The count is on the GPU: at most this many.
    public void DrawMeshTasksIndirectCount(BufferHandle buffer, ulong offset,
        BufferHandle countBuffer, ulong countOffset, uint maxDrawCount, uint stride = 0) =>
        Counters?.Draws(maxDrawCount);
}
