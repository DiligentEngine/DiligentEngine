using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A compute pipeline.
public sealed unsafe class WebGpuComputePipeline : IComputePipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public WebGpuTables? Tables;

    private WGPUComputePipeline* m_handle;
    private WebGpuPipelineLayout? m_layout;

    /// Snapshotted off the layout so a pass encoder can resolve it on SetPipeline.
    private PushConstantEmulation m_pushConstants = new PushConstantEmulation();

    public IPipelineLayout Layout => m_layout!;

    public WGPUComputePipeline* Handle => m_handle;

    public PushConstantEmulation PushConstants => m_pushConstants;

    public Result Initialize(WGPUDevice* device, ComputePipelineDesc desc)
    {
        m_layout = WebGpuTables.LookUp(Tables, desc.Layout);
        WebGpuShaderModule? module = WebGpuTables.LookUp(Tables, desc.Compute.Module);
        if ((m_layout == null) || (module == null))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        m_pushConstants = m_layout.EmulationInfo;

        string? entryPoint = desc.Compute.ResolvedEntryPoint(module.EntryPoint);
        if (string.IsNullOrEmpty(entryPoint))
        {
            // No entry point named by the stage or its module.
            return Result.Fail(ErrorCode.Unknown);
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);
        using WebGpuStrings.Label entry = new WebGpuStrings.Label(entryPoint);

        WGPUComputePipelineDescriptor wgpu = new WGPUComputePipelineDescriptor
        {
            label = label.View,
            layout = m_layout.Handle,
        };

        wgpu.compute.module = module.Handle;
        wgpu.compute.entryPoint = entry.View;

        m_handle = WgpuNative.wgpuDeviceCreateComputePipeline(device, &wgpu);
        return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
    }

    /// Releases the pipeline. Its table frees it through the device, where Beef had a
    /// destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuComputePipelineRelease(m_handle);
            m_handle = null;
        }
    }
}
