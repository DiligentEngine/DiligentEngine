using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One view onto a texture, as up to four D3D12 descriptors.
///
/// Unlike Vulkan, where a view IS an object, D3D12 has a different descriptor per USE: a shader
/// resource, a render target, a depth stencil and an unordered access view are four different
/// writes into three different heaps. So this holds the description and cuts each descriptor
/// LAZILY, the first time that use is asked for, rather than making four up front and wasting
/// three slots on every view.
///
/// None of the heaps are owned; they belong to the device. Cleanup gives back only the slots
/// actually taken.
internal sealed unsafe class DxTextureView : ITextureView
{
    /// NOT owned, the device's.
    private ID3D12Device* m_device;

    /// A reference of its own, released in Cleanup: descriptors are cut from it lazily, so a
    /// view outlives its texture's destroy without pointing at freed memory.
    private ID3D12Resource* m_resource;

    private TextureDesc m_textureDesc;

    private TextureViewDesc m_viewDesc;

    /// None owned, all the device's.
    private DxDescriptorHeapAllocator? m_srvHeap;

    private DxDescriptorHeapAllocator? m_rtvHeap;

    private DxDescriptorHeapAllocator? m_dsvHeap;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_srv;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_rtv;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_dsv;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_uav;

    private bool m_hasSrv;

    private bool m_hasRtv;

    private bool m_hasDsv;

    private bool m_hasUav;

    /// No DescPtr beside this, unlike the Beef: IDevice.Describe answers a `TextureViewDesc?`.
    public TextureViewDesc Desc => m_viewDesc;

    /// The texture by handle, so a stale one answers null through the tables rather than
    /// pointing at a freed object. What it was created with is kept beside it.
    public TextureHandle Texture { get; private set; }

    /// The view's format, which falls back to the texture's when the view named none.
    public TextureFormat Format => (m_viewDesc.Format == TextureFormat.Undefined)
        ? m_textureDesc.Format
        : m_viewDesc.Format;

    /// BASE MIP extent: a view onto mip N is half sized per level. DX12 has no Vulkan style
    /// render area validation, so a stale base size here would not fault, but callers such as
    /// the render graph's viewport default expect the view's true dimensions. Keep it correct
    /// and consistent with Vulkan.
    public uint Width
    {
        get
        {
            uint w = m_textureDesc.Width >> (int)m_viewDesc.BaseMipLevel;
            return (w != 0) ? w : 1;
        }
    }

    public uint Height
    {
        get
        {
            uint h = m_textureDesc.Height >> (int)m_viewDesc.BaseMipLevel;
            return (h != 0) ? h : 1;
        }
    }

    /// `tex` is the object `handle` names, read here for its resource and description.
    public Result Initialize(ID3D12Device* device, DxTexture tex, TextureHandle handle,
        TextureViewDesc d, DxDescriptorHeapAllocator srvHeap,
        DxDescriptorHeapAllocator rtvHeap, DxDescriptorHeapAllocator dsvHeap)
    {
        m_device = device;
        Texture = handle;
        m_textureDesc = tex.Desc;
        m_resource = tex.Handle;
        if (m_resource != null)
        {
            _ = m_resource->AddRef();
        }

        m_viewDesc = d;
        m_srvHeap = srvHeap;
        m_rtvHeap = rtvHeap;
        m_dsvHeap = dsvHeap;
        return Result.Ok;
    }

