using System;
using System.Globalization;

namespace Diligent.RHI.Validation;

/// Watches a render pass: that it is still open, that something is bound before a draw, and that
/// the pass level state a draw depends on was actually set.
public sealed unsafe class ValidatedRenderPassEncoder : IRenderPassEncoder, IMeshShaderPassExt
{
    private readonly IRenderPassEncoder m_inner;
    private readonly IMeshShaderPassExt? m_innerMeshShaders;

    /// The encoder that opened this pass, so ending it returns that encoder to recording.
    private readonly ValidatedCommandEncoder? m_owner;

    private bool m_ended;
    private bool m_pipelineBound;
    private bool m_meshPipelineBound;
    private bool m_viewportSet;
    private bool m_scissorSet;

    public ValidatedRenderPassEncoder(IRenderPassEncoder inner,
        ValidatedCommandEncoder? owner = null)
    {
        m_inner = inner;
        m_owner = owner;

        // Asked ONCE at construction: the answer cannot change, and a cast per call would pay for
        // the question on every draw.
        m_innerMeshShaders = inner as IMeshShaderPassExt;
    }

    public IRenderPassEncoder Inner => m_inner;

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        if (Ended("SetPipeline"))
        {
            return;
        }

        if (!pipeline.IsValid)
        {
            ValidationLog.Error("RenderPass.SetPipeline: pipeline is null");
            return;
        }

        m_pipelineBound = true;
        m_inner.SetPipeline(pipeline);
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        if (Ended("SetBindGroup"))
        {
            return;
        }

        if (!group.IsValid)
        {
            ValidationLog.Error("RenderPass.SetBindGroup: group is null");
            return;
        }

        m_inner.SetBindGroup(index, group, dynamicOffsets);
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (Ended("SetPushConstants"))
        {
            return;
        }

        // Bound first, because the range is part of the LAYOUT: pushing before a pipeline is
        // bound writes into whatever layout was last in effect.
        if (!m_pipelineBound && !m_meshPipelineBound)
        {
            ValidationLog.Warn("RenderPass.SetPushConstants: no pipeline is bound");
        }

        if ((data == null) && (size > 0))
        {
            ValidationLog.Error("RenderPass.SetPushConstants: data is null but size is not zero");
            return;
        }

        if (size == 0)
        {
            ValidationLog.Warn("RenderPass.SetPushConstants: size is zero");
        }

        // Both backends address push constants in 32 bit words.
        if ((offset % 4) != 0)
        {
            ValidationLog.Error("RenderPass.SetPushConstants: offset must be 4 byte aligned");
            return;
        }

        if ((size % 4) != 0)
        {
            ValidationLog.Error("RenderPass.SetPushConstants: size must be 4 byte aligned");
            return;
        }

