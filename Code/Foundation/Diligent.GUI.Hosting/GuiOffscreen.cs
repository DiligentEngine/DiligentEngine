using System;
using System.Diagnostics;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Capture;
using Diligent.VG;
using Diligent.VG.Renderer;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI;

// GuiOffscreen: a root drawn into a picture on the host's device.
//
// What a test or a tool draws with, not a window: the image tests' pictures, the bench's frames, a
// sweep's or an audit's. A target of a size and format of its own, a VG renderer and pass targets
// of its own (the bakes registered with it, as with a window's), drawn on an encoder and fence of
// its own and waited for, so a picture asked for is read back in the call. Each draw times its
// stages: the GUI's draw, the renderer's prepare, and the GPU's work with the wait.
//
// The device is idled before a draw: the host's windows may share the baker's frame slots.
public sealed class GuiOffscreen : IDisposable
{
    private readonly VGRenderer m_renderer = new VGRenderer();
    private readonly VGPassTargets m_targets = new VGPassTargets();
    private readonly ScreenshotCapture m_capture = new ScreenshotCapture();

    /// Borrowed: it outlives this.
    private readonly GuiHost m_host;

    private readonly TextureFormat m_format;
    private readonly VGBlendSpace m_space;

    private readonly VGContext? m_canvas;
    private TextureHandle m_texture = TextureHandle.Invalid;
    private TextureViewHandle m_view = TextureViewHandle.Invalid;
    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private bool m_disposed;

    /// A `width` by `height` target in `format` (one a picture can be read back from: 8-bit RGBA
    /// or BGRA), blending in `space`. The host is borrowed and outlives this.
    public GuiOffscreen(GuiHost host, uint width, uint height,
        TextureFormat format = TextureFormat.RGBA8UnormSrgb,
        VGBlendSpace space = VGBlendSpace.Linear)
    {
        ArgumentNullException.ThrowIfNull(host);

        m_host = host;
        Width = width;
        Height = height;
        m_format = format;
        m_space = space;

        IDevice? device = host.Device;
        if ((device == null) || !host.Shaders.IsUsable || (width == 0) || (height == 0))
        {
            return;
        }

        TextureDesc desc = TextureDesc.RenderTarget(format, width, height);
        desc.Usage |= TextureUsage.CopySrc;
        Result<TextureHandle> texture = device.CreateTexture(desc);
        if (texture.IsOk)
        {
            m_texture = texture.Value;
        }

        if (m_texture.IsValid)
        {
            Result<TextureViewHandle> view =
                device.CreateTextureView(m_texture, new TextureViewDesc());
            if (view.IsOk)
            {
                m_view = view.Value;
            }
        }

        if (m_view.IsValid)
        {
            Result<ICommandPool> pool = device.CreateCommandPool(QueueType.Graphics);
            if (pool.IsOk)
            {
                m_pool = pool.Value;
            }
        }

        if (m_pool != null)
        {
            Result<IFence> fence = device.CreateFence(0);
            if (fence.IsOk)
            {
                m_fence = fence.Value;
            }
        }

        if (m_fence == null)
        {
            return;
        }

        m_targets.Configure(device);
        bool targets = m_targets.Create(format, width, height);
        VGTargetConfig config = targets ? m_targets.ConfigFor(space) : new VGTargetConfig();
        config.BlendSpace = space;
        VgShaderSet shaders = host.Shaders;
        if (m_renderer.Initialize(
            device,
            shaders.Vertex,
            shaders.Fragment,
            format,
            1,
            shaders.DistanceField,
            shaders.GradientRadial,
            shaders.GradientConic,
            config,
            shaders.BoxShadow,
            shaders.BoxVertex,
            shaders.BoxFragment,
            shaders.Layer,
            shaders.BlurVertex,
            shaders.BlurFragment,
            shaders.UnifiedVertex,
            shaders.UnifiedFragment).IsError)
        {
            return;
        }

        m_canvas = new VGContext(host.Fonts);
        m_canvas.SetPerPixelGradients(
            shaders.GradientRadial.IsValid && shaders.GradientConic.IsValid);
        m_canvas.SetAnalyticBoxes(shaders.BoxVertex.IsValid && shaders.BoxFragment.IsValid);
        m_canvas.SetLayers(shaders.Layer.IsValid);
        m_canvas.SetStencilFills(m_renderer.StencilFillsSupported);
        if (host.EnsureBaker(format, space))
        {
            host.Baker!.AddTarget(m_renderer);
        }

        IsReady = true;
    }

    public bool IsReady { get; }

    public uint Width { get; }

    public uint Height { get; }

    /// The colour target the last draw went into (left in ShaderRead). This one's.
    public TextureHandle Texture => m_texture;

    /// `root` styled, laid out at this target's size (at its own display scale) and drawn, the
    /// GPU's work waited for. False when the target is not ready.
    public bool Draw(SceneRoot root)
    {
        Times times = new Times();
        return Render(root, null, null, ref times);
    }

    /// Draw, the stages timed into `times`.
    public bool Draw(SceneRoot root, out Times times)
    {
        times = new Times();
        return Render(root, null, null, ref times);
    }

    /// Draw, and the picture read back into `outImage` and written to `path` as a PNG.
    public bool Picture(SceneRoot root, string path, Diligent.Imaging.Image outImage)
    {
        Times times = new Times();
        return Render(root, path, outImage, ref times);
    }

