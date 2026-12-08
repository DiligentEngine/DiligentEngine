using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// How a texture is read: filtering, addressing, and the optional compare.
///
/// TWO narrowings against the RHI desc, both silent because both are static facts of the
/// platform rather than anything about this sampler. ClampToBorder becomes ClampToEdge, core
/// WebGPU having no border sampling, which also makes BorderColor meaningless. MipLodBias does
/// not exist at all: in WGSL the bias belongs to the sample instruction rather than to the
/// sampler.
public sealed unsafe class WebGpuSampler : ISampler
{
    private WGPUSampler* m_handle;
    private SamplerDesc m_desc;

    /// What it was made with; the device's Describe answers this. BY VALUE, where Beef handed
    /// out a pointer into the object: the C# RHI's Describe returns a `SamplerDesc?`.
    public SamplerDesc Desc => m_desc;

    public WGPUSampler* Handle => m_handle;

    public Result Initialize(WGPUDevice* device, SamplerDesc desc)
    {
        m_desc = desc;

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUSamplerDescriptor wgpu = new WGPUSamplerDescriptor
        {
            label = label.View,
            addressModeU = WebGpuConversions.ToWgpuAddressMode(desc.AddressU),
            addressModeV = WebGpuConversions.ToWgpuAddressMode(desc.AddressV),
            addressModeW = WebGpuConversions.ToWgpuAddressMode(desc.AddressW),
            magFilter = WebGpuConversions.ToWgpuFilterMode(desc.MagFilter),
            minFilter = WebGpuConversions.ToWgpuFilterMode(desc.MinFilter),
            mipmapFilter = WebGpuConversions.ToWgpuMipmapFilterMode(desc.MipmapFilter),
            lodMinClamp = desc.MinLod,
            lodMaxClamp = desc.MaxLod,
        };

        if (desc.Compare.HasValue)
        {
            wgpu.compare = WebGpuConversions.ToWgpuCompareFunction(desc.Compare.Value);
        }

        // WebGPU only allows anisotropy above one when EVERY filter is linear, so an
        // anisotropic sampler with a nearest filter is clamped back to one rather than
        // refused. Asking for the invalid shape is a validation error, not a fallback.
        bool allLinear = (desc.MinFilter == FilterMode.Linear)
            && (desc.MagFilter == FilterMode.Linear)
            && (desc.MipmapFilter == MipmapFilterMode.Linear);
        wgpu.maxAnisotropy = (allLinear && (desc.MaxAnisotropy > 0))
            ? (ushort)desc.MaxAnisotropy
            : (ushort)1;

        m_handle = WgpuNative.wgpuDeviceCreateSampler(device, &wgpu);
        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the sampler. Its table frees it through the device, where Beef had a
    /// destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuSamplerRelease(m_handle);
            m_handle = null;
        }
    }
}
