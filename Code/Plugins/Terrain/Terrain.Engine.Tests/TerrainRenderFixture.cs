using System;
using System.Collections.Generic;
using Diligent.RHI;
using Diligent.RHI.Null;
using Diligent.Runtime;
using Diligent.Shaders;
using Diligent.VFS;

namespace Terrain.Tests;

/// A null device, a colour target, an encoder, and the REAL shader compiler over the engine's
/// own terrain shaders.
///
/// The point is that the draw path is exercised end to end: nothing here checks what a shader
/// computes, but the renderer emits no draws at all without a pipeline, and there is no
/// pipeline without the shaders having built.
///
/// The shaders come from DataRoot.FindDataRoot, which walks up for the marker file where the
/// Beef walked up for the folder itself. DISPOSABLE where the Beef had a destructor, and the
/// tear down order is that destructor's.
public sealed class TerrainRenderFixture : IDisposable
{
    private readonly ShaderCompiler? m_compiler;

    /// The data root with the official plugins' data laid over it (their packages beside it in the
    /// checkout), as a host's data mount reads it: terrain's shaders are in its package.
    private readonly LayeredFileSystem? m_dataMount;
    private readonly FileShaderSourceProvider? m_provider;
    private IBackend? m_backend;
    private ICommandPool? m_pool;
    private ICommandEncoder? m_encoder;
    private TextureHandle m_color;
    private TextureViewHandle m_colorView;

    public TerrainRenderFixture(uint width = 256, uint height = 256)
    {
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
            "terrain.test.color");
        if (!device.CreateTexture(desc).TryGetValue(out m_color))
        {
            return;
        }

        TextureViewDesc viewDesc = new TextureViewDesc { Format = TextureFormat.BGRA8Unorm };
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

        m_dataMount = new LayeredFileSystem(new NativeFileSystem(dataRoot), "the data root");
        List<PluginDataFolder> plugins = [];
        PluginPackages.FindSourcePluginDataFolders(
            System.IO.Path.GetDirectoryName(dataRoot) ?? string.Empty, plugins);
        foreach (PluginDataFolder plugin in plugins)
        {
            _ = m_dataMount.AddLayer(plugin.Id, new NativeFileSystem(plugin.Folder));
        }
        m_provider = new FileShaderSourceProvider();
        if (m_provider.Initialize(m_dataMount, ShaderSystemHost.ShaderFolder).IsError)
        {
            return;
        }

        ShaderSystem shaders = new ShaderSystem(compiler, device);

        // Nothing here reads the bytecode's quality, and optimization is most of what the
        // compiler spends its time on.
        shaders.OptimizationLevel = 0;
        shaders.SetSourceProvider(m_provider);
        shaders.SetIncludeResolver(m_provider);
        Shaders = shaders;

        Ready = true;
    }

    /// False when this checkout has no shader directory, which is the one thing that makes
    /// these unrunnable rather than failing.
    public bool Ready { get; }

    public IDevice? Device { get; }

    public ShaderSystem? Shaders { get; }

    public TextureViewHandle ColorView => m_colorView;

    public ICommandEncoder Encoder => m_encoder!;

    public void Dispose()
    {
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
