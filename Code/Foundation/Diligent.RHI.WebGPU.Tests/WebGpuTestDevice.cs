namespace Diligent.RHI.WebGPU.Tests;

/// Brings a live device up on this machine, for the cases that need a real GPU.
///
/// Hands back null rather than failing when the machine has no usable WebGPU, so a headless
/// runner stays green: the cases that need a device skip, the way the Vulkan suites do. The
/// DEVICE belongs to the adapter behind it, which belongs to the backend, so destroying the
/// backend is all a case has to do.
internal static class WebGpuTestDevice
{
    public static IDevice? TryCreate(WebGpuBackend backend)
    {
        if (backend.Initialize().IsError)
        {
            return null;
        }

        System.ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return null;
        }

        return adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device)
            ? device
            : null;
    }
}
