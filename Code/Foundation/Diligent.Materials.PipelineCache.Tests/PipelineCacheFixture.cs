using System;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Shaders;

namespace Diligent.Materials.PipelineCache.Tests;

/// A null device, a shader system fed from a COOKED PACK, a pipeline layout, and the cache.
///
/// The pack rather than a compiler, because nothing here is about compiling: the cache
/// wants a module to point at and a version to poll. Driving it this way also means the
/// tests run everywhere rather than only where a shader compiler happens to be installed.
///
/// DISPOSABLE where the Beef had a destructor, and the order is the same reason it had one: the
/// cache holds pipelines built on the device and the system holds modules, so both go before
/// the device does.
public sealed class PipelineCacheFixture : IDisposable
{
    public PipelineCacheFixture()
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

        Shaders = new ShaderSystem(Device);
        Shaders.SetCookedPack(Pack);

        Layout = Device.CreatePipelineLayout(new PipelineLayoutDesc
        {
            Label = "PipelineCacheFixture",
        }).Value;
        Cache = new PipelineStateCache(Shaders, Device);
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public CookedShaderPack Pack { get; } = new CookedShaderPack();

    public ShaderSystem Shaders { get; }

    public PipelineLayoutHandle Layout { get; private set; }

    public PipelineStateCache Cache { get; }

    public void Dispose()
    {
        Cache.Dispose();
        Shaders.Dispose();

        if (Layout.IsValid)
        {
            PipelineLayoutHandle layout = Layout;
            Device.DestroyPipelineLayout(ref layout);
            Layout = PipelineLayoutHandle.Invalid;
        }

        Device.Destroy();
        Backend.Destroy();
    }

    /// Puts a variant in the pack. The bytes are never executed: the null backend takes
    /// whatever it is handed, and the cache only needs a module to point at.
    public void Cook(string name, Diligent.Shaders.ShaderStage stage,
        ShaderFlags flags = ShaderFlags.None)
    {
        byte[] blob = [1, 2, 3, 4];
        Pack.Add(name, stage, flags,
            ShaderSystem.SelectCookedFormat(Device.PreferredShaderFormat), blob);

        // As the cook records it: a cooked stage without its entry point is refused.
        Pack.AddEntryPoint(name, stage, ShaderCorpus.EntryPoint);
    }

    /// The usual pair.
    public void CookBothStages(string name)
    {
        Cook(name, Diligent.Shaders.ShaderStage.Vertex);
        Cook(name, Diligent.Shaders.ShaderStage.Fragment);
    }
}
