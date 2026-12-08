using System;
using Diligent.Core;

namespace Diligent.RHI.DX12.Tests;

/// Brings a live device up on this machine, for the cases that need a real GPU.
///
/// Hands back null rather than failing when the machine has no usable D3D12, so a headless
/// runner stays green: the cases that need a device skip, the way the Vulkan and WebGPU suites
/// do. The DEVICE belongs to the adapter behind it, which belongs to the backend, so destroying
/// the backend is all a case has to do.
internal static class DxTestDevice
{
    public static IDevice? TryCreate(DxBackend backend) => TryCreate(backend, false);

    /// With `validation` the DEBUG LAYER is on, which is what turns a wrong barrier before
    /// state from undefined behaviour into a message the device drains on WaitIdle.
    ///
    /// The layer is process wide and must be switched on before any device is made, so a case
    /// using this takes the shared collection: see SharedGlobals.
    public static IDevice? TryCreate(DxBackend backend, bool validation)
    {
        if (backend.Initialize(validation).IsError)
        {
            return null;
        }

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return null;
        }

        return adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device)
            ? device
            : null;
    }
}
