using System;
using Diligent.RHI;

namespace Diligent.RHI.Null.Tests;

/// A backend and a device on it, torn down together.
///
/// It stands in for the Beef's `let backend = NullRhi.CreateBackend(); defer delete backend;`,
/// which every case opened with: `delete` ran the backend's destructor, which freed its adapter's
/// devices and their tables. C# has no destructor to lean on, so the backend's Destroy does that
/// work and this holder is what calls it.
internal sealed class NullHost : IDisposable
{
    public NullHost() => Device = MakeDevice();

    public IBackend Backend { get; } = NullRhi.CreateBackend();

    public IDevice Device { get; }

    /// The null device behind Device, for the tests that read its own surface.
    public NullDevice Null => (NullDevice)Device;

    /// A second device on the same adapter, for the tests that check one device refuses another's
    /// handles.
    public IDevice MakeDevice() =>
        Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

    public void Dispose() => Backend.Destroy();
}

/// Counts the stale-use lines the device reports that name `Needle`.
internal sealed class StaleLines
{
    public string Needle = string.Empty;
    public int Count;

    public void Take(string line)
    {
        if (line.Contains("[RHI] stale", StringComparison.Ordinal)
            && line.Contains(Needle, StringComparison.Ordinal))
        {
            Count++;
        }
    }
}
