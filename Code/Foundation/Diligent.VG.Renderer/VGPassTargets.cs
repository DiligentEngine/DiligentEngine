using System;
using Diligent.RHI;

namespace Diligent.VG.Renderer;

/// The targets VG's quality pass draws into, which the host provides: a multisampled colour target
/// resolved into the backbuffer, for edge antialiasing, and a stencil attachment, for complex
/// fills and clip paths.
///
/// Every host drawing VG with those features needs the same pair at its window's size, so they
/// live here once. A renderer meant for this pass is initialised with ConfigFor's sample count and
/// stencil format.
public sealed class VGPassTargets : IDisposable
{
    /// Four samples: enough for edge antialiasing on fills and strokes without the bandwidth of
    /// more.
    public const uint DefaultSamples = 4;

    /// BORROWED.
    private IDevice? m_device;

    private TextureHandle m_color = TextureHandle.Invalid;
    private TextureViewHandle m_colorView = TextureViewHandle.Invalid;
    private TextureHandle m_stencil = TextureHandle.Invalid;
    private TextureViewHandle m_stencilView = TextureViewHandle.Invalid;
    private TextureFormat m_colorFormat = TextureFormat.Undefined;
    private TextureFormat m_stencilFormat = TextureFormat.Undefined;
    private uint m_samples = DefaultSamples;
    private uint m_width;
    private uint m_height;

    public uint Samples => m_samples;

    public TextureFormat StencilFormat => m_stencilFormat;

    /// Whether a stencil format was found (the renderer is to be configured for the pass).
    public bool IsValid => (m_device != null) && (m_stencilFormat != TextureFormat.Undefined);

    /// Picks the stencil format the device takes at that sample count. None leaves the targets
    /// off, and the host draws the plain pass. Call once, before the renderer is initialised.
    public void Configure(IDevice device, uint samples = DefaultSamples)
    {
        Destroy();
        m_device = device;
        m_samples = samples;
        m_stencilFormat = VGRenderer.PickStencilCapableFormat(device, samples);
    }

    /// The renderer's target config for this pass: the sample count and stencil format when the
    /// targets are configured, a plain pass's otherwise.
    public VGTargetConfig ConfigFor(VGBlendSpace blendSpace = VGBlendSpace.Linear)
    {
        VGTargetConfig config = new VGTargetConfig();
        if (IsValid)
        {
            config.SampleCount = m_samples;
            config.DepthStencilFormat = m_stencilFormat;
        }

        config.BlendSpace = blendSpace;
        return config;
    }

    /// (Re)creates both targets at a size, for a colour target of that format.
    ///
    /// ANY failure releases both: a stencil pipeline without its attachment would be an invalid
    /// pass rather than a slightly worse one, so the host falls back to the plain pass as a unit.
    public bool Create(TextureFormat colorFormat, uint width, uint height)
    {
        ReleaseTargets();

        if ((m_device == null) || (width == 0) || (height == 0)
            || (m_stencilFormat == TextureFormat.Undefined))
        {
            return false;
        }

        TextureDesc colorDesc = TextureDesc.RenderTarget(colorFormat, width, height);
        colorDesc.SampleCount = m_samples;
        colorDesc.Label = "VG MSAA color";

        TextureDesc stencilDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = m_stencilFormat,
            Width = width,
            Height = height,
            Depth = 1,
            Usage = TextureUsage.DepthStencil,
            SampleCount = m_samples,
            Label = "VG stencil",
        };

        if (m_device.CreateTexture(colorDesc).TryGetValue(out TextureHandle color))
        {
            m_color = color;
        }

        if (m_color.IsValid
            && m_device.CreateTexture(stencilDesc).TryGetValue(out TextureHandle stencil))
        {
            m_stencil = stencil;
        }

        if (m_stencil.IsValid
            && m_device.CreateTextureView(m_color, new TextureViewDesc())
                .TryGetValue(out TextureViewHandle colorView))
        {
            m_colorView = colorView;
        }

