using System;
using System.Globalization;

namespace Diligent.RHI.Validation;

/// Watches a bundle recording. The same draw checks as a pass, MINUS the pass level state: a
/// bundle inherits viewport and scissor rather than setting them, so requiring them here would
/// reject every correct bundle.
public sealed unsafe class ValidatedRenderBundleEncoder : IRenderBundleEncoder
{
    private readonly IRenderBundleEncoder m_inner;
    private bool m_finished;
    private bool m_pipelineBound;

    public ValidatedRenderBundleEncoder(IRenderBundleEncoder inner) => m_inner = inner;

    public IRenderBundleEncoder Inner => m_inner;

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        if (Finished("SetPipeline"))
        {
            return;
        }

        if (!pipeline.IsValid)
        {
            ValidationLog.Error("Bundle.SetPipeline: pipeline is null");
            return;
        }

        m_pipelineBound = true;
        m_inner.SetPipeline(pipeline);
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
            ValidationLog.Error("Bundle.SetBindGroup: group is null");
            return;
        }

        m_inner.SetBindGroup(index, group, dynamicOffsets);
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (Finished("SetPushConstants"))
        {
            return;
        }

        if ((data == null) && (size > 0))
        {
            ValidationLog.Error("Bundle.SetPushConstants: data is null but size is not zero");
            return;
        }

        if ((offset % 4) != 0)
        {
            ValidationLog.Error("Bundle.SetPushConstants: offset must be 4 byte aligned");
            return;
        }

        if ((size % 4) != 0)
        {
            ValidationLog.Error("Bundle.SetPushConstants: size must be 4 byte aligned");
            return;
        }

        m_inner.SetPushConstants(stages, offset, size, data);
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        if (Finished("SetVertexBuffer"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("Bundle.SetVertexBuffer: buffer is null");
            return;
        }

        m_inner.SetVertexBuffer(slot, buffer, offset);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        if (Finished("SetIndexBuffer"))
        {
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("Bundle.SetIndexBuffer: buffer is null");
            return;
        }

        m_inner.SetIndexBuffer(buffer, format, offset);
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
            ValidationLog.Warn("Bundle.Draw: vertexCount is zero");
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
            ValidationLog.Warn("Bundle.DrawIndexed: indexCount is zero");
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
            ValidationLog.Error("Bundle.DrawIndirect: buffer is null");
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
            ValidationLog.Error("Bundle.DrawIndexedIndirect: buffer is null");
            return;
        }

        m_inner.DrawIndexedIndirect(buffer, offset, drawCount, stride);
    }

    public IRenderBundle Finish()
    {
        if (m_finished)
        {
            ValidationLog.Error("Bundle.Finish: already finished");
            return null!;
        }

        m_finished = true;
        IRenderBundle bundle = m_inner.Finish();
        if (bundle == null)
        {
            ValidationLog.Error("Bundle.Finish: the inner encoder returned null");
        }

        return bundle!;
    }

    private bool Finished(string operation)
    {
        if (!m_finished)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"Bundle.{operation}: the bundle is already finished"));
        return true;
    }

    private bool ReadyToDraw(string operation)
    {
        if (Finished(operation))
        {
            return false;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                $"Bundle.{operation}: no pipeline is bound"));
            return false;
        }

        return true;
    }
}
