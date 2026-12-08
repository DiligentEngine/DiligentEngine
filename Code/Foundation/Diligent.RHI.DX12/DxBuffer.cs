using System;
using Diligent.Core.Logging;
using Diligent.Core;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One committed buffer resource.
///
/// Upload and readback buffers are mapped ONCE and left mapped. Those heaps are CPU visible by
/// construction, so a map per write would be pure overhead, and the RHI's Map is allowed to
/// hand back the same pointer every time.
///
/// The resource is a COM object owned here. Cleanup unmaps before releasing, because a
/// persistent mapping outliving its resource is exactly the shape that corrupts on the next
/// allocation.
internal sealed unsafe class DxBuffer : IBuffer
{
    private BufferDesc m_desc;

    /// Owned, released in Cleanup.
    private ID3D12Resource* m_resource;

    private D3D12_RESOURCE_STATES m_state =
        D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;

    private void* m_persistentMap;

    /// No DescPtr beside this, unlike the Beef: IDevice.Describe answers a `BufferDesc?` rather
    /// than a pointer into the object, so there is nothing to take the address of.
    public BufferDesc Desc => m_desc;

    public ID3D12Resource* Handle => m_resource;

    public D3D12_RESOURCE_STATES CurrentState => m_state;

    public ulong GpuAddress => (m_resource != null) ? m_resource->GetGPUVirtualAddress() : 0;

    public void SetState(D3D12_RESOURCE_STATES s) => m_state = s;

    public Result Initialize(ID3D12Device* device, BufferDesc d)
    {
        m_desc = d;

        D3D12_HEAP_TYPE heapType = DxConversions.ToHeapType(d.Memory);
        D3D12_RESOURCE_FLAGS flags = DxConversions.ToBufferResourceFlags(d.Usage);

        // The state a heap starts in is fixed by the heap type: an upload buffer is read by the
        // GPU and a readback one is written to it, and neither ever transitions.
        m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;
        if (heapType == D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD)
        {
            m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ;
        }

        if (heapType == D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_READBACK)
        {
            m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST;
        }

        // 256 byte alignment for CBVs.
        ulong alignedSize = (d.Size + 255) & ~(ulong)255;

        D3D12_HEAP_PROPERTIES heapProps = default;
        heapProps.Type = heapType;

        D3D12_RESOURCE_DESC rd = default;
        rd.Dimension = D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER;
        rd.Width = alignedSize;
        rd.Height = 1;
        rd.DepthOrArraySize = 1;
        rd.MipLevels = 1;
        rd.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
        rd.SampleDesc.Count = 1;
        rd.SampleDesc.Quality = 0;
        rd.Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        rd.Flags = flags;

        ID3D12Resource* resource = null;
        Guid iid = ID3D12Resource.IID_Guid;
        HRESULT hr = device->CreateCommittedResource(&heapProps,
            D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &rd, m_state, null, &iid,
            (void**)&resource);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxBuffer: CreateCommittedResource failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_resource = resource;

        if ((heapType == D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD)
            || (heapType == D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_READBACK))
        {
            void* mapped = null;
            _ = m_resource->Map(0, null, &mapped);
            m_persistentMap = mapped;
        }

        return Result.Ok;
    }

    public void* Map()
    {
        if (m_persistentMap != null)
        {
            return m_persistentMap;
        }

        void* ptr = null;
        return m_resource->Map(0, null, &ptr).Succeeded ? ptr : null;
    }

    public void Unmap()
    {
        // A persistent mapping is never given up here; Cleanup owns that.
        if (m_persistentMap != null)
        {
            return;
        }

        m_resource->Unmap(0, null);
    }

    public void Cleanup()
    {
        if (m_persistentMap != null)
        {
            m_resource->Unmap(0, null);
            m_persistentMap = null;
        }

        if (m_resource != null)
        {
            _ = m_resource->Release();
            m_resource = null;
        }
    }
}
