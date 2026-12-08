using Diligent.Core;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One sampler, which on this backend is a descriptor rather than an object.
///
/// D3D12 has no sampler COM object: CreateSampler writes into a descriptor slot. So this owns
/// nothing but the SLOT, and Cleanup hands it back to the heap that lent it. The heap itself
/// belongs to the device and outlives every sampler cut from it.
internal sealed unsafe class DxSampler : ISampler
{
    // Kept because ISampler asks for it: D3D12 keeps no sampler object to read it back from.
    private SamplerDesc m_desc;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_handle;

    /// What its descriptor was made from: the descriptor is a function of it, so two samplers
    /// of one description share a shader-visible table.
    private D3D12_SAMPLER_DESC m_d3dDesc;

    /// NOT owned, the device's.
    private DxDescriptorHeapAllocator? m_samplerHeap;

    public SamplerDesc Desc => m_desc;

    public D3D12_CPU_DESCRIPTOR_HANDLE Handle => m_handle;

    public D3D12_SAMPLER_DESC D3DDesc => m_d3dDesc;

    public Result Initialize(ID3D12Device* device, SamplerDesc d,
        DxDescriptorHeapAllocator samplerHeap)
    {
        m_desc = d;
        m_samplerHeap = samplerHeap;

        bool isComparison = d.Compare.HasValue;

        D3D12_SAMPLER_DESC sd = default;
        if (isComparison)
        {
            sd.Filter = DxConversions.ToFilter(d.MinFilter, d.MagFilter, d.MipmapFilter, true);
        }
        else if (d.MaxAnisotropy > 1)
        {
            sd.Filter = D3D12_FILTER.D3D12_FILTER_ANISOTROPIC;
        }
        else
        {
            sd.Filter = DxConversions.ToFilter(d.MinFilter, d.MagFilter, d.MipmapFilter, false);
        }

        sd.AddressU = DxConversions.ToAddressMode(d.AddressU);
        sd.AddressV = DxConversions.ToAddressMode(d.AddressV);
        sd.AddressW = DxConversions.ToAddressMode(d.AddressW);
        sd.MipLODBias = d.MipLodBias;
        sd.MaxAnisotropy = d.MaxAnisotropy;
        sd.ComparisonFunc = isComparison
            ? DxConversions.ToComparisonFunc(d.Compare!.Value)
            : D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_NEVER;
        sd.MinLOD = d.MinLod;
        sd.MaxLOD = d.MaxLod;

        // A fixed float[4] rather than a constructor: CsWin32 emits the border colour as an
        // inline array, which has no positional form to assign in one go.
        (float R, float G, float B, float A) border = d.BorderColor switch
        {
            SamplerBorderColor.TransparentBlack => (0.0f, 0.0f, 0.0f, 0.0f),
            SamplerBorderColor.OpaqueBlack => (0.0f, 0.0f, 0.0f, 1.0f),
            SamplerBorderColor.OpaqueWhite => (1.0f, 1.0f, 1.0f, 1.0f),

            // The Beef's switch was exhaustive over the three and needed no default; a C# enum
            // variable can hold a fourth value, and transparent black is D3D12's own default.
            _ => (0.0f, 0.0f, 0.0f, 0.0f),
        };

        sd.BorderColor[0] = border.R;
        sd.BorderColor[1] = border.G;
        sd.BorderColor[2] = border.B;
        sd.BorderColor[3] = border.A;

        m_d3dDesc = sd;
        m_handle = samplerHeap.Allocate();
        if (m_handle.ptr == 0)
        {
            // No heap page could be made.
            return ErrorCode.Unknown;
        }

        device->CreateSampler(&sd, m_handle);
        return Result.Ok;
    }

    public void Cleanup() => m_samplerHeap?.Free(m_handle);
}
