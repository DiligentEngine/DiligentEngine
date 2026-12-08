using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A pipeline's push constant emulation binding, snapshotted onto the pipeline so a pass
/// encoder can resolve it when the pipeline is set.
///
/// Group is -1 when the pipeline issues NATIVE immediates and there is no emulation at all.
/// Otherwise the block binds as a uniform at that group, binding zero.
///
/// Group defaults to -1, so this carries the explicit parameterless constructor C# needs to
/// RUN that initialiser: `new PushConstantEmulation()` means "no emulation", where `default`
/// would mean group 0, which is a real group.
public unsafe struct PushConstantEmulation
{
    public PushConstantEmulation()
    {
    }

    public int Group = -1;

    public WGPUBindGroupLayout* Layout = null;

    public uint BlockSize = 0;
}
