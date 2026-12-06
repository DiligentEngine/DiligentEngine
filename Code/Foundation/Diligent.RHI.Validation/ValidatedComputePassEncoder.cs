using System;
using System.Globalization;

namespace Diligent.RHI.Validation;

/// Watches a compute pass: still open, something bound, and dispatches that do work.
public sealed unsafe class ValidatedComputePassEncoder : IComputePassEncoder
{
    private readonly IComputePassEncoder m_inner;

    /// The encoder that opened this pass, so ending it returns that encoder to recording.
    private readonly ValidatedCommandEncoder? m_owner;

    private bool m_ended;
    private bool m_pipelineBound;

    public ValidatedComputePassEncoder(IComputePassEncoder inner,
        ValidatedCommandEncoder? owner = null)
    {
        m_inner = inner;
        m_owner = owner;
    }

    public IComputePassEncoder Inner => m_inner;

    public void SetPipeline(ComputePipelineHandle pipeline)
    {
        if (Ended("SetPipeline"))
        {
            return;
        }

        if (!pipeline.IsValid)
        {
            ValidationLog.Error("ComputePass.SetPipeline: pipeline is null");
            return;
        }

        m_pipelineBound = true;
        m_inner.SetPipeline(pipeline);
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets)
    {
        if (Ended("SetBindGroup"))
        {
            return;
        }

        if (!group.IsValid)
        {
            ValidationLog.Error("ComputePass.SetBindGroup: group is null");
            return;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Warn("ComputePass.SetBindGroup: no pipeline is bound");
        }

        m_inner.SetBindGroup(index, group, dynamicOffsets);
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (Ended("SetPushConstants"))
        {
            return;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Warn("ComputePass.SetPushConstants: no pipeline is bound");
        }

        if (data == null)
        {
            ValidationLog.Error("ComputePass.SetPushConstants: data is null");
            return;
        }

        if ((offset % 4) != 0)
        {
            ValidationLog.Error("ComputePass.SetPushConstants: offset must be 4 byte aligned");
            return;
        }

        if ((size % 4) != 0)
        {
            ValidationLog.Error("ComputePass.SetPushConstants: size must be 4 byte aligned");
            return;
        }

        m_inner.SetPushConstants(stages, offset, size, data);
    }

    public void Dispatch(uint x, uint y = 1, uint z = 1)
    {
        if (Ended("Dispatch"))
        {
            return;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Error("ComputePass.Dispatch: no pipeline is bound");
            return;
        }

        // A zero in any dimension launches nothing, which is almost always a count that was
        // computed rather than one that was meant.
        if ((x == 0) || (y == 0) || (z == 0))
        {
            ValidationLog.Warn("ComputePass.Dispatch: a workgroup dimension is zero");
        }

        m_inner.Dispatch(x, y, z);
    }

    public void DispatchIndirect(BufferHandle buffer, ulong offset)
    {
        if (Ended("DispatchIndirect"))
        {
            return;
        }

        if (!m_pipelineBound)
        {
            ValidationLog.Error("ComputePass.DispatchIndirect: no pipeline is bound");
            return;
        }

        if (!buffer.IsValid)
        {
            ValidationLog.Error("ComputePass.DispatchIndirect: buffer is null");
            return;
        }

        m_inner.DispatchIndirect(buffer, offset);
    }

    public void ComputeBarrier()
    {
        if (Ended("ComputeBarrier"))
        {
            return;
        }

        m_inner.ComputeBarrier();
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        if (Ended("WriteTimestamp"))
        {
            return;
        }

        if (!querySet.IsValid)
        {
            ValidationLog.Error("ComputePass.WriteTimestamp: querySet is null");
            return;
        }

        m_inner.WriteTimestamp(querySet, index);
    }

    public void End()
    {
        if (m_ended)
        {
            ValidationLog.Error("ComputePass.End: the pass has already ended");
            return;
        }

        m_ended = true;
        m_inner.End();
        m_owner?.OnPassEnded();
    }

    private bool Ended(string operation)
    {
        if (!m_ended)
        {
            return false;
        }

        ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
            $"ComputePass.{operation}: the compute pass has ended"));
        return true;
    }
}
