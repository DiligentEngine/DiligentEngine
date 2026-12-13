using System;
using Diligent.RHI;
using Diligent.RHI.Null;

namespace Terrain.Tests;

/// A bare null device, which is all the cache tests need: they check what was created and
/// destroyed, not what any of it draws.
public sealed class NullDeviceFixture : IDisposable
{
    public NullDeviceFixture()
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public void Dispose()
    {
        Device.Destroy();
        Backend.Destroy();
    }
}