    /// Picture, the stages timed into `times`.
    public bool Picture(SceneRoot root, string path, Diligent.Imaging.Image outImage,
        out Times times)
    {
        times = new Times();
        return Render(root, path, outImage, ref times);
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        IDevice? device = m_host.Device;
        if (device == null)
        {
            return;
        }

        device.WaitIdle();

        // Its read back buffer.
        m_capture.Release(device);
        m_host.Baker?.RemoveTarget(m_renderer);
        if (m_renderer.IsInitialized)
        {
            m_renderer.Dispose();
        }

        m_targets.Destroy();
        if (m_fence != null)
        {
            IFence? fence = m_fence;
            device.DestroyFence(ref fence);
            m_fence = null;
        }

        if (m_pool != null)
        {
            ICommandPool? pool = m_pool;
            device.DestroyCommandPool(ref pool);
            m_pool = null;
        }

        if (m_view.IsValid)
        {
            TextureViewHandle view = m_view;
            device.DestroyTextureView(ref view);
            m_view = TextureViewHandle.Invalid;
        }

        if (m_texture.IsValid)
        {
            TextureHandle texture = m_texture;
            device.DestroyTexture(ref texture);
            m_texture = TextureHandle.Invalid;
        }
    }

    private bool Render(SceneRoot root, string? path, Diligent.Imaging.Image? outImage,
        ref Times times)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (!IsReady)
        {
            return false;
        }

        IDevice device = m_host.Device!;

        // The baker's frame slots are the windows' too.
        device.WaitIdle();
        root.ViewportSize = new Float2(Width, Height);
        m_host.StyleAndLayOut(root);

        // Closes the frame's stats, as a window's frame does.
        _ = root.NeedsFrame();

        Stopwatch drawWatch = Stopwatch.StartNew();
        m_canvas!.Clear();
        root.DrawFrame(new DrawContext(m_canvas));
        double drawMs = drawWatch.Elapsed.TotalMilliseconds;

        m_pool!.Reset();
        Result<ICommandEncoder> made = m_pool.CreateEncoder();
        if (made.IsError)
        {
            return false;
        }

        ICommandEncoder encoder = made.Value;
        if ((m_host.Baker != null) && m_host.BakerReady)
        {
            _ = m_host.Baker.Record(encoder, 0);
        }

        Stopwatch prepareWatch = Stopwatch.StartNew();
        m_renderer.BeginFrame(0);
        VGRenderSlice slice = m_renderer.Prepare(m_canvas.GetBatch(), 0, Width, Height);
        double prepareMs = prepareWatch.Elapsed.TotalMilliseconds;
        Stopwatch gpuWatch = Stopwatch.StartNew();
        m_renderer.RenderLayers(encoder, 0, slice);
        encoder.TransitionTexture(
            m_texture, ResourceState.Undefined, ResourceState.RenderTarget);

        Color background = m_host.ClearColor;
        ClearColor clear = (m_space == VGBlendSpace.Encoded)
            ? new ClearColor(background.R, background.G, background.B, background.A)
            : new ClearColor(
                CoreMath.SrgbToLinear(background.R),
                CoreMath.SrgbToLinear(background.G),
                CoreMath.SrgbToLinear(background.B),
                background.A);

        RenderPassDesc pass;
        if (m_targets.Matches(Width, Height))
        {
            pass = m_targets.BeginPass(encoder, m_view, clear, "GUI offscreen");
        }
        else
        {
            pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = m_view,
                LoadOp = LoadOp.Clear,
                StoreOp = StoreOp.Store,
                ClearValue = clear,
            });
        }

        IRenderPassEncoder? passEncoder = encoder.BeginRenderPass(pass);
        if (passEncoder != null)
        {
            m_renderer.Render(passEncoder, Width, Height, 0, slice);
            passEncoder.End();
        }

        bool recorded = true;
        if (outImage != null)
        {
            m_capture.Request(path ?? string.Empty);
            recorded = m_capture.Record(
                device, encoder, m_texture, m_format, Width, Height);
        }

        encoder.TransitionTexture(
            m_texture, ResourceState.RenderTarget, ResourceState.ShaderRead);
        ICommandBuffer commands = encoder.Finish();
        ICommandBuffer[] buffers = [commands];
        m_fenceValue++;
        device.GetQueue(QueueType.Graphics, 0).Submit(buffers, m_fence!, m_fenceValue);
        m_fence!.Wait(m_fenceValue, ulong.MaxValue);
        double gpuMs = gpuWatch.Elapsed.TotalMilliseconds;
        ICommandEncoder? spent = encoder;
        m_pool.DestroyEncoder(ref spent);
        times = new Times(drawMs, prepareMs, gpuMs);
        return (outImage == null) || (recorded && m_capture.Complete(device, outImage).IsOk);
    }

    /// What a draw cost, in milliseconds.
    public struct Times
    {
        /// The GUI's draw into the canvas.
        public double Draw = 0.0;

        /// The renderer's upload.
        public double Prepare = 0.0;

        /// The GPU's work, waited for.
        public double Gpu = 0.0;

        public Times()
        {
        }

        public Times(double draw, double prepare, double gpu)
        {
            Draw = draw;
            Prepare = prepare;
            Gpu = gpu;
        }
    }
}
