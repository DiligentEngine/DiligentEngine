using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A swap chain that cycles an index over back buffers that do not exist.
///
/// Cycling matters: a caller that keys per frame resources on CurrentImageIndex is exercised
/// properly headlessly, and one that assumed the index never moved would be caught here rather
/// than on a real device.
public sealed class NullSwapChain : ISwapChain
{
    private readonly NullTexture m_texture = new NullTexture();
    private readonly NullTextureView m_view = new NullTextureView();
    private readonly NullTextureView m_alternateView = new NullTextureView();

    /// Its images in its device's tables while it holds them, taken back out as it goes: they are
    /// its own, not the tables'.
    private NullDevice? m_device;
    private TextureHandle m_textureHandle;
    private TextureViewHandle m_viewHandle;
    private TextureViewHandle m_alternateViewHandle;

    private TextureFormat m_format = TextureFormat.BGRA8UnormSrgb;
    private TextureFormat m_alternate = TextureFormat.Undefined;
    private uint m_width;
    private uint m_height;
    private uint m_bufferCount = 2;
    private uint m_imageIndex;

    /// As it was asked for, for a test to read.
    private PresentMode m_presentMode = PresentMode.Fifo;

    /// The device's display turn, when asked to pre-rotate.
    private ContentRotation m_rotation = ContentRotation.None;

    /// Faults for tests, each taken once: what the next acquire, present or resize answers.
    public Result NextAcquire = Result.Ok;
    public Result NextPresent = Result.Ok;
    public bool NextResizeFails;

    /// Resize calls, failed ones included.
    public uint Resizes;

    public TextureFormat Format => m_format;

    /// The present mode it was made in.
    public PresentMode PresentMode => m_presentMode;

    public uint Width => m_width;

    public uint Height => m_height;

    public uint BufferCount => m_bufferCount;

    public uint CurrentImageIndex => m_imageIndex;

    public TextureHandle CurrentTexture => m_textureHandle;

    public TextureViewHandle CurrentTextureView => m_viewHandle;

    public TextureFormat AlternateViewFormat => m_alternate;

    public ContentRotation PreRotation => m_rotation;

    public TextureViewHandle CurrentAlternateTextureView =>
        (m_alternate != TextureFormat.Undefined)
            ? m_alternateViewHandle
            : TextureViewHandle.Invalid;

    /// The queue the last Present was given.
    ///
    /// Recorded because a real backend CASTS this to its own queue type, so a layer that forwards
    /// a wrapper instead of the queue it wraps silently fails to present. Nothing here casts, so
    /// without this the Null backend cannot show that difference and a validation layer that
    /// forgot to unwrap would pass its tests.
    public IQueue? LastPresentQueue { get; private set; }

    /// `rotation` is the turn its images are drawn with: the device's display turn when the
    /// descriptor asked to pre-rotate, else none.
    public void Initialize(NullDevice device, SwapChainDesc desc,
        ContentRotation rotation = ContentRotation.None)
    {
        m_device = device;
        m_rotation = rotation;
        m_presentMode = desc.PresentMode;
        m_format = desc.Format;

        // Nothing to refuse: a twin request is honoured, as a capable device would.
        m_alternate = (desc.AlternateViewFormat == TextureFormats.SrgbTwin(desc.Format))
            ? desc.AlternateViewFormat
            : TextureFormat.Undefined;

        bool swaps = ContentFit.TurnSwapsSides(m_rotation);
        m_width = swaps ? desc.Height : desc.Width;
        m_height = swaps ? desc.Width : desc.Height;

        // At least one, so AcquireNextImage cannot divide by zero on a descriptor that asked for
        // none.
        m_bufferCount = (desc.BufferCount > 0) ? desc.BufferCount : 1;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = m_format,
            Width = m_width,
            Height = m_height,
            Usage = TextureUsage.RenderTarget,
            AlternateViewFormat = m_alternate,
        };

        m_texture.Initialize(textureDesc);
        m_textureHandle = device.Textures.Add(m_texture, "swap chain image");

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = m_format,
        };

        m_view.Initialize(m_textureHandle, viewDesc);
        m_viewHandle = device.Views.Add(m_view, "swap chain image/view");

        TextureViewDesc alternateDesc = viewDesc;
        alternateDesc.Format = m_alternate;
        m_alternateView.Initialize(m_textureHandle, alternateDesc);
        m_alternateViewHandle = device.Views.Add(m_alternateView,
            "swap chain image/alternate view");
    }

    /// Takes its images back out of the device's tables. What the Beef's destructor did; the
    /// device's DestroySwapChain reaches it instead, since a C# finalizer must not touch the
    /// tables it shares.
    public void Release()
    {
        if (m_device != null)
        {
            m_device.Textures.Remove(ref m_textureHandle);
            m_device.Views.Remove(ref m_viewHandle);
            m_device.Views.Remove(ref m_alternateViewHandle);
        }
    }

    public Result AcquireNextImage()
    {
        Result fault = NextAcquire;
        NextAcquire = Result.Ok;
        if (fault.IsError)
        {
            return fault;
        }

        m_imageIndex = (m_imageIndex + 1) % m_bufferCount;
        return Result.Ok;
    }

    public Result Present(IQueue queue)
    {
        LastPresentQueue = queue;
        Result fault = NextPresent;
        NextPresent = Result.Ok;
        return fault;
    }

    public Result Resize(uint width, uint height)
    {
        Resizes++;
        if (NextResizeFails)
        {
            NextResizeFails = false;
            return ErrorCode.Unknown;
        }

        bool swaps = ContentFit.TurnSwapsSides(m_rotation);
        m_width = swaps ? height : width;
        m_height = swaps ? width : height;
        return Result.Ok;
    }
}