    public D3D12_CPU_DESCRIPTOR_HANDLE GetSrv()
    {
        if (m_hasSrv)
        {
            return m_srv;
        }

        TextureFormat fmt = Format;

        // A depth texture is stored typeless, so reading it as a shader resource names the
        // readable form rather than the depth one.
        DXGI_FORMAT srvFmt = TextureFormats.IsDepthFormat(fmt)
            ? DxConversions.ToDepthSrvFormat(fmt)
            : DxConversions.ToDxgiFormat(fmt);

        D3D12_SHADER_RESOURCE_VIEW_DESC sd = default;
        sd.Format = srvFmt;
        sd.Shader4ComponentMapping = PInvoke.D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;

        uint mips = m_viewDesc.MipLevelCount;
        if (mips == 0)
        {
            mips = m_textureDesc.MipLevelCount - m_viewDesc.BaseMipLevel;
        }

        switch (m_viewDesc.Dimension)
        {
            case TextureViewDimension.Texture1D:
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE1D;
                sd.Texture1D.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.Texture1D.MipLevels = mips;
                break;

            case TextureViewDimension.Texture1DArray:
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE1DARRAY;
                sd.Texture1DArray.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.Texture1DArray.MipLevels = mips;
                sd.Texture1DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                sd.Texture1DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                break;

            case TextureViewDimension.Texture2D:
                if (m_textureDesc.SampleCount > 1)
                {
                    sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2DMS;
                }
                else
                {
                    sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2D;
                    sd.Texture2D.MostDetailedMip = m_viewDesc.BaseMipLevel;
                    sd.Texture2D.MipLevels = mips;
                }

                break;

            case TextureViewDimension.Texture2DArray:
                if (m_textureDesc.SampleCount > 1)
                {
                    sd.ViewDimension =
                        D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2DMSARRAY;
                    sd.Texture2DMSArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    sd.Texture2DMSArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }
                else
                {
                    sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2DARRAY;
                    sd.Texture2DArray.MostDetailedMip = m_viewDesc.BaseMipLevel;
                    sd.Texture2DArray.MipLevels = mips;
                    sd.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    sd.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }

                break;

            case TextureViewDimension.TextureCube:
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURECUBE;
                sd.TextureCube.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.TextureCube.MipLevels = mips;
                break;

            case TextureViewDimension.TextureCubeArray:
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURECUBEARRAY;
                sd.TextureCubeArray.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.TextureCubeArray.MipLevels = mips;
                sd.TextureCubeArray.First2DArrayFace = m_viewDesc.BaseArrayLayer;
                sd.TextureCubeArray.NumCubes = m_viewDesc.ArrayLayerCount / 6;
                break;

            case TextureViewDimension.Texture3D:
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE3D;
                sd.Texture3D.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.Texture3D.MipLevels = mips;
                break;

            default:
                // The Beef's switch was exhaustive and needed no default; a 2D view is what
                // every other arm falls back to in this backend.
                sd.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_TEXTURE2D;
                sd.Texture2D.MostDetailedMip = m_viewDesc.BaseMipLevel;
                sd.Texture2D.MipLevels = mips;
                break;
        }

        m_srv = m_srvHeap!.Allocate();
        if (m_srv.ptr == 0)
        {
            // No heap page could be made: nothing is written through a zero handle.
            return m_srv;
        }

        m_device->CreateShaderResourceView(m_resource, &sd, m_srv);
        m_hasSrv = true;
        return m_srv;
    }

    public D3D12_CPU_DESCRIPTOR_HANDLE GetRtv()
    {
        if (m_hasRtv)
        {
            return m_rtv;
        }

        bool isArray = m_textureDesc.ArrayLayerCount > 1;

        D3D12_RENDER_TARGET_VIEW_DESC rd = default;
        rd.Format = DxConversions.ToDxgiFormat(Format);

        if (m_viewDesc.Dimension == TextureViewDimension.Texture2D)
        {
            if (isArray)
            {
                if (m_textureDesc.SampleCount > 1)
                {
                    rd.ViewDimension =
                        D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2DMSARRAY;
                    rd.Texture2DMSArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    rd.Texture2DMSArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }
                else
                {
                    rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2DARRAY;
                    rd.Texture2DArray.MipSlice = m_viewDesc.BaseMipLevel;
                    rd.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    rd.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }
            }
            else if (m_textureDesc.SampleCount > 1)
            {
                rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2DMS;
            }
            else
            {
                rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2D;
                rd.Texture2D.MipSlice = m_viewDesc.BaseMipLevel;
            }
        }
        else if (m_viewDesc.Dimension == TextureViewDimension.Texture3D)
        {
            rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE3D;
            rd.Texture3D.MipSlice = m_viewDesc.BaseMipLevel;
            rd.Texture3D.WSize = m_viewDesc.ArrayLayerCount;
        }
        else
        {
            // 2DArray, Cube, CubeArray.
            if (m_textureDesc.SampleCount > 1)
            {
                rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2DMSARRAY;
                rd.Texture2DMSArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                rd.Texture2DMSArray.ArraySize = m_viewDesc.ArrayLayerCount;
            }
            else
            {
                rd.ViewDimension = D3D12_RTV_DIMENSION.D3D12_RTV_DIMENSION_TEXTURE2DARRAY;
                rd.Texture2DArray.MipSlice = m_viewDesc.BaseMipLevel;
                rd.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                rd.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
            }
        }

        m_rtv = m_rtvHeap!.Allocate();
        if (m_rtv.ptr == 0)
        {
            // No heap page could be made.
            return m_rtv;
        }

        m_device->CreateRenderTargetView(m_resource, &rd, m_rtv);
        m_hasRtv = true;
        return m_rtv;
    }

