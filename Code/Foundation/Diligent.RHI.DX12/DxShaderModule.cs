using System;
using Diligent.Core;

namespace Diligent.RHI.DX12;

/// One compiled DXIL module.
///
/// The bytecode is COPIED rather than referenced. D3D12 reads it again at every pipeline
/// creation, and the caller's span is only good for the length of the create call.
internal sealed class DxShaderModule : IShaderModule
{
    private byte[] m_bytecode = [];

    public ReadOnlySpan<byte> Bytecode => m_bytecode;

    /// Recorded for the pipeline's callers; D3D12 itself runs the blob's one entry.
    public string? EntryPoint { get; private set; } = string.Empty;

    public Result Initialize(ShaderModuleDesc desc)
    {
        if (desc.Code.IsEmpty)
        {
            return ErrorCode.Unknown;
        }

        // ToArray IS the copy the Beef made with AddRange, and the reason either is needed:
        // desc.Code is only good for this call.
        m_bytecode = desc.Code.ToArray();
        EntryPoint = desc.EntryPoint ?? string.Empty;
        return Result.Ok;
    }

    public void Cleanup() => m_bytecode = [];
}
