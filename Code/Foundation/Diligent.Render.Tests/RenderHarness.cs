using System;
using Diligent.RHI;
using Diligent.RHI.Null;

namespace Diligent.Render.Tests;

/// A Null backend and a device off its first adapter: what the GPU resource suites allocate
/// against, with no real adapter in the room.
///
/// DISPOSABLE where the Beef deleted the backend field, and Destroy rather than Dispose on the way
/// out: the backend frees the adapter's devices under it, which is what MaterialSystemFixture and
/// NullHost both do.
internal sealed class RenderHarness : IDisposable
{
    public RenderHarness()
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public void Dispose() => Backend.Destroy();
}
