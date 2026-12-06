namespace Diligent.Samples.Framework;

/// Which RHI backend a sample runs on.
///
/// Chosen by a command line flag, so one built sample can be pointed at whichever backend a
/// machine has rather than needing a build per backend.
///
/// DX12 and WebGPU are still named here, as the Beef named them, so the flags keep their meaning
/// and a sample that asks for one gets a clear answer rather than silently running on Vulkan.
/// Neither backend is ported yet.
public enum BackendType
{
    Vulkan,
    DX12,
    WebGPU,
}
