using Diligent.Core;
using Diligent.RHI;

namespace Diligent.Graphics;

/// One window's hand off for one frame.
///
/// The HOST owns acquire, fence synchronisation, submit, present and the back buffer's state
/// transitions; a consumer records content into Encoder and nothing else. That split is what lets
/// a UI, a sample and a renderer share one presentation path.
public struct FrameContext
{
    /// False means SKIP this window this frame: it is minimised, zero sized, the device is lost,
    /// or the acquire failed. Everything else here is meaningless when it is.
    public bool Valid;

    public RenderWindow? Window;

    /// The device's ring index, 0 to FramesInFlight - 1. A consumer keys its own per frame
    /// resources on this.
    public uint FrameIndex;

    /// The BACK BUFFER's size, not the live window's.
    ///
    /// The two differ for a frame after a resize the host has not synced yet, and every viewport
    /// and scissor downstream has to agree with the attachment actually being rendered into: a
    /// viewport outside it is rejected, and on WebGPU that drops the whole command buffer rather
    /// than the one call.
    public uint Width;

    public uint Height;

    /// How the backbuffer's content is turned from the window's picture, clockwise (the window's
    /// RenderWindowDesc.PreRotate on a display that presents turned; else None), and the window's
    /// own size: the backbuffer's with its sides swapped on a quarter turn. The window's picture
    /// lands in the backbuffer at ContentFit.TurnPoint(point, PreRotation, window).
    public ContentRotation PreRotation;

    public uint WindowWidth;
    public uint WindowHeight;

    /// The primary encoder, created by the host and already open.
    public ICommandEncoder? Encoder;

    /// This frame's pool, for a consumer that wants a second encoder.
    public ICommandPool? Pool;

    /// The fence this frame signals, with FenceValue, once the GPU has run it: what a consumer
    /// reading back something it recorded waits on, rather than on the whole GPU.
    public IFence? Fence;

    public ulong FenceValue;

    public TextureHandle Backbuffer;
    public TextureViewHandle BackbufferView;

    /// The backbuffer viewed in its sRGB or UNORM twin (the window's swap chain asks for it);
    /// invalid where the device or surface could not. VG's Encoded blend space draws through it.
    public TextureViewHandle BackbufferAlternateView;

    private IRenderPassEncoder? m_pass;

    /// An invalid frame, which is what a skipped window hands back.
    ///
    /// The Beef's `.()` ran field initialisers that set Valid false and the handles invalid. In C#
    /// `default` is that same state, because every one of those initialisers wrote a zero, so this
    /// is named rather than relied on: a reader should not have to check that Invalid is zero.
    public static FrameContext Skipped() => new FrameContext
    {
        Valid = false,
        Backbuffer = TextureHandle.Invalid,
        BackbufferView = TextureViewHandle.Invalid,
        BackbufferAlternateView = TextureViewHandle.Invalid,
        PreRotation = ContentRotation.None,
    };

    /// Opens a pass that clears and targets the back buffer.
    ///
    /// The common 2D and UI case. The Undefined to RenderTarget transition already happened in
    /// BeginFrame, so this is only the pass. A render graph driven renderer ignores it and records
    /// on Encoder directly.
    public IRenderPassEncoder? BeginBackbufferPass(ClearColor clear) =>
        BeginBackbufferPass(clear, BackbufferView);

    /// The same through a chosen view of the backbuffer (BackbufferAlternateView).
    public IRenderPassEncoder? BeginBackbufferPass(ClearColor clear, TextureViewHandle view)
    {
        if (Encoder == null)
        {
            m_pass = null;
            return null;
        }

        ColorAttachment colorAttachment = new ColorAttachment
        {
            View = view,
            LoadOp = LoadOp.Clear,
            StoreOp = StoreOp.Store,
            ClearValue = clear,
        };

        RenderPassDesc passDesc = new RenderPassDesc();
        passDesc.ColorAttachments.Add(colorAttachment);

        m_pass = Encoder.BeginRenderPass(passDesc);
        return m_pass;
    }

    public void EndBackbufferPass()
    {
        if (m_pass != null)
        {
            m_pass.End();
            m_pass = null;
        }
    }

    /// Clears the back buffer and nothing else, for an app that wants a visible window without
    /// touching an RHI type.
    public void Clear(float r, float g, float b, float a = 1.0f)
    {
        _ = BeginBackbufferPass(new ClearColor(r, g, b, a));
        EndBackbufferPass();
    }
}
