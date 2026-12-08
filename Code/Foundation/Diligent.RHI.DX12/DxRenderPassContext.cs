using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// What a render pass encoder needs, handed to it by the command encoder.
///
/// Borrowed pointers only: the encoder records into the command encoder's list, stages through
/// the pool's staging, and binds out of the device's heaps. Nothing here has a lifetime of its
/// own, which is why it is a struct of references rather than an owner.
internal unsafe struct DxRenderPassContext
{
    public ID3D12GraphicsCommandList* CmdList;

    public DxDescriptorStaging? SrvStaging;

    public DxGpuDescriptorHeap? GpuSrvHeap;

    public DxGpuDescriptorHeap? GpuSamplerHeap;

    /// The indirect signatures, cached on the device.
    public ID3D12CommandSignature* DrawSig;

    public ID3D12CommandSignature* DrawIndexedSig;

    public ID3D12CommandSignature* DispatchMeshSig;

    /// The device's counts (IDevice.Counters), BORROWED; null for a bundle's pass, which counts
    /// what it recorded and adds that each time it is executed.
    public DeviceCounterBlock? Counters;

    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public DxTables? Tables;
}
