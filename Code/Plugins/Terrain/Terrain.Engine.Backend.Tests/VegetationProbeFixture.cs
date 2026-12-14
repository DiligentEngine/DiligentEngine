using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Runtime;
using Diligent.Shaders;
using Diligent.VFS;

namespace Terrain.Tests;

/// A real device and the engine's own terrain shaders, on whichever backend is asked for.
///
/// The vegetation probes stand their own up rather than sharing the terrain's, as the Beef's
/// two fixtures did: one file per source file, and the grass frame wants no validation layers.
///
/// SKIPS rather than fails where there is no device or no shader directory: a box without
/// that backend has not answered the question wrongly.
///
/// IDisposable where the Beef had a destructor, and every case holds it in a `using`: a C#
/// finalizer runs on a thread of its own at a time nobody chose, which is no place to tear a
/// GPU device down.
internal sealed class VegetationProbeFixture : IDisposable
{
    public VegetationProbeFixture(ProbeBackend kind = ProbeBackend.Vulkan)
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

        DataMount = new LayeredFileSystem(new NativeFileSystem(dataRoot), "the data root");
        List<PluginDataFolder> plugins = [];
        PluginPackages.FindSourcePluginDataFolders(
            System.IO.Path.GetDirectoryName(dataRoot) ?? string.Empty, plugins);
        foreach (PluginDataFolder plugin in plugins)
        {
            _ = DataMount.AddLayer(plugin.Id, new NativeFileSystem(plugin.Folder));
        }

        Host = new ShaderSystemHost();
        if (Host.Initialize(Device, DataMount).IsError)
        {
            return;
        }

        Ready = true;
    }

    /// The data root with the official plugins' data laid over it (their packages beside it in the
    /// checkout), as a host's data mount reads it: terrain's shaders are in its package.
    public LayeredFileSystem? DataMount { get; private set; }

    public IBackend? Backend { get; private set; }

    public IDevice? Device { get; private set; }

    public ShaderSystemHost? Host { get; private set; }

    /// False when this box has no device for the backend asked for, or this checkout no
    /// shaders.
    public bool Ready { get; private set; }

    /// Which backend this fixture was asked for, so a skip message can name it.
    public ProbeBackend Kind { get; private set; }

    public ShaderSystem? Shaders => Host?.System;

    /// Why a case skipped, naming the backend it asked for.
    public string NotReady() =>
        $"no usable {Kind} device, or no shader directory, on this machine";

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
