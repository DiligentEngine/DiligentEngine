using System;
using Diligent.Core;
using Diligent.GUI;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.VG.SVG;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.Hosting.Tests;

/// What the hosting tests share: a Null device, shader modules of four dummy bytes (the Null
/// backend compiles nothing), and the pictures they bake.
internal static class HostingFixtures
{
    public const string RedPicture =
        "<svg width='24' height='12'><rect width='24' height='12' fill='red'/></svg>";

    public const string SquarePicture =
        "<svg width='8' height='8'><rect width='8' height='8'/></svg>";

    public static bool Near(float a, float b, float epsilon = 0.001f) =>
        CoreMath.Abs(a - b) <= epsilon;

    /// A module the caller destroys.
    public static ShaderModuleHandle MakeModule(IDevice device)
    {
        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Code = new byte[4],
            EntryPoint = "main",
        };

        Result<ShaderModuleHandle> module = device.CreateShaderModule(desc);
        return module.IsOk ? module.Value : ShaderModuleHandle.Invalid;
    }

    /// A document. WHERE THE BEEF'S CALLER DELETED IT, nothing does: the collector takes it once
    /// no bake keeps it.
    public static SVGDocument? LoadPicture(ReadOnlySpan<char> markup)
    {
        Result<SVGDocument> document = SVGLoader.Load(markup);
        return document.IsOk ? document.Value : null;
    }
}

/// A Null backend and its device, the two VG shaders on it, and a command pool.
internal sealed class NullRhiBed : IDisposable
{
    public NullRhiBed()
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;
        Vs = HostingFixtures.MakeModule(Device);
        Fs = HostingFixtures.MakeModule(Device);
        Pool = Device.CreateCommandPool(QueueType.Graphics).Value;
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public ShaderModuleHandle Vs { get; private set; }

    public ShaderModuleHandle Fs { get; private set; }

    public ICommandPool? Pool { get; private set; }

    /// The two shaders every draw needs.
    public VgShaderSet Shaders
    {
        get
        {
            VgShaderSet shaders = new VgShaderSet
            {
                Vertex = Vs,
                Fragment = Fs,
            };

            return shaders;
        }
    }

    /// An encoder on the pool, for Done.
    public ICommandEncoder Encoder() => Pool!.CreateEncoder().Value;

    public void Done(ICommandEncoder encoder)
    {
        _ = encoder.Finish();
        ICommandEncoder? made = encoder;
        Pool!.DestroyEncoder(ref made);
    }

    public void Dispose()
    {
        ICommandPool? pool = Pool;
        Device.DestroyCommandPool(ref pool);
        Pool = pool;
        ShaderModuleHandle fs = Fs;
        Device.DestroyShaderModule(ref fs);
        Fs = fs;
        ShaderModuleHandle vs = Vs;
        Device.DestroyShaderModule(ref vs);
        Vs = vs;
        Device.Destroy();
        Backend.Destroy();
    }
}
