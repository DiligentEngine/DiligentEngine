using System;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// What a bind group is allowed to contain.
///
/// Bindings are declared SHIFTED, by the compact WebGPU profile, which is what the compile side
/// bakes into the SPIR-V for a WebGPU device. The bind group replays the same rule when it
/// fills the slots, so the two agree by construction rather than by being kept in step.
///
/// Three things have no WebGPU shape and are refused rather than approximated: bindless
/// entries, acceleration structures, and binding ARRAYS, a count above one.
///
/// A sampled texture's sample type comes from the entry's EXPLICIT declaration, because WebGPU
/// validates it against the shader and a guess would fail there instead of here.
public sealed unsafe class WebGpuBindGroupLayout : IBindGroupLayout
{
    private WGPUBindGroupLayout* m_handle;

    /// Owned. Entries serves it, and the bind group replays it to shift by the same rule. An
    /// ARRAY where Beef owned a List: nothing appends after creation, and an array has the
    /// stable storage a span over it wants.
    private BindGroupLayoutEntry[] m_entries = [];

    public ReadOnlySpan<BindGroupLayoutEntry> Entries => m_entries;

    public WGPUBindGroupLayout* Handle => m_handle;

    public Result Initialize(WGPUDevice* device, BindGroupLayoutDesc desc)
    {
        m_entries = desc.Entries.ToArray();

        WGPUBindGroupLayoutEntry[] wgpuEntries = new WGPUBindGroupLayoutEntry[m_entries.Length];

        for (int i = 0; i < m_entries.Length; i++)
        {
            BindGroupLayoutEntry entry = m_entries[i];
            if (entry.Count > 1)
            {
                // Core WebGPU has no binding arrays.
                return Result.Fail(ErrorCode.Unknown);
            }

            WGPUBindGroupLayoutEntry wgpu = new WGPUBindGroupLayoutEntry
            {
                binding = WebGpuConversions.ShiftedBinding(entry.Type, entry.Binding),
                visibility = WebGpuConversions.ToWgpuShaderStage(entry.Visibility),
            };

            uint dynamicOffset = entry.HasDynamicOffset ? 1u : 0u;

            switch (entry.Type)
            {
                case BindingType.UniformBuffer:
                    wgpu.buffer.type = WGPUBufferBindingType.WGPUBufferBindingType_Uniform;
                    wgpu.buffer.hasDynamicOffset = dynamicOffset;
                    break;

                case BindingType.StorageBufferReadOnly:
                    wgpu.buffer.type =
                        WGPUBufferBindingType.WGPUBufferBindingType_ReadOnlyStorage;
                    wgpu.buffer.hasDynamicOffset = dynamicOffset;
                    break;

                case BindingType.StorageBufferReadWrite:
                    wgpu.buffer.type = WGPUBufferBindingType.WGPUBufferBindingType_Storage;
                    wgpu.buffer.hasDynamicOffset = dynamicOffset;
                    break;

                case BindingType.SampledTexture:
                    wgpu.texture.sampleType =
                        WebGpuConversions.ToWgpuTextureSampleType(entry.TextureSampleType);
                    wgpu.texture.viewDimension =
                        WebGpuConversions.ToWgpuTextureViewDimension(entry.TextureDimension);
                    wgpu.texture.multisampled = entry.TextureMultisampled ? 1u : 0u;
                    break;

                case BindingType.StorageTextureReadOnly:
                    wgpu.storageTexture.access =
                        WGPUStorageTextureAccess.WGPUStorageTextureAccess_ReadOnly;
                    wgpu.storageTexture.format =
                        WebGpuConversions.ToWgpuTextureFormat(entry.StorageTextureFormat);
                    wgpu.storageTexture.viewDimension =
                        WebGpuConversions.ToWgpuTextureViewDimension(entry.TextureDimension);
                    break;

                case BindingType.StorageTextureReadWrite:
                    wgpu.storageTexture.access =
                        WGPUStorageTextureAccess.WGPUStorageTextureAccess_ReadWrite;
                    wgpu.storageTexture.format =
                        WebGpuConversions.ToWgpuTextureFormat(entry.StorageTextureFormat);
                    wgpu.storageTexture.viewDimension =
                        WebGpuConversions.ToWgpuTextureViewDimension(entry.TextureDimension);
                    break;

                case BindingType.Sampler:
                    wgpu.sampler.type = entry.SamplerNonFiltering
                        ? WGPUSamplerBindingType.WGPUSamplerBindingType_NonFiltering
                        : WGPUSamplerBindingType.WGPUSamplerBindingType_Filtering;
                    break;

                case BindingType.ComparisonSampler:
                    wgpu.sampler.type =
                        WGPUSamplerBindingType.WGPUSamplerBindingType_Comparison;
                    break;

                default:
                    // Bindless and acceleration structures.
                    return Result.Fail(ErrorCode.Unknown);
            }

            wgpuEntries[i] = wgpu;
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        // Pinned for the create call, which is the whole time WebGPU reads the array. Beef
        // handed over a scoped List's pointer, a Beef allocation not being movable.
        fixed (WGPUBindGroupLayoutEntry* first = wgpuEntries)
        {
            WGPUBindGroupLayoutDescriptor wgpuDesc = new WGPUBindGroupLayoutDescriptor
            {
                label = label.View,
                entryCount = (nuint)wgpuEntries.Length,
                entries = first,
            };

            m_handle = WgpuNative.wgpuDeviceCreateBindGroupLayout(device, &wgpuDesc);
        }

        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the layout. Its table frees it through the device, where Beef had a
    /// destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuBindGroupLayoutRelease(m_handle);
            m_handle = null;
        }
    }
}
