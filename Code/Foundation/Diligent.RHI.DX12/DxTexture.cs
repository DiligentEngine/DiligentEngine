using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One committed texture resource, and the resource states of its subresources.
///
/// STATE TRACKING is the substance here. A texture is usually in ONE state, which is a single
/// value and one barrier. Once part of it moves on its own, it goes per subresource, and the
/// two modes are not interchangeable: see HasUniformState before reading CurrentState.
///
/// The resource is owned unless it came from a swap chain, and either way this holds a
/// reference it gives up in Cleanup.
internal sealed unsafe class DxTexture : ITexture
{
    private readonly List<D3D12_RESOURCE_STATES> m_subresourceStates = [];

    private TextureDesc m_desc;

    private ID3D12Resource* m_resource;

    private D3D12_RESOURCE_STATES m_state =
        D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;

    /// No DescPtr beside this, unlike the Beef: IDevice.Describe answers a `TextureDesc?`
    /// rather than a pointer into the object.
    public TextureDesc Desc => m_desc;

    public ID3D12Resource* Handle => m_resource;

    public bool OwnsResource { get; private set; } = true;

    /// Whether every subresource shares one state.
    ///
    /// READ THIS BEFORE CurrentState. In per subresource mode m_state is a leftover, NOT the
    /// resource's state, so CurrentState lies and SetState would additionally erase the per
    /// subresource truth. A caller that wants to move the WHOLE resource must either check this
    /// first or go through TransitionWhole, which handles both modes.
    public bool HasUniformState => m_subresourceStates.Count == 0;

    /// Subresource grid, matching the indexing the state accessors use.
    public uint StateLayerCount => System.Math.Max(
        (m_desc.Dimension == TextureDimension.Texture3D) ? m_desc.Depth
            : m_desc.ArrayLayerCount,
        1);

    /// Only meaningful when HasUniformState.
    public D3D12_RESOURCE_STATES CurrentState => m_state;

    public Result Initialize(ID3D12Device* device, TextureDesc d)
    {
        m_desc = d;

        // A depth texture is created TYPELESS, so a view can read it as depth and another as
        // stencil; so is a colour texture whose views may take its sRGB or UNORM twin. The
        // clear value still names the real format.
        DXGI_FORMAT format = TextureFormats.IsDepthFormat(d.Format)
            ? DxConversions.ToTypelessDepthFormat(d.Format)
            : (d.AlternateViewFormat != TextureFormat.Undefined)
                ? DxConversions.ToTypelessColorFormat(d.Format)
                : DxConversions.ToDxgiFormat(d.Format);

        // Refused HERE rather than by D3D12. The Beef handed an UNKNOWN format to
        // CreateCommittedResource, which fails either way, but as an invalid call the debug
        // layer reports: "Format is not supported with Dimension at the current feature
        // level". A format with no DXGI spelling at all, every ASTC and ETC2 one, is not a
        // driver matter.
        if (format == DXGI_FORMAT.DXGI_FORMAT_UNKNOWN)
        {
            return ErrorCode.NotSupported;
        }

        D3D12_RESOURCE_DESC rd = default;
        rd.Dimension = DxConversions.ToResourceDimension(d.Dimension);
        rd.Width = d.Width;
        rd.Height = d.Height;
        rd.DepthOrArraySize = (ushort)((d.Dimension == TextureDimension.Texture3D) ? d.Depth
            : d.ArrayLayerCount);
        rd.MipLevels = (ushort)d.MipLevelCount;
        rd.Format = format;
        rd.SampleDesc.Count = d.SampleCount;
        rd.SampleDesc.Quality = 0;
        rd.Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_UNKNOWN;
        rd.Flags = DxConversions.ToTextureResourceFlags(d.Usage);

        D3D12_HEAP_PROPERTIES heapProps = default;
        heapProps.Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT;

        m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;

        // An OPTIMISED CLEAR VALUE, which a render target or depth buffer wants: creating one
        // without it and then clearing to this costs a slow path on some drivers.
        D3D12_CLEAR_VALUE clearVal = default;
        D3D12_CLEAR_VALUE* pClearVal = null;

        if (d.Usage.HasFlag(TextureUsage.DepthStencil))
        {
            clearVal.Format = DxConversions.ToDxgiFormat(d.Format);
            clearVal.Anonymous.DepthStencil.Depth = Depth.ClearValue;
            clearVal.Anonymous.DepthStencil.Stencil = 0;
            pClearVal = &clearVal;
            m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_DEPTH_WRITE;
        }
        else if (d.Usage.HasFlag(TextureUsage.RenderTarget))
        {
            // Typed: a typeless resource clears as its format.
            clearVal.Format = DxConversions.ToDxgiFormat(d.Format);
            clearVal.Anonymous.Color[0] = 0.0f;
            clearVal.Anonymous.Color[1] = 0.0f;
            clearVal.Anonymous.Color[2] = 0.0f;
            clearVal.Anonymous.Color[3] = 1.0f;
            pClearVal = &clearVal;
            m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
        }

        ID3D12Resource* resource = null;
        Guid iid = ID3D12Resource.IID_Guid;
        HRESULT hr = device->CreateCommittedResource(&heapProps,
            D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &rd, m_state, pClearVal, &iid,
            (void**)&resource);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"DxTexture: CreateCommittedResource failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_resource = resource;
        OwnsResource = true;
        return Result.Ok;
    }

