using System;
using System.Collections.Generic;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The bind group layouts a pipeline uses, and how its push constants get there.
///
/// Push constants take one of TWO shapes. Natively they are wgpu's immediates: the layout
/// declares a size and the encoders set them directly. In the fallback, which is what a browser
/// gets because Dawn has no immediates, and what can be forced for testing, the block is bound
/// as an ordinary uniform buffer at group, binding zero, matching the WGSL cook. The layout
/// synthesises that group's bind group layout here and reports it; the pass encoders keep a CPU
/// shadow of the block, upload it and bind the group before each draw.
public sealed unsafe class WebGpuPipelineLayout : IPipelineLayout
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public WebGpuTables? Tables;

    private WGPUPipelineLayout* m_handle;
    private WGPUBindGroupLayout* m_emulatedLayout;
    private int m_emulatedGroup = -1;
    private uint m_emulatedBlockSize;

    /// Empty layouts padding the groups before the emulated one, since a pipeline layout is
    /// positional and the block has to land at its declared index.
    private readonly List<nint> m_emptyFillers = [];

    public WGPUPipelineLayout* Handle => m_handle;

    /// The group the emulated block binds to, or -1 when this layout issues native immediates
    /// instead. At zero or above, the pass encoders shadow BlockSize bytes.
    public int EmulatedPushConstantGroup => m_emulatedGroup;

    public WGPUBindGroupLayout* EmulatedPushConstantLayout => m_emulatedLayout;

    public uint EmulatedPushConstantBlockSize => m_emulatedBlockSize;

    public PushConstantEmulation EmulationInfo => new PushConstantEmulation
    {
        Group = m_emulatedGroup,
        Layout = m_emulatedLayout,
        BlockSize = m_emulatedBlockSize,
    };

    public Result Initialize(WGPUDevice* device, PipelineLayoutDesc desc,
        bool emulatePushConstants)
    {
        // nint rather than the pointer type: a List of pointers is not allowed, a managed
        // collection being unable to hold one, so the addresses travel as integers and are
        // cast back where WebGPU wants them.
        List<nint> layouts = [];

        foreach (BindGroupLayoutHandle layout in desc.BindGroupLayouts.Span)
        {
            WebGpuBindGroupLayout? wgpuLayout = WebGpuTables.LookUp(Tables, layout);
            if (wgpuLayout == null)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            layouts.Add((nint)wgpuLayout.Handle);
        }

        // Aggregate the block: its size is the furthest range end, its visibility the union of
        // the stages that touch it, and its group the one they all share, every range being
        // part of the same block.
        uint blockSize = 0;
        ShaderStage stages = ShaderStage.None;
        uint group = 0;
        bool havePushConstants = false;

        foreach (PushConstantRange range in desc.PushConstantRanges.Span)
        {
            uint end = range.Offset + range.Size;
            if (end > blockSize)
            {
                blockSize = end;
            }

            stages |= range.Stages;
            group = range.BindGroupIndex;
            havePushConstants = true;
        }

        uint immediateSize = blockSize;

        if (havePushConstants && emulatePushConstants)
        {
            if (SynthesiseEmulatedGroup(device, layouts, stages, group, blockSize).IsError)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            // No immediates are declared in this mode.
            immediateSize = 0;
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        nint[] handles = layouts.ToArray();
        fixed (nint* first = handles)
        {
            WGPUPipelineLayoutDescriptor wgpuDesc = new WGPUPipelineLayoutDescriptor
            {
                label = label.View,
                bindGroupLayoutCount = (nuint)handles.Length,
                bindGroupLayouts = (WGPUBindGroupLayout**)first,
                immediateSize = immediateSize,
            };

            m_handle = WgpuNative.wgpuDeviceCreatePipelineLayout(device, &wgpuDesc);
        }

        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the layout and everything it synthesised. Its table frees it through the
    /// device, where Beef had a destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuPipelineLayoutRelease(m_handle);
            m_handle = null;
        }

        if (m_emulatedLayout != null)
        {
            WgpuNative.wgpuBindGroupLayoutRelease(m_emulatedLayout);
            m_emulatedLayout = null;
        }

        foreach (nint filler in m_emptyFillers)
        {
            WgpuNative.wgpuBindGroupLayoutRelease((WGPUBindGroupLayout*)filler);
        }

        m_emptyFillers.Clear();
    }

    /// Builds the uniform buffer layout the WGSL expects and puts it at its declared index,
    /// padding any earlier unused groups with empty layouts.
    private Result SynthesiseEmulatedGroup(WGPUDevice* device, List<nint> layouts,
        ShaderStage stages, uint group, uint blockSize)
    {
        WGPUBindGroupLayoutEntry entry = new WGPUBindGroupLayoutEntry
        {
            // The constant buffer shift is zero, so the block stays at 0.
            binding = 0,
            visibility = WebGpuConversions.ToWgpuShaderStage(stages),
        };

        entry.buffer.type = WGPUBufferBindingType.WGPUBufferBindingType_Uniform;
        entry.buffer.hasDynamicOffset = 0;

        WGPUBindGroupLayoutDescriptor bglDesc = new WGPUBindGroupLayoutDescriptor
        {
            entryCount = 1,
            entries = &entry,
        };

        m_emulatedLayout = WgpuNative.wgpuDeviceCreateBindGroupLayout(device, &bglDesc);
        if (m_emulatedLayout == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        while ((uint)layouts.Count < group)
        {
            WGPUBindGroupLayoutDescriptor emptyDesc = new WGPUBindGroupLayoutDescriptor();
            WGPUBindGroupLayout* empty =
                WgpuNative.wgpuDeviceCreateBindGroupLayout(device, &emptyDesc);
            if (empty == null)
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            m_emptyFillers.Add((nint)empty);
            layouts.Add((nint)empty);
        }

        if (group < (uint)layouts.Count)
        {
            // That slot already holds a real bind group.
            return Result.Fail(ErrorCode.Unknown);
        }

        // Which puts it at index `group`.
        layouts.Add((nint)m_emulatedLayout);
        m_emulatedGroup = (int)group;
        m_emulatedBlockSize = blockSize;
        return Result.Ok;
    }
}
