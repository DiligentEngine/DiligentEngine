using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Shaders;
using Diligent.VFS;

namespace Diligent.VG.Backend.Tests;

/// A real device and the engine's own vector shaders.
///
/// SKIPS rather than fails where there is no device or no shader directory: a machine that
/// cannot answer the question has not answered it wrongly.
///
/// IDisposable where the Beef had a destructor, and every case holds it in a `using`: a C#
/// finalizer runs on a thread of its own at a time nobody chose, which is no place to tear a
/// GPU device down.
internal sealed class VGProbeFixture : IDisposable
{
    /// The data root mounted for this fixture, which is where the shaders come from.
    public NativeFileSystem? DataMount { get; private set; }

    public IBackend? Backend { get; private set; }

    public IDevice? Device { get; private set; }

    public ShaderSystemHost? Host { get; private set; }

    public bool Ready { get; private set; }

    /// Which backend this fixture was asked for, so an assertion can name it.
    public ProbeBackend Kind { get; private set; }

    public VGProbeFixture(ProbeBackend kind = ProbeBackend.Vulkan)
    {
        Kind = kind;

        switch (kind)
        {
            case ProbeBackend.Vulkan:
                if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? vulkan))
                {
                    return;
                }

                Backend = vulkan;
                break;

            case ProbeBackend.WebGpu:
                if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? webgpu))
                {
                    return;
                }

                Backend = webgpu;
                break;

            case ProbeBackend.Dx12:
                // No DX12 off Windows, so this fixture is simply not ready. The Beef guarded
                // the whole `using` out with `#if BF_PLATFORM_WINDOWS`, the namespace itself
                // not existing there; the C# backend is one assembly with a platform floor, so
                // the check is at RUN TIME and the reference always compiles.
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
                {
                    return;
                }

                if (!DxRhi.CreateBackend(false).TryGetValue(out IBackend? dx12))
                {
                    return;
                }

                Backend = dx12;
                break;

            default:
                return;
        }

        Device = RhiTestSupport.MakeTestDevice(Backend);
        if (Device == null)
        {
            return;
        }

        string dataRoot = DataRoot.FindDataRoot();
        if (string.IsNullOrEmpty(dataRoot))
        {
            return;
        }

        DataMount = new NativeFileSystem(dataRoot);

        Host = new ShaderSystemHost();
        if (Host.Initialize(Device, DataMount).IsError)
        {
            return;
        }

        Ready = true;
    }

    public void Dispose()
    {
        Host?.Shutdown();
        Host = null;

        Device?.Destroy();
        Device = null;

        Backend?.Destroy();
        Backend = null;

        DataMount = null;
        Ready = false;
    }
}
