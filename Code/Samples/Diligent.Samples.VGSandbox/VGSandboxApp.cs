using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.Samples.Framework;
using Diligent.Shaders;
using Diligent.VFS;
using Diligent.VG;
using Diligent.VG.Renderer;

namespace Diligent.Samples.VGSandbox;

/// The whole vector graphics stack end to end, in the style of NanoVG's demo.
///
/// Per frame: a scene draws into a VGContext, the context's batch goes through the VGRenderer, and
/// the renderer records into one render pass. The pass renders into a four sample colour target
/// with a stencil attachment and resolves into the swap chain, because the stencil is what makes
/// the self intersecting fills correct and the multisampling is what makes the moving edges clean.
public sealed class VGSandboxApp : SampleApp
{
    private const int Frames = 2;

    private readonly VGRenderer m_renderer = new VGRenderer();

    /// OWNED: this sample has no application to resolve the data root for it.
    private NativeFileSystem? m_dataMount;
    private ShaderSystemHost? m_shaderHost;

    /// BORROWED from the shader host, which owns and frees the modules.
    private ShaderModuleHandle m_vertexShader;
    private ShaderModuleHandle m_fragmentShader;
    private ShaderModuleHandle m_distanceFieldFragmentShader;
    private ShaderModuleHandle m_radialGradientFragmentShader;
    private ShaderModuleHandle m_conicGradientFragmentShader;
    private ShaderModuleHandle m_boxShadowFragmentShader;

    private TextureHandle m_multisampleColor = TextureHandle.Invalid;
    private TextureViewHandle m_multisampleColorView = TextureViewHandle.Invalid;
    private TextureHandle m_depthStencil = TextureHandle.Invalid;
    private TextureViewHandle m_depthStencilView = TextureViewHandle.Invalid;

    /// Whether the renderer was brought up with multisampling and a stencil.
    private bool m_quality;

    private ICommandPool? m_pool;
    private IFence? m_fence;
    private ulong m_fenceValue;
    private int m_frameIndex;

    private SandboxScene? m_scene;
    private VGContext? m_vg;

    public VGSandboxApp() => SetWindowSize(1000, 720);

    protected override string Title => "VG Sandbox";

    protected override uint BufferCount => Frames;

