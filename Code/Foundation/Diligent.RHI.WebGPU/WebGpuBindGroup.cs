using System;
using Diligent.Core;
using Wgpu;

using static Wgpu.WgpuConstants;

namespace Diligent.RHI.WebGPU;

/// What a bind group actually holds.
///
/// The entries are POSITIONAL against the layout's, which is the RHI contract every backend
/// shares, and each resolves to the layout entry's SHIFTED binding number. The shift is read
/// back off the layout rather than recomputed from the group, so the two cannot drift: whatever
/// the layout declared is what gets filled.
public sealed unsafe class WebGpuBindGroup : IBindGroup
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    private WGPUBindGroup* m_handle;

    /// BORROWED, and outlives this by the RHI's ownership rules.
    private WebGpuBindGroupLayout? m_layout;

    /// The layout it was made against, by handle (the device's LayoutOf).
    public BindGroupLayoutHandle LayoutHandle;

    public IBindGroupLayout Layout => m_layout!;

    public WGPUBindGroup* Handle => m_handle;

    public Result Initialize(WGPUDevice* device, BindGroupDesc desc)
    {
        LayoutHandle = desc.Layout;
        m_layout = WebGpuTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        ReadOnlySpan<BindGroupLayoutEntry> layoutEntries = m_layout.Entries;
        ReadOnlySpan<BindGroupEntry> entries = desc.Entries.Span;
        if (entries.Length != layoutEntries.Length)
        {
            // The positional contract was not kept.
            return Result.Fail(ErrorCode.Unknown);
        }

        WGPUBindGroupEntry[] wgpuEntries = new WGPUBindGroupEntry[entries.Length];

        for (int i = 0; i < entries.Length; i++)
        {
            BindGroupEntry entry = entries[i];
            BindGroupLayoutEntry layoutEntry = layoutEntries[i];

            WGPUBindGroupEntry wgpu = new WGPUBindGroupEntry
            {
                binding = WebGpuConversions.ShiftedBinding(layoutEntry.Type,
                    layoutEntry.Binding),
            };

            WebGpuBuffer? buffer = WebGpuTables.LookUp(Tables, entry.Buffer);
            WebGpuTextureView? view = WebGpuTables.LookUp(Tables, entry.TextureView);
            WebGpuSampler? sampler = WebGpuTables.LookUp(Tables, entry.Sampler);

            if (buffer != null)
            {
                wgpu.buffer = buffer.Handle;
                wgpu.offset = entry.BufferOffset;

                // Zero means the rest of the buffer, which WebGPU spells as its own
                // whole-size sentinel rather than as zero.
                wgpu.size = (entry.BufferSize != 0) ? entry.BufferSize : WGPU_WHOLE_SIZE;
            }
            else if (view != null)
            {
                wgpu.textureView = view.Handle;
            }
            else if (sampler != null)
            {
                wgpu.sampler = sampler.Handle;
            }
            else
            {
                // An empty slot. An acceleration structure never reaches here, its layout
                // having failed creation already.
                return Result.Fail(ErrorCode.Unknown);
            }

            wgpuEntries[i] = wgpu;
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        fixed (WGPUBindGroupEntry* first = wgpuEntries)
        {
            WGPUBindGroupDescriptor wgpuDesc = new WGPUBindGroupDescriptor
            {
                label = label.View,
                layout = m_layout.Handle,
                entryCount = (nuint)wgpuEntries.Length,
                entries = first,
            };

            m_handle = WgpuNative.wgpuDeviceCreateBindGroup(device, &wgpuDesc);
        }

        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Nothing to do: bindless never reaches WebGPU, a layout declaring it having failed
    /// creation.
    public void UpdateBindless(ReadOnlySpan<BindlessUpdateEntry> entries)
    {
    }

    /// Releases the group. Its table frees it through the device, where Beef had a destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuBindGroupRelease(m_handle);
            m_handle = null;
        }
    }
}
