using System;
using System.Text;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.DX12;
using Diligent.RHI.TestSupport;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Shaders;
using Diligent.VFS;

namespace Diligent.Render.Backend.Tests;

/// A REAL device and the engine's own shaders, for the probes that can only be answered by
/// looking at pixels a GPU actually wrote.
///
/// Builds on whichever backend is asked for.
///
/// SKIPS rather than fails where there is no device or no shader directory: a machine that
/// cannot answer the question has not answered it wrongly, and a suite that goes red on a box
/// without a GPU teaches everyone to ignore it.
///
/// IDisposable where the Beef had a destructor, and every case holds it in a `using`: a C#
/// finalizer runs on a thread of its own at a time nobody chose, which is no place to tear a
/// GPU device down.
internal sealed class BackendProbeFixture : IDisposable
{
    public BackendProbeFixture(ProbeBackend kind = ProbeBackend.Vulkan)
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

    /// The data root mounted for this fixture, which is where the shaders come from.
    public NativeFileSystem? DataMount { get; private set; }

    public IBackend? Backend { get; private set; }

    public IDevice? Device { get; private set; }

    public ShaderSystemHost? Host { get; private set; }

    /// False when this box has no device for the backend asked for, or this checkout no
    /// shaders.
    public bool Ready { get; private set; }

    /// Which backend this fixture was asked for, so an assertion can name it.
    public ProbeBackend Kind { get; private set; }

    public ShaderSystem? Shaders => Host?.System;

    /// RegisterBufferShader's name.
    public const string BufferShader = "forward_own_buffer";

    /// The forward shader with its material's constants in a buffer of the material's own: its
    /// stages' declared variants leave out MATERIAL_TABLE.
    public void RegisterBufferShader()
    {
        ShaderSystem shaders = Shaders!;
        foreach (Diligent.Shaders.ShaderStage stage in
            new[] { Diligent.Shaders.ShaderStage.Vertex, Diligent.Shaders.ShaderStage.Fragment })
        {
            StringBuilder hlsl = new StringBuilder();
            StringBuilder entryPoint = new StringBuilder();
            if (!shaders.SourceProvider!.FetchSource("forward", stage, hlsl, entryPoint))
            {
                throw new InvalidOperationException("the forward shader is not served");
            }

            shaders.RegisterSource(BufferShader, stage, hlsl.ToString(), entryPoint.ToString(),
                shaders.DeclaredVariants("forward", stage) & ~ShaderFlags.MaterialTable);
        }
    }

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