    protected override Result OnInit()
    {
        // The VG shaders come out of the engine corpus, resolved the same way the runtime UI
        // resolves them, rather than being compiled from a string in this file. This sample is
        // not an application, so it finds the data root itself.
        string dataRoot = Diligent.VFS.DataRoot.FindDataRoot();
        if (dataRoot.Length == 0)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        m_dataMount = new NativeFileSystem(dataRoot);

        m_shaderHost = new ShaderSystemHost();
        if (m_shaderHost.Initialize(Device!, m_dataMount).IsError)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        m_vertexShader = m_shaderHost.GetVariant("vg", Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        m_fragmentShader = m_shaderHost.GetVariant("vg", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_distanceFieldFragmentShader = m_shaderHost.GetVariant("vg_df", Diligent.Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        m_radialGradientFragmentShader = m_shaderHost.GetVariant("vg_grad_radial",
            Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_conicGradientFragmentShader = m_shaderHost.GetVariant("vg_grad_conic",
            Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_boxShadowFragmentShader = m_shaderHost.GetVariant("vg_shadow", Diligent.Shaders.ShaderStage.Fragment,
            ShaderFlags.None);
        if (!m_vertexShader.IsValid || !m_fragmentShader.IsValid
            || !m_distanceFieldFragmentShader.IsValid || !m_radialGradientFragmentShader.IsValid
            || !m_conicGradientFragmentShader.IsValid || !m_boxShadowFragmentShader.IsValid)
        {
            Console.Error.WriteLine("VGSandbox: a VG shader variant did not resolve");
            return Result.Fail(ErrorCode.NotFound);
        }

        // Four sample colour plus a stencil. Failing that, which would be unusual on a desktop
        // adapter, falls back to a plain single sampled pass with tessellated fills.
        VGTargetConfig targetConfig = new VGTargetConfig();
        if (CreateQualityTargets())
        {
            m_quality = true;
            targetConfig.SampleCount = 4;
            targetConfig.DepthStencilFormat = TextureFormat.Depth24PlusStencil8;
        }

        if (m_renderer.Initialize(Device!, m_vertexShader, m_fragmentShader, SwapChain!.Format,
            Frames, m_distanceFieldFragmentShader, m_radialGradientFragmentShader,
            m_conicGradientFragmentShader, targetConfig, m_boxShadowFragmentShader).IsError)
        {
            return Result.Fail(ErrorCode.Internal);
        }

        if (!Device!.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        m_pool = pool;
        if (!Device.CreateFence(0).TryGetValue(out IFence? fence))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        m_fence = fence;

        m_scene = new SandboxScene();
        m_scene.Initialize();

        m_vg = new VGContext(m_scene.FontService);

        // The renderer was given the radial and conic shaders above, so the gradients can take
        // their exact per pixel falloff rather than the affine ramp approximation.
        m_vg.SetPerPixelGradients(true);
        m_vg.SetStencilFills(m_renderer.StencilFillsSupported);
        return Result.Ok;
    }

    protected override void OnRender()
    {
        if (m_fenceValue > 0)
        {
            _ = m_fence!.Wait(m_fenceValue, ulong.MaxValue);
        }

        // A failed recreate leaves no four sample target, and the pipelines cannot draw a single
        // sampled pass.
        if (m_quality && !m_multisampleColorView.IsValid)
        {
            return;
        }

        if (SwapChain!.AcquireNextImage().IsError)
        {
            return;
        }

        m_vg!.Clear();
        m_scene!.Draw(m_vg, Width, Height, TotalTime);

        m_renderer.BeginFrame(m_frameIndex);
        VGRenderSlice slice = m_renderer.Prepare(m_vg.GetBatch(), m_frameIndex, Width, Height);

        m_pool!.Reset();
        if (!m_pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
        {
            return;
        }

        encoder!.TransitionTexture(SwapChain.CurrentTexture, ResourceState.Undefined,
            ResourceState.RenderTarget);

        // The offscreen attachments need the same explicit transitions the swap chain gets: the
        // backend does not transition a pass's attachments on its own. From Undefined every
        // frame, because both are fully cleared and the old contents are discardable.
        if (m_multisampleColor.IsValid)
        {
            encoder.TransitionTexture(m_multisampleColor, ResourceState.Undefined,
                ResourceState.RenderTarget);
            encoder.TransitionTexture(m_depthStencil, ResourceState.Undefined,
                ResourceState.DepthStencilWrite);
        }

        ColorAttachment colorAttachment = new ColorAttachment
        {
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = new ClearColor(0.19f, 0.19f, 0.21f, 1.0f),
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        if (m_multisampleColorView.IsValid)
        {
            colorAttachment.View = m_multisampleColorView;
            colorAttachment.ResolveTarget = SwapChain.CurrentTextureView;

            // Resolved as the pass ends, so the multisampled texels themselves can go.
            colorAttachment.StoreOp = StoreOp.DontCare;

            passDesc.DepthStencilAttachment = new DepthStencilAttachment
            {
                View = m_depthStencilView,
                DepthLoadOp = LoadOp.Clear,
                DepthStoreOp = StoreOp.DontCare,

                // Stencil then cover starts from zero.
                StencilLoadOp = LoadOp.Clear,
                StencilStoreOp = StoreOp.DontCare,
                StencilClearValue = 0,
            };
        }
        else
        {
            colorAttachment.View = SwapChain.CurrentTextureView;
        }

        passDesc.ColorAttachments.Add(colorAttachment);

        IRenderPassEncoder pass = encoder.BeginRenderPass(passDesc);
        m_renderer.Render(pass, Width, Height, m_frameIndex, slice);
        pass.End();

        encoder.TransitionTexture(SwapChain.CurrentTexture, ResourceState.RenderTarget,
            ResourceState.Present);

        ICommandBuffer? commandBuffer = encoder.Finish();
        m_fenceValue++;
        ICommandBuffer[] buffers = [commandBuffer!];
        GraphicsQueue!.SubmitFrame(buffers, SwapChain, m_fence!, m_fenceValue);
        _ = SwapChain.Present(GraphicsQueue);
        m_pool.DestroyEncoder(ref encoder);

        m_frameIndex = (m_frameIndex + 1) % Frames;
    }

    protected override void OnResize(uint width, uint height)
    {
        // The framework has already idled the device and resized the swap chain. The offscreen
        // targets must follow, or the resolve out of an old sized target leaves the grown region
        // black. The pipelines themselves are size agnostic.
        if (!m_quality)
        {
            return;
        }

        DestroyQualityTargets();
        if (!CreateQualityTargets())
        {
            Console.Error.WriteLine(
                "VGSandbox: the quality targets could not be recreated, so frames are skipped");
        }
    }

    protected override void OnShutdown()
    {
        Device?.WaitIdle();

        m_renderer.Dispose();
        DestroyQualityTargets();

        // The context borrows the scene's font service, so it goes first.
        m_vg = null;
        m_scene?.Dispose();
        m_scene = null;

        if (m_fence != null)
        {
            Device!.DestroyFence(ref m_fence);
        }

        if (m_pool != null)
        {
            Device!.DestroyCommandPool(ref m_pool);
        }

        // The shader modules are BORROWED from the host's shader system, which frees them. Null
        // when initialization failed before the host was built, which is a shutdown that still
        // has to run.
        m_shaderHost?.Shutdown();
    }

    /// The multisampled colour target and the stencil, at the window's size.
    private bool CreateQualityTargets()
    {
        TextureDesc colorDesc = TextureDesc.RenderTarget(SwapChain!.Format, Width, Height, 4,
            "VG MSAA color");

        TextureDesc depthDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.Depth24PlusStencil8,
            Width = Width,
            Height = Height,
            Depth = 1,
            Usage = TextureUsage.DepthStencil,
            SampleCount = 4,
            Label = "VG stencil",
        };

        if (Device!.CreateTexture(colorDesc).TryGetValue(out TextureHandle color)
            && Device.CreateTexture(depthDesc).TryGetValue(out TextureHandle depth))
        {
            m_multisampleColor = color;
            m_depthStencil = depth;

            if (Device.CreateTextureView(m_multisampleColor, new TextureViewDesc())
                    .TryGetValue(out TextureViewHandle colorView)
                && Device.CreateTextureView(m_depthStencil, new TextureViewDesc())
                    .TryGetValue(out TextureViewHandle depthView))
            {
                m_multisampleColorView = colorView;
                m_depthStencilView = depthView;
                return true;
            }
        }

        DestroyQualityTargets();
        return false;
    }

    private void DestroyQualityTargets()
    {
        if (m_multisampleColorView.IsValid)
        {
            Device!.DestroyTextureView(ref m_multisampleColorView);
        }

        if (m_multisampleColor.IsValid)
        {
            Device!.DestroyTexture(ref m_multisampleColor);
        }

        if (m_depthStencilView.IsValid)
        {
            Device!.DestroyTextureView(ref m_depthStencilView);
        }

        if (m_depthStencil.IsValid)
        {
            Device!.DestroyTexture(ref m_depthStencil);
        }

        m_multisampleColorView = TextureViewHandle.Invalid;
        m_multisampleColor = TextureHandle.Invalid;
        m_depthStencilView = TextureViewHandle.Invalid;
        m_depthStencil = TextureHandle.Invalid;
    }
}
