using System;
using Diligent.RHI;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.VG.Renderer.Tests;

/// A null device, two shader modules, and a renderer brought up on them.
///
/// The modules carry no real code: the null backend takes whatever it is handed, and every
/// decision under test is about which pipeline and bind group a command picks rather than about
/// what a shader computes.
internal sealed class RendererFixture : IDisposable
{
    public const int FrameCount = 2;

    public RendererFixture(bool withStencil = false, bool withOptionalShaders = false,
        bool unified = false)
    {
        Backend = NullRhi.CreateBackend();
        Device = Backend.EnumerateAdapters()[0].CreateDevice(new DeviceDesc()).Value;

        VertexShader = CreateModule();
        FragmentShader = CreateModule();

        if (withOptionalShaders)
        {
            DistanceFieldShader = CreateModule();
            GradRadialShader = CreateModule();
            GradConicShader = CreateModule();
            BoxShadowShader = CreateModule();
            BoxVertexShader = CreateModule();
            BoxFragmentShader = CreateModule();
            LayerFragmentShader = CreateModule();
            BlurVertexShader = CreateModule();
            BlurFragmentShader = CreateModule();
        }

        if (unified)
        {
            UnifiedVertexShader = CreateModule();
            UnifiedFragmentShader = CreateModule();
        }

        VGTargetConfig config = new VGTargetConfig();
        if (withStencil)
        {
            config.DepthStencilFormat = VGRenderer.PickStencilCapableFormat(Device, 1);
        }

        Assert.True(Renderer.Initialize(Device, VertexShader, FragmentShader,
            TextureFormat.BGRA8Unorm, FrameCount, DistanceFieldShader, GradRadialShader,
            GradConicShader, config, BoxShadowShader, BoxVertexShader, BoxFragmentShader,
            LayerFragmentShader, BlurVertexShader, BlurFragmentShader, UnifiedVertexShader,
            UnifiedFragmentShader).IsOk);
    }

    public IBackend Backend { get; }

    public IDevice Device { get; }

    public ShaderModuleHandle VertexShader;
    public ShaderModuleHandle FragmentShader;
    public ShaderModuleHandle DistanceFieldShader;
    public ShaderModuleHandle GradRadialShader;
    public ShaderModuleHandle GradConicShader;
    public ShaderModuleHandle BoxShadowShader;
    public ShaderModuleHandle BoxVertexShader;
    public ShaderModuleHandle BoxFragmentShader;
    public ShaderModuleHandle LayerFragmentShader;
    public ShaderModuleHandle BlurVertexShader;
    public ShaderModuleHandle BlurFragmentShader;
    public ShaderModuleHandle UnifiedVertexShader;
    public ShaderModuleHandle UnifiedFragmentShader;

    public VGRenderer Renderer { get; } = new VGRenderer();

    /// How many textures the device holds live: a destroyed one leaves its table at once.
    public uint LiveTextures => ((NullDevice)Device).Textures.Count;

    /// The renderer holds pipelines and buffers built on the device, so it goes first; then the
    /// modules, then the backend, which frees its adapter's devices.
    ///
    /// The Beef did all of this in its destructor. C# has no destructor to lean on here, which is
    /// why the fixture is `IDisposable` and every case holds it in a `using`.
    public void Dispose()
    {
        Renderer.Dispose();

        DestroyModule(ref UnifiedFragmentShader);
        DestroyModule(ref UnifiedVertexShader);
        DestroyModule(ref BlurFragmentShader);
        DestroyModule(ref BlurVertexShader);
        DestroyModule(ref LayerFragmentShader);
        DestroyModule(ref BoxFragmentShader);
        DestroyModule(ref BoxVertexShader);
        DestroyModule(ref BoxShadowShader);
        DestroyModule(ref GradConicShader);
        DestroyModule(ref GradRadialShader);
        DestroyModule(ref DistanceFieldShader);
        DestroyModule(ref FragmentShader);
        DestroyModule(ref VertexShader);

        Device.Destroy();
        Backend.Destroy();
    }

    private ShaderModuleHandle CreateModule()
    {
        ShaderModuleDesc desc = new ShaderModuleDesc
        {
            Label = "RendererFixture.CreateModule",
            Code = new byte[] { 1, 2, 3, 4 },
            EntryPoint = "main",
        };

        return Device.CreateShaderModule(desc).Value;
    }

    private void DestroyModule(ref ShaderModuleHandle module)
    {
        if (module.IsValid)
        {
            Device.DestroyShaderModule(ref module);
        }

        module = ShaderModuleHandle.Invalid;
    }
}
