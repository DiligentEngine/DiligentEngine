using System;
using Diligent.Core;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One acceleration structure's backing buffer.
///
/// Created at a DEFAULT SIZE and grown when a build needs more, so nothing has to know the
/// final size before the geometry is known. It is created directly in the raytracing
/// acceleration structure state, which is the only state it is ever in: D3D12 forbids
/// transitioning one.
internal sealed unsafe class DxAccelStruct : IAccelStruct
{
    /// 256 KB, grown at build time.
    private const ulong DefaultSize = 256 * 1024;

    /// Owned, released in Cleanup.
    private ID3D12Resource* m_resource;

    public AccelStructType Type { get; private set; } = AccelStructType.BottomLevel;

    public ulong DeviceAddress { get; private set; }

    public ID3D12Resource* Handle => m_resource;

    public Result Initialize(ID3D12Device* device, AccelStructDesc d)
    {
        Type = d.Type;

        D3D12_HEAP_PROPERTIES hp = default;
        hp.Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT;

        D3D12_RESOURCE_DESC rd = default;
        rd.Dimension = D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER;
        rd.Width = DefaultSize;
        rd.Height = 1;
        rd.DepthOrArraySize = 1;
        rd.MipLevels = 1;
        rd.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
        rd.SampleDesc.Count = 1;
        rd.SampleDesc.Quality = 0;
        rd.Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        rd.Flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;

        ID3D12Resource* resource = null;
        Guid iid = ID3D12Resource.IID_Guid;
        HRESULT hr = device->CreateCommittedResource(&hp,
            D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &rd,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RAYTRACING_ACCELERATION_STRUCTURE,
            null, &iid, (void**)&resource);

        if (hr.Failed)
        {
            return ErrorCode.Unknown;
        }

        m_resource = resource;
        DeviceAddress = m_resource->GetGPUVirtualAddress();
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_resource != null)
        {
            _ = m_resource->Release();
            m_resource = null;
        }

        DeviceAddress = 0;
    }
}
