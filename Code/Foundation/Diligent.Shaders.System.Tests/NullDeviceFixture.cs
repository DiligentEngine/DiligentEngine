namespace Diligent.Shaders.System.Tests;

using global::System;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

/// One Null backend device, and one DXC compiler, for a whole suite.
///
/// The Beef built both per case, because its runner had no fixture to hang them on. Nothing
/// here mutates either, and a device costs a backend and an adapter walk, so they are made
/// once and torn down in order: the Beef's per case `defer` block is this fixture's Dispose.
public sealed class NullDeviceFixture : IDisposable
{
    private IBackend? m_backend;

    public NullDeviceFixture()
    {
        IBackend backend = NullRhi.CreateBackend();
        m_backend = backend;

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (!adapters.IsEmpty
            && adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
        {
            Device = device;
        }

        Diligent.Shaders.ShaderCompiler compiler = new Diligent.Shaders.ShaderCompiler();
        if (compiler.Initialize().IsOk)
        {
            Compiler = compiler;
        }
        else
        {
            compiler.Dispose();
        }
    }

    /// The Null device. Never null in practice: the Null backend always has an adapter.
    public IDevice? Device { get; }

    /// DXC, or null on a machine without it.
    public Diligent.Shaders.ShaderCompiler? Compiler { get; }

    /// The device, which every case needs.
    public IDevice RequireDevice()
    {
        Assert.NotNull(Device);
        return Device;
    }

    /// The compiler, skipping the calling case where this machine has no DXC.
    public Diligent.Shaders.ShaderCompiler RequireCompiler()
    {
        if (Compiler == null)
        {
            Assert.Skip("no DXC runtime");
        }

        return Compiler!;
    }

    public void Dispose()
    {
        // The compiler first, then the device, then the backend that owns the adapter: the
        // order the Beef's defer block unwound in.
        Compiler?.Dispose();
        Device?.Destroy();
        if (m_backend != null)
        {
            m_backend.Destroy();
            m_backend = null;
        }
    }
}