        m_inner.SetPushConstants(stages, offset, size, data);
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        if (Ended("SetVertexBuffer"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("RenderPass.SetVertexBuffer: buffer is null");
            return;
        }

        m_inner.SetVertexBuffer(slot, buffer, offset);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        if (Ended("SetIndexBuffer"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("RenderPass.SetIndexBuffer: buffer is null");
            return;
        }

        m_inner.SetIndexBuffer(buffer, format, offset);
    }

    public void SetViewport(float x, float y, float width, float height, float minDepth = 0.0f,
        float maxDepth = 1.0f)
    {
        if (Ended("SetViewport"))
        {
            return;
        }

        m_viewportSet = true;
        m_inner.SetViewport(x, y, width, height, minDepth, maxDepth);
    }

    public void SetScissor(int x, int y, uint width, uint height)
    {
        if (Ended("SetScissor"))
        {
            return;
        }

        m_scissorSet = true;
        m_inner.SetScissor(x, y, width, height);
    }

    public void SetBlendConstant(float r, float g, float b, float a)
    {
        if (Ended("SetBlendConstant"))
        {
            return;
        }

        m_inner.SetBlendConstant(r, g, b, a);
    }

    public void SetStencilReference(uint reference)
    {
        if (Ended("SetStencilReference"))
        {
            return;
        }

        m_inner.SetStencilReference(reference);
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        if (!ReadyToDraw("Draw"))
        {
            return;
        }

        if (vertexCount == 0)
        {
            ValidationLog.Warn("RenderPass.Draw: vertexCount is zero");
        }

        m_inner.Draw(vertexCount, instanceCount, firstVertex, firstInstance);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        if (!ReadyToDraw("DrawIndexed"))
        {
            return;
        }

        if (indexCount == 0)
        {
            ValidationLog.Warn("RenderPass.DrawIndexed: indexCount is zero");
        }

        m_inner.DrawIndexed(indexCount, instanceCount, firstIndex, baseVertex, firstInstance);
    }

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        if (!ReadyToDraw("DrawIndirect"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("RenderPass.DrawIndirect: buffer is null");
            return;
        }

        m_inner.DrawIndirect(buffer, offset, drawCount, stride);
    }

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        if (!ReadyToDraw("DrawIndexedIndirect"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("RenderPass.DrawIndexedIndirect: buffer is null");
            return;
        }

        m_inner.DrawIndexedIndirect(buffer, offset, drawCount, stride);
    }

    /// A bundle inherits the pass's viewport and scissor rather than carrying its own, so
    /// executing one before they are set draws through whatever the last pass left.
    public void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles)
    {
        if (Ended("ExecuteBundles"))
        {
            return;
        }

        if (!m_viewportSet)
        {
            ValidationLog.Warn(
                "RenderPass.ExecuteBundles: no viewport set, bundles inherit the pass's");
        }

        if (!m_scissorSet)
        {
            ValidationLog.Warn(
                "RenderPass.ExecuteBundles: no scissor set, bundles inherit the pass's");
        }

        for (int i = 0; i < bundles.Length; i++)
        {
            if (bundles[i] == null)
            {
                ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                    $"RenderPass.ExecuteBundles: bundle {i} is null"));
                return;
            }
        }

        m_inner.ExecuteBundles(bundles);
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        if (Ended("WriteTimestamp"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("RenderPass.WriteTimestamp: querySet is null");
            return;
        }

        m_inner.WriteTimestamp(querySet, index);
    }

    public void BeginOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        if (Ended("BeginOcclusionQuery"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("RenderPass.BeginOcclusionQuery: querySet is null");
            return;
        }

        m_inner.BeginOcclusionQuery(querySet, index);
    }

    public void EndOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        if (Ended("EndOcclusionQuery"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("RenderPass.EndOcclusionQuery: querySet is null");
            return;
        }

        m_inner.EndOcclusionQuery(querySet, index);
    }

    public void End()
    {
        if (m_ended)
        {
            ValidationLog.Error("RenderPass.End: the pass has already ended");
            return;
        }

        m_ended = true;
        m_inner.End();
        m_owner?.OnPassEnded();
    }

    // ---- IMeshShaderPassExt ----

    public void SetMeshPipeline(MeshPipelineHandle pipeline)
    {
        if (Ended("SetMeshPipeline"))
        {
            return;
        }

        if (!pipeline.IsValid)
        {
            ValidationLog.Error("RenderPass.SetMeshPipeline: pipeline is null");
            return;
        }

        if (m_innerMeshShaders == null)
        {
            ValidationLog.Error(
                "RenderPass.SetMeshPipeline: the inner encoder does not support mesh shaders");
            return;
        }

        m_meshPipelineBound = true;
        m_innerMeshShaders.SetMeshPipeline(pipeline);
    }

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        if (!ReadyToDrawMesh("DrawMeshTasks"))
        {
            return;
        }

        m_innerMeshShaders!.DrawMeshTasks(groupCountX, groupCountY, groupCountZ);
    }

    public void DrawMeshTasksIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        if (!ReadyToDrawMesh("DrawMeshTasksIndirect"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("RenderPass.DrawMeshTasksIndirect: buffer is null");
            return;
        }

        m_innerMeshShaders!.DrawMeshTasksIndirect(buffer, offset, drawCount, stride);
    }

    public void DrawMeshTasksIndirectCount(BufferHandle buffer, ulong offset,
        BufferHandle countBuffer, ulong countOffset, uint maxDrawCount, uint stride)
    {
        if (!ReadyToDrawMesh("DrawMeshTasksIndirectCount"))
        {
            return;
        }

        if (!buffer.IsValid || !countBuffer.IsValid)
        {
            ValidationLog.Error("RenderPass.DrawMeshTasksIndirectCount: buffer is null");
            return;
        }

        m_innerMeshShaders!.DrawMeshTasksIndirectCount(buffer, offset, countBuffer, countOffset,
            maxDrawCount, stride);
    }

    // ---- guards ----

    private bool Ended(string operation)
    {
        if (!m_ended)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"RenderPass.{operation}: the render pass has ended"));
        return true;
    }

    /// Everything a draw needs: an open pass, a pipeline, and the pass level state the rasterizer
    /// reads. A viewport that was never set is whatever the last pass left, so the draw lands
    /// somewhere unrelated rather than not at all.
    private bool ReadyToDraw(string operation)
    {
        if (Ended(operation))
        {
            return false;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"RenderPass.{operation}: no pipeline is bound"));
            return false;
        }

        if (!m_viewportSet)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"RenderPass.{operation}: no viewport is set"));
            return false;
        }

        if (!m_scissorSet)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"RenderPass.{operation}: no scissor is set"));
            return false;
        }

        return true;
    }

    private bool ReadyToDrawMesh(string operation)
    {
        if (Ended(operation))
        {
            return false;
        }

        if (!m_meshPipelineBound)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"RenderPass.{operation}: no mesh pipeline is bound"));
            return false;
        }

        if (m_innerMeshShaders == null)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"RenderPass.{operation}: the inner encoder does not support mesh shaders"));
            return false;
        }

        return true;
    }
}
