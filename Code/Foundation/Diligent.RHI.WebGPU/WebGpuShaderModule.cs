using System;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A compiled shader, ingested as either SPIR-V or WGSL.
///
/// Which one is decided by LOOKING at the code rather than by being told, because the same
/// descriptor carries both: the desktop DXC loop hands over SPIR-V, and the cook time path
/// hands over WGSL text, which is also all a browser will ever accept.
public sealed unsafe class WebGpuShaderModule : IShaderModule
{
    /// The SPIR-V magic number, first word of every module.
    private const uint SpirvMagic = 0x07230203;

    private WGPUShaderModule* m_handle;
    private string m_entryPoint = string.Empty;

    public WGPUShaderModule* Handle => m_handle;

    public string EntryPoint => m_entryPoint;

    public Result Initialize(WGPUDevice* device, ShaderModuleDesc desc)
    {
        m_entryPoint = desc.EntryPoint ?? string.Empty;

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUShaderModuleDescriptor module = new WGPUShaderModuleDescriptor
        {
            label = label.View,
        };

        ReadOnlySpan<byte> code = desc.Code.Span;

        // Pinned for the length of the call: WebGPU reads the bytes while creating the
        // module. Beef handed over the span's own pointer, a Beef span not being movable.
        fixed (byte* first = code)
        {
            if (IsSpirv(code))
            {
                // A browser never ingests SPIR-V, so this fails rather than handing the bytes
                // over as if they were WGSL.
                if (!WebGpuApi.SpirvIngestion)
                {
                    return Result.Fail(ErrorCode.Unknown);
                }

                WGPUShaderSourceSPIRV spirv = new WGPUShaderSourceSPIRV();
                spirv.chain.sType = WGPUSType.WGPUSType_ShaderSourceSPIRV;
                spirv.codeSize = (uint)(code.Length / 4);
                spirv.code = (uint*)first;
                module.nextInChain = &spirv.chain;

                m_handle = WgpuNative.wgpuDeviceCreateShaderModule(device, &module);
                return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
            }

            WGPUShaderSourceWGSL wgsl = new WGPUShaderSourceWGSL();
            wgsl.chain.sType = WGPUSType.WGPUSType_ShaderSourceWGSL;
            wgsl.code = WebGpuConversions.ToWgpuStringView(first, code.Length);
            module.nextInChain = &wgsl.chain;

            m_handle = WgpuNative.wgpuDeviceCreateShaderModule(device, &module);
            return (m_handle != null) ? Result.Ok : Result.Fail(ErrorCode.Unknown);
        }
    }

    /// Releases the module. Its table frees it through the device, where Beef had a
    /// destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuShaderModuleRelease(m_handle);
            m_handle = null;
        }
    }

    private static bool IsSpirv(ReadOnlySpan<byte> code) =>
        (code.Length >= 4) && (BitConverter.ToUInt32(code) == SpirvMagic);
}
