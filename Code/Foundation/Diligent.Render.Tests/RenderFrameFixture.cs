using System;
using System.Text;
using Diligent.Core;
using Diligent.Materials;
using Diligent.Materials.PipelineCache;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Shaders;
using Diligent.VFS;
using Xunit;

namespace Diligent.Render.Tests;

/// A NULL DEVICE, the real shader compiler over the engine's own shaders, and the systems a
/// renderer is built on.
///
/// The point is the whole dispatch path: extraction, the sort, the mesh upload, the pipeline
/// build, the graph's declaration and its execution. Nothing here checks what a shader
/// computes; it checks that the passes are declared and the pipelines built at all, which is
/// exactly what a null device can answer and a data layer test cannot.
///
/// DISPOSABLE where the Beef had a destructor, and the tear down order is that destructor's: the
/// material system holds groups built on the device, so it goes before the device, and the
/// backend that owns the adapter goes last. The shaders are found with DataRoot.FindDataRoot,
/// which walks up for the marker file, where the Beef walked up for the folder itself.
///
/// It lands with MeshRenderer because its cases are the first to need it; RenderFrame's own
/// suites are its other callers.
internal sealed class RenderFrameFixture : IDisposable
{
    private IBackend? m_backend;
    private ICommandPool? m_pool;
    private ICommandEncoder? m_encoder;
    private readonly ShaderCompiler? m_compiler;
    private readonly NativeFileSystem? m_dataMount;
    private readonly FileShaderSourceProvider? m_provider;
    private TextureHandle m_color;
    private TextureViewHandle m_colorView;

    public RenderFrameFixture(uint width = 128, uint height = 128, uint framesInFlight = 2)
    {
        FramesInFlight = framesInFlight;
        IBackend backend = NullRhi.CreateBackend();
        m_backend = backend;

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty
            || !adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
        {
            return;
        }

        Device = device;

        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.BGRA8Unorm, width, height, 1,
            "test.color");
        if (!device.CreateTexture(desc).TryGetValue(out m_color))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Label = "RenderFrameFixture",
            Format = TextureFormat.BGRA8Unorm,
        };

        if (!device.CreateTextureView(m_color, viewDesc).TryGetValue(out m_colorView))
        {
            return;
        }

        if (!device.CreateCommandPool(QueueType.Graphics).TryGetValue(out m_pool))
        {
            return;
        }

        if (!m_pool.CreateEncoder().TryGetValue(out m_encoder))
        {
            return;
        }

        ShaderCompiler compiler = new ShaderCompiler();
        m_compiler = compiler;
        if (compiler.Initialize().IsError)
        {
            return;
        }

        string dataRoot = DataRoot.FindDataRoot();
        if (string.IsNullOrEmpty(dataRoot))
        {
            return;
        }

        m_dataMount = new NativeFileSystem(dataRoot);
        m_provider = new FileShaderSourceProvider();
        if (m_provider.Initialize(m_dataMount, ShaderSystemHost.ShaderFolder).IsError)
        {
            return;
        }

        ShaderSystem shaders = new ShaderSystem(compiler, device);

        // Nothing here reads the bytecode's quality, and optimization is most of what DXC
        // spends its time on.
        shaders.OptimizationLevel = 0;
        shaders.SetSourceProvider(m_provider);
        shaders.SetIncludeResolver(m_provider);
        Shaders = shaders;

        PsoCache = new PipelineStateCache(shaders, device);
        MaterialSystem materials = new MaterialSystem();
        if (materials.Initialize(device).IsError)
        {
            Materials = materials;
            return;
        }

        Materials = materials;
        Ready = true;
    }

    /// False when this checkout has no shader directory, which is the one thing that makes
    /// the frame tests unrunnable rather than failing.
    public bool Ready { get; }

    public uint FramesInFlight { get; }

    public IDevice? Device { get; }

    public ShaderSystem? Shaders { get; }

    public PipelineStateCache? PsoCache { get; }

    public MaterialSystem? Materials { get; }

    public TextureViewHandle ColorView => m_colorView;

    public ICommandEncoder Encoder => m_encoder!;

    /// RegisterBufferShader's name.
    public const string BufferShader = "forward_own_buffer";

    /// The forward shader with its material's constants in a buffer of the material's own: its
    /// stages' declared variants leave out MATERIAL_TABLE, as a shader that declares its own block
    /// does.
    public void RegisterBufferShader()
    {
        foreach (Diligent.Shaders.ShaderStage stage in
            new[] { Diligent.Shaders.ShaderStage.Vertex, Diligent.Shaders.ShaderStage.Fragment })
        {
            StringBuilder hlsl = new StringBuilder();
            StringBuilder entryPoint = new StringBuilder();
            Assert.True(m_provider!.FetchSource("forward", stage, hlsl, entryPoint));
            ShaderFlags declared = Shaders!.DeclaredVariants("forward", stage);
            Assert.True(declared.HasFlag(ShaderFlags.MaterialTable));
            Shaders.RegisterSource(BufferShader, stage, hlsl.ToString(), entryPoint.ToString(),
                declared & ~ShaderFlags.MaterialTable);
        }
    }

    /// A renderer on this fixture's systems, initialised; null when it could not be brought up
    /// (no shaders on this machine), which skips the case as the Beef's early return did.
    public MeshRenderer? MakeMeshRenderer()
    {
        if (!Ready)
        {
            return null;
        }

        MeshRenderer renderer = new MeshRenderer(Device!, Shaders!, PsoCache!, Materials!,
            FramesInFlight);
        if (renderer.Initialize().IsError)
        {
            renderer.Dispose();
            return null;
        }

        return renderer;
    }

    /// A camera looking at the origin from a few units back, which frames a unit cube.
    public static ViewCamera LookingAtTheOrigin(float distance = 5.0f)
    {
        ViewCamera camera = new ViewCamera
        {
            View = Float4x4.LookAtRH(new Float3(0, 0, distance), new Float3(0, 0, 0),
                new Float3(0, 1, 0)),
            Projection = Float4x4.PerspectiveFovRH(1.0472f, 1.0f, 0.1f, 100.0f),
            Position = new Float3(0, 0, distance),
            FarZ = 100.0f,
        };

        return camera;
    }

    public void Dispose()
    {
        // The material system holds groups built on the device, so it goes before the device.
        Materials?.Dispose();
        PsoCache?.Dispose();
        Shaders?.Dispose();
        m_compiler?.Dispose();

        if (Device != null)
        {
            if (m_encoder != null)
            {
                m_pool!.DestroyEncoder(ref m_encoder);
            }

            if (m_pool != null)
            {
                Device.DestroyCommandPool(ref m_pool);
            }

            if (m_colorView.IsValid)
            {
                Device.DestroyTextureView(ref m_colorView);
            }

            if (m_color.IsValid)
            {
                Device.DestroyTexture(ref m_color);
            }

            Device.Destroy();
        }

        if (m_backend != null)
        {
            m_backend.Destroy();
            m_backend = null;
        }
    }
}