    /// Describe a resource this did NOT create, which is what a swap chain back buffer is.
    ///
    /// A reference is TAKEN here and given up in Cleanup, so the buffer cannot go out from
    /// under the texture; the swap chain keeps its own.
    public void InitializeFromExisting(ID3D12Resource* resource, TextureDesc d)
    {
        m_resource = resource;
        _ = m_resource->AddRef();
        m_desc = d;
        OwnsResource = false;
        m_state = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_PRESENT;
    }

    public void Cleanup()
    {
        m_subresourceStates.Clear();

        if (m_resource != null)
        {
            _ = m_resource->Release();
            m_resource = null;
        }
    }

    /// Declares the WHOLE resource to be in `s`, dropping any per subresource tracking, so only
    /// call it when every subresource really was transitioned.
    public void SetState(D3D12_RESOURCE_STATES s)
    {
        m_state = s;
        m_subresourceStates.Clear();
    }

    public D3D12_RESOURCE_STATES GetSubresourceState(uint mip, uint layer)
    {
        if (m_subresourceStates.Count == 0)
        {
            return m_state;
        }

        int idx = (int)(mip + (layer * m_desc.MipLevelCount));
        return (idx < m_subresourceStates.Count) ? m_subresourceStates[idx] : m_state;
    }

    public void SetSubresourceState(uint baseMip, uint mipCount, uint baseLayer,
        uint layerCount, D3D12_RESOURCE_STATES s)
    {
        uint totalMips = m_desc.MipLevelCount;
        uint totalLayers = StateLayerCount;
        uint mipEnd = (mipCount == uint.MaxValue) ? totalMips
            : System.Math.Min(baseMip + mipCount, totalMips);
        uint layerEnd = (layerCount == uint.MaxValue) ? totalLayers
            : System.Math.Min(baseLayer + layerCount, totalLayers);

        // All of it? Collapse back to uniform.
        if ((baseMip == 0) && (mipEnd >= totalMips) && (baseLayer == 0)
            && (layerEnd >= totalLayers))
        {
            m_state = s;
            m_subresourceStates.Clear();
            return;
        }

        // Promote to per subresource.
        if (m_subresourceStates.Count == 0)
        {
            if (s == m_state)
            {
                return;
            }

            for (uint i = 0; i < totalMips * totalLayers; i++)
            {
                m_subresourceStates.Add(m_state);
            }
        }

        for (uint l = baseLayer; l < layerEnd; l++)
        {
            for (uint m = baseMip; m < mipEnd; m++)
            {
                m_subresourceStates[(int)(m + (l * totalMips))] = s;
            }
        }

        // And collapse again if that happened to make it uniform.
        D3D12_RESOURCE_STATES first = m_subresourceStates[0];
        for (int i = 1; i < m_subresourceStates.Count; i++)
        {
            if (m_subresourceStates[i] != first)
            {
                return;
            }
        }

        m_state = first;
        m_subresourceStates.Clear();
    }

    /// Move an ENTIRE texture to `after`, from whatever its subresources are actually in, and
    /// leave the tracker uniform.
    ///
    /// The obvious spelling, one ALL_SUBRESOURCES barrier from CurrentState, is only correct
    /// while the texture is uniform. In per subresource mode it reads a stale state and the
    /// debug layer rejects the barrier: "Before state does not match with the state specified
    /// in the previous call to ResourceBarrier". Every caller that wants whole resource
    /// movement should come through here rather than re-deriving it.
    public static void TransitionWhole(ID3D12GraphicsCommandList* cmdList, DxTexture? tex,
        D3D12_RESOURCE_STATES after)
    {
        if ((cmdList == null) || (tex == null))
        {
            return;
        }

        D3D12_RESOURCE_BARRIER b = default;
        b.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
        b.Anonymous.Transition.pResource = tex.Handle;
        b.Anonymous.Transition.StateAfter = after;

        if (tex.HasUniformState)
        {
            D3D12_RESOURCE_STATES before = tex.CurrentState;
            if (before == after)
            {
                return;
            }

            b.Anonymous.Transition.Subresource = PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
            b.Anonymous.Transition.StateBefore = before;
            cmdList->ResourceBarrier(1, &b);
            tex.SetState(after);
            return;
        }

        // Mixed: one barrier per subresource that is not already there, then collapse.
        uint mips = tex.Desc.MipLevelCount;
        uint layers = tex.StateLayerCount;
        for (uint layer = 0; layer < layers; layer++)
        {
            for (uint mip = 0; mip < mips; mip++)
            {
                D3D12_RESOURCE_STATES before = tex.GetSubresourceState(mip, layer);
                if (before == after)
                {
                    continue;
                }

                b.Anonymous.Transition.Subresource = mip + (layer * mips);
                b.Anonymous.Transition.StateBefore = before;
                cmdList->ResourceBarrier(1, &b);
            }
        }

        // Every subresource is now `after`, so uniform is the truth.
        tex.SetState(after);
    }
}