        if (m_colorView.IsValid
            && m_device.CreateTextureView(m_stencil, new TextureViewDesc())
                .TryGetValue(out TextureViewHandle stencilView))
        {
            m_stencilView = stencilView;
        }

        if (!m_stencilView.IsValid)
        {
            ReleaseTargets();
            return false;
        }

        m_colorFormat = colorFormat;
        m_width = width;
        m_height = height;
        return true;
    }

    /// Whether the targets exist at another size (a resize is due; the host waits for the GPU to
    /// finish with them first). A zero size, a minimised window, keeps them.
    public bool NeedsResize(uint width, uint height) =>
        m_colorView.IsValid && (width != 0) && (height != 0)
            && ((width != m_width) || (height != m_height));

    /// Recreates the targets when the size changed. Call outside an open frame, after the GPU is
    /// done with the old ones. False when the targets are off: a window whose first creation
    /// failed has a renderer configured for the plain pass, and stays on it.
    public bool Resize(uint width, uint height)
    {
        if (!m_colorView.IsValid)
        {
            return false;
        }

        if ((width == m_width) && (height == m_height))
        {
            return true;
        }

        return Create(m_colorFormat, width, height);
    }

    public void Destroy()
    {
        ReleaseTargets();
        m_stencilFormat = TextureFormat.Undefined;
    }

    public void Dispose() => Destroy();

    /// Whether the targets exist at this size, so this frame can take the quality pass. A resize
    /// recreates them outside any open frame, so a frame arriving mid-resize falls back rather
    /// than drawing into a stale target.
    public bool Matches(uint width, uint height) =>
        m_colorView.IsValid && (m_width == width) && (m_height == height);

    /// Transitions both targets for a fresh pass and describes it: the multisampled colour cleared
    /// and resolved into the resolve target, the stencil cleared to nought as stencil-then-cover
    /// expects.
    ///
    /// From Undefined every frame: both are fully cleared, so their old contents are discardable.
    public RenderPassDesc BeginPass(ICommandEncoder encoder, TextureViewHandle resolveTarget,
        ClearColor clear, string label = "VG (msaa+stencil)")
    {
        encoder.TransitionTexture(m_color, ResourceState.Undefined, ResourceState.RenderTarget);
        encoder.TransitionTexture(m_stencil, ResourceState.Undefined,
            ResourceState.DepthStencilWrite);

        ColorAttachment color = new ColorAttachment
        {
            View = m_colorView,
            ResolveTarget = resolveTarget,
            LoadOp = LoadOp.Clear,

            // Resolved, so the multisampled texels can be dropped.
            StoreOp = StoreOp.DontCare,
            ClearValue = clear,
        };

        DepthStencilAttachment depthStencil = new DepthStencilAttachment
        {
            View = m_stencilView,
            DepthLoadOp = LoadOp.Clear,
            DepthStoreOp = StoreOp.DontCare,
            StencilLoadOp = LoadOp.Clear,
            StencilStoreOp = StoreOp.DontCare,
            StencilClearValue = 0,
        };

        RenderPassDesc pass = new RenderPassDesc();
        pass.ColorAttachments.Add(color);
        pass.DepthStencilAttachment = depthStencil;
        pass.Label = label;
        return pass;
    }

    private void ReleaseTargets()
    {
        if (m_device != null)
        {
            if (m_colorView.IsValid)
            {
                m_device.DestroyTextureView(ref m_colorView);
            }

            if (m_color.IsValid)
            {
                m_device.DestroyTexture(ref m_color);
            }

            if (m_stencilView.IsValid)
            {
                m_device.DestroyTextureView(ref m_stencilView);
            }

            if (m_stencil.IsValid)
            {
                m_device.DestroyTexture(ref m_stencil);
            }
        }

        m_colorView = TextureViewHandle.Invalid;
        m_color = TextureHandle.Invalid;
        m_stencilView = TextureViewHandle.Invalid;
        m_stencil = TextureHandle.Invalid;
        m_width = 0;
        m_height = 0;
    }
}