    public D3D12_CPU_DESCRIPTOR_HANDLE GetDsv()
    {
        if (m_hasDsv)
        {
            return m_dsv;
        }

        bool isArray = m_textureDesc.ArrayLayerCount > 1;

        D3D12_DEPTH_STENCIL_VIEW_DESC dd = default;
        dd.Format = DxConversions.ToDxgiFormat(Format);

        if (m_viewDesc.Dimension == TextureViewDimension.Texture2D)
        {
            if (isArray)
            {
                if (m_textureDesc.SampleCount > 1)
                {
                    dd.ViewDimension =
                        D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2DMSARRAY;
                    dd.Texture2DMSArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    dd.Texture2DMSArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }
                else
                {
                    dd.ViewDimension = D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2DARRAY;
                    dd.Texture2DArray.MipSlice = m_viewDesc.BaseMipLevel;
                    dd.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                    dd.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                }
            }
            else if (m_textureDesc.SampleCount > 1)
            {
                dd.ViewDimension = D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2DMS;
            }
            else
            {
                dd.ViewDimension = D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2D;
                dd.Texture2D.MipSlice = m_viewDesc.BaseMipLevel;
            }
        }
        else if (m_textureDesc.SampleCount > 1)
        {
            dd.ViewDimension = D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2DMSARRAY;
            dd.Texture2DMSArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
            dd.Texture2DMSArray.ArraySize = m_viewDesc.ArrayLayerCount;
        }
        else
        {
            dd.ViewDimension = D3D12_DSV_DIMENSION.D3D12_DSV_DIMENSION_TEXTURE2DARRAY;
            dd.Texture2DArray.MipSlice = m_viewDesc.BaseMipLevel;
            dd.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
            dd.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
        }

        m_dsv = m_dsvHeap!.Allocate();
        if (m_dsv.ptr == 0)
        {
            // No heap page could be made.
            return m_dsv;
        }

        m_device->CreateDepthStencilView(m_resource, &dd, m_dsv);
        m_hasDsv = true;
        return m_dsv;
    }

    public D3D12_CPU_DESCRIPTOR_HANDLE GetUav()
    {
        if (m_hasUav)
        {
            return m_uav;
        }

        D3D12_UNORDERED_ACCESS_VIEW_DESC ud = default;
        ud.Format = DxConversions.ToDxgiFormat(Format);

        switch (m_viewDesc.Dimension)
        {
            case TextureViewDimension.Texture1D:
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE1D;
                ud.Texture1D.MipSlice = m_viewDesc.BaseMipLevel;
                break;

            case TextureViewDimension.Texture1DArray:
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE1DARRAY;
                ud.Texture1DArray.MipSlice = m_viewDesc.BaseMipLevel;
                ud.Texture1DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                ud.Texture1DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                break;

            case TextureViewDimension.Texture2D:
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE2D;
                ud.Texture2D.MipSlice = m_viewDesc.BaseMipLevel;
                break;

            case TextureViewDimension.Texture2DArray:
            case TextureViewDimension.TextureCube:
            case TextureViewDimension.TextureCubeArray:
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE2DARRAY;
                ud.Texture2DArray.MipSlice = m_viewDesc.BaseMipLevel;
                ud.Texture2DArray.FirstArraySlice = m_viewDesc.BaseArrayLayer;
                ud.Texture2DArray.ArraySize = m_viewDesc.ArrayLayerCount;
                break;

            case TextureViewDimension.Texture3D:
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE3D;
                ud.Texture3D.MipSlice = m_viewDesc.BaseMipLevel;
                ud.Texture3D.FirstWSlice = m_viewDesc.BaseArrayLayer;
                ud.Texture3D.WSize = m_viewDesc.ArrayLayerCount;
                break;

            default:
                // As GetSrv: the Beef's switch was exhaustive over the declared values.
                ud.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_TEXTURE2D;
                ud.Texture2D.MipSlice = m_viewDesc.BaseMipLevel;
                break;
        }

        // A UAV comes out of the SHADER VISIBLE heap, the same one SRVs do.
        m_uav = m_srvHeap!.Allocate();
        if (m_uav.ptr == 0)
        {
            // No heap page could be made.
            return m_uav;
        }

        m_device->CreateUnorderedAccessView(m_resource, null, &ud, m_uav);
        m_hasUav = true;
        return m_uav;
    }

    public void Cleanup()
    {
        if (m_resource != null)
        {
            _ = m_resource->Release();
            m_resource = null;
        }

        // Only the slots actually cut are given back.
        if (m_hasSrv)
        {
            m_srvHeap?.Free(m_srv);
            m_hasSrv = false;
        }

        if (m_hasRtv)
        {
            m_rtvHeap?.Free(m_rtv);
            m_hasRtv = false;
        }

        if (m_hasDsv)
        {
            m_dsvHeap?.Free(m_dsv);
            m_hasDsv = false;
        }

        if (m_hasUav)
        {
            m_srvHeap?.Free(m_uav);
            m_hasUav = false;
        }
    }
}
