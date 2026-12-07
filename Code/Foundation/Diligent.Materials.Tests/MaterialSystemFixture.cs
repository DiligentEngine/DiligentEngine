using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.Materials.Tests;

/// A null device with a material system brought up on it.
///
/// DISPOSABLE, where the Beef relied on destructors: the system and the backend both own GPU side
/// state, so a case takes one in a `using` and the teardown is ordered rather than whenever.
internal sealed class MaterialSystemFixture : IDisposable
{
    public MaterialSystemFixture()
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        System = new MaterialSystem();
        Assert.True(System.Initialize(Device).IsOk);
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public MaterialSystem System { get; }

    /// The system first, then the backend: the system destroys the device resources it made, and
    /// the backend's Destroy frees the adapter's devices under them. Backend.Destroy is what
    /// NullHost calls for the same reason.
    public void Dispose()
    {
        System.Dispose();
        Backend.Destroy();
    }
}
