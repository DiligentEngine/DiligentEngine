using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// What a compute pass encoder needs, handed to it by the command encoder.
///
/// A pass encoder owns none of this. It records into the command encoder's list, stages through
/// the command pool's staging, and binds out of the device's heaps, so the context is a bundle
/// of borrowed pointers rather than a thing with a lifetime of its own.
internal unsafe struct DxComputePassContext
{
    public ID3D12GraphicsCommandList* CmdList;

    public DxDescriptorStaging? SrvStaging;

    public DxGpuDescriptorHeap? GpuSrvHeap;

    public DxGpuDescriptorHeap? GpuSamplerHeap;

    /// The indirect dispatch signature, cached on the device.
    public ID3D12CommandSignature* DispatchSig;

    /// The device's counts (IDevice.Counters), BORROWED; null counts nothing.
    public DeviceCounterBlock? Counters;

    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public DxTables? Tables;
}
