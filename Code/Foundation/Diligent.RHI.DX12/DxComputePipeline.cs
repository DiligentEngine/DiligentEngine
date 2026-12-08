using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One compute pipeline state object.
///
/// The root signature comes from the layout and is NOT owned here: the layout outlives every
/// pipeline built against it.
internal sealed unsafe class DxComputePipeline : IComputePipeline
{
    /// Owned, released in Cleanup.
    private ID3D12PipelineState* m_pipelineState;

    /// NOT owned.
    private DxPipelineLayout? m_layout;

    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public DxTables? Tables { get; set; }

    public IPipelineLayout Layout => m_layout!;

    public ID3D12PipelineState* Handle => m_pipelineState;

    public DxPipelineLayout? PipelineLayout => m_layout;

    public Result Initialize(ID3D12Device* device, ComputePipelineDesc d)
    {
        m_layout = DxTables.LookUp(Tables, d.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        DxShaderModule? csMod = DxTables.LookUp(Tables, d.Compute.Module);
        if (csMod == null)
        {
            return ErrorCode.Unknown;
        }

        ID3D12PipelineState* pipelineState = null;
        Guid iid = ID3D12PipelineState.IID_Guid;
        HRESULT hr;

        // Pinned for the call: CreateComputePipelineState reads the bytecode through the
        // pointer, and the Beef's span was already fixed memory.
        fixed (byte* cs = csMod.Bytecode)
        {
            D3D12_COMPUTE_PIPELINE_STATE_DESC pso = default;
            pso.pRootSignature = m_layout.Handle;
            pso.CS.pShaderBytecode = cs;
            pso.CS.BytecodeLength = (nuint)csMod.Bytecode.Length;

            hr = device->CreateComputePipelineState(&pso, &iid, (void**)&pipelineState);
        }

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxComputePipeline: CreateComputePipelineState failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_pipelineState = pipelineState;
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_pipelineState != null)
        {
            _ = m_pipelineState->Release();
            m_pipelineState = null;
        }
    }
}
