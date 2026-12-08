using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// A finished recording, ready to submit.
///
/// UNLIKE the Vulkan backend, where the pool owns the buffer and recycles it on reset, a D3D12
/// command list is a COM object this holds a reference to. Release gives it up.
internal sealed unsafe class DxCommandBuffer : ICommandBuffer
{
    private ID3D12GraphicsCommandList* m_commandList;

    /// The recording it came from (its encoder's), ended when a queue submits it.
    ///
    /// A plain value where the Beef had `SubmissionTracker.Recording`: the tracker was ported
    /// with `Begin` answering the value itself, so there is no wrapper to name.
    public ulong Recording;

    public DxCommandBuffer(ID3D12GraphicsCommandList* commandList) =>
        m_commandList = commandList;

    public ID3D12GraphicsCommandList* Handle => m_commandList;

    public void Release()
    {
        if (m_commandList != null)
        {
            _ = m_commandList->Release();
            m_commandList = null;
        }
    }
}
