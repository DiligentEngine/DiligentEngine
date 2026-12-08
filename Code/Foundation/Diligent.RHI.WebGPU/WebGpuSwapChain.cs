using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The swapchain, over a CONFIGURED WGPUSurface.
///
/// WebGPU has no swapchain object: the surface is configured with a format, a size and a
/// present mode, and each frame BORROWS the current texture. AcquireNextImage wraps the
/// borrowed WGPUTexture (the surface owns it) and creates its view; Present hands it to the
/// compositor and drops the borrow. There is no image index in the API, so a frame counter
/// modulo the buffer count satisfies the RHI's shape.
public sealed unsafe class WebGpuSwapChain : ISwapChain
{
    private WGPUAdapter* m_adapter;
    private WGPUDevice* m_device;

    /// Deferred surface texture release on web; see Present.
    private WebGpuQueue? m_queue;
    private WebGpuSurface? m_surface;

    private TextureFormat m_format = TextureFormat.BGRA8UnormSrgb;

    /// SwapChainDesc's AlternateViewFormat.
    private TextureFormat m_requestedAlternate = TextureFormat.Undefined;
    private PresentMode m_presentMode = PresentMode.Fifo;
    private uint m_width;
    private uint m_height;
    private uint m_bufferCount = 2;
    private uint m_frameIndex;
    private bool m_configured;
    private bool m_haveImage;

    private WebGpuTexture? m_currentTexture;
    private WebGpuTextureView? m_currentView;

    /// In AlternateViewFormat, when it is honoured.
    private WebGpuTextureView? m_currentAlternateView;
    private WGPUTexture* m_ownedHandle;

    /// The current image's handles: in the device's tables while the chain holds it, taken
    /// back out (not retired) as it lets it go, since it is the chain's own.
    private TextureHandle m_currentTextureHandle;
    private TextureViewHandle m_currentViewHandle;
    private TextureViewHandle m_currentAlternateViewHandle;

    /// The device's tables, BORROWED; set before Initialize.
    public WebGpuTables? Tables;

    public TextureFormat Format => m_format;

    public uint Width => m_width;

    public uint Height => m_height;

    public uint BufferCount => m_bufferCount;

    public uint CurrentImageIndex => m_frameIndex % m_bufferCount;

    public TextureHandle CurrentTexture =>
        m_haveImage ? m_currentTextureHandle : TextureHandle.Invalid;

    public TextureViewHandle CurrentTextureView =>
        m_haveImage ? m_currentViewHandle : TextureViewHandle.Invalid;

    /// A canvas is presented as it stands; the browser turns the page, not its pixels.
    public ContentRotation PreRotation => ContentRotation.None;

    /// On the web the canvas is configured in its UNORM base format with the sRGB format as a
    /// view (Configure), so a UNORM view of it is always allowed: an asked-for twin is
    /// honoured. Desktop wgpu-native would need surface view formats, which webgpu.h gives no
    /// way to ask about ahead of configuring, so it says Undefined and the host draws through
    /// CurrentTextureView alone.
    public TextureFormat AlternateViewFormat
    {
        get
        {
            if (!OperatingSystem.IsBrowser())
            {
                return TextureFormat.Undefined;
            }

            return ((m_requestedAlternate != TextureFormat.Undefined)
                && (m_requestedAlternate == TextureFormats.SrgbTwin(m_format)))
                ? m_requestedAlternate
                : TextureFormat.Undefined;
        }
    }

    public TextureViewHandle CurrentAlternateTextureView =>
        m_haveImage ? m_currentAlternateViewHandle : TextureViewHandle.Invalid;

    public Result Initialize(WGPUAdapter* adapter, WGPUDevice* device, WebGpuQueue queue,
        WebGpuSurface surface, SwapChainDesc desc)
    {
        m_adapter = adapter;
        m_device = device;
        m_queue = queue;
        m_surface = surface;
        m_format = desc.Format;
        m_requestedAlternate = desc.AlternateViewFormat;
        m_presentMode = desc.PresentMode;
        m_bufferCount = desc.BufferCount;
        return Configure(desc.Width, desc.Height);
    }

    public Result AcquireNextImage()
    {
        DropCurrent();

        WGPUSurfaceTexture surfaceTexture = new WGPUSurfaceTexture();
        WgpuNative.wgpuSurfaceGetCurrentTexture(m_surface!.Handle, &surfaceTexture);
        if ((surfaceTexture.status
                != WGPUSurfaceGetCurrentTextureStatus.WGPUSurfaceGetCurrentTextureStatus_SuccessOptimal)
            && (surfaceTexture.status
                != WGPUSurfaceGetCurrentTextureStatus.WGPUSurfaceGetCurrentTextureStatus_SuccessSuboptimal))
        {
            if (surfaceTexture.texture != null)
            {
                WgpuNative.wgpuTextureRelease(surfaceTexture.texture);
            }

            // Outdated or lost: configured again by the host, at the same size if that is
            // unchanged (only a size change reconfigured, so the window stayed blank).
            if ((surfaceTexture.status
                    == WGPUSurfaceGetCurrentTextureStatus.WGPUSurfaceGetCurrentTextureStatus_Outdated)
                || (surfaceTexture.status
                    == WGPUSurfaceGetCurrentTextureStatus.WGPUSurfaceGetCurrentTextureStatus_Lost))
            {
                return Result.Fail(ErrorCode.OutOfDate);
            }

            return Result.Fail(ErrorCode.Unknown);
        }

        // Size the frame from the TEXTURE WE GOT, not the size we configured: on the browser
        // the canvas can resize between configure and acquire, and Chrome hands back the
        // canvas's CURRENT backing texture; rendering with the configured size then fails
        // validation ("Scissor rect ... not contained in the render area") and the whole frame
        // drops. Width and Height feed the frame context AFTER acquire, so every downstream
        // viewport and scissor agrees with the real attachment.
        uint acquiredWidth = WgpuNative.wgpuTextureGetWidth(surfaceTexture.texture);
        uint acquiredHeight = WgpuNative.wgpuTextureGetHeight(surfaceTexture.texture);
        if ((acquiredWidth != 0) && (acquiredHeight != 0)
            && ((acquiredWidth != m_width) || (acquiredHeight != m_height)))
        {
            m_width = acquiredWidth;
            m_height = acquiredHeight;
        }

        TextureDesc textureDesc = new TextureDesc
        {
            Format = m_format,
            Width = m_width,
            Height = m_height,
            Usage = TextureUsage.RenderTarget,
            AlternateViewFormat = AlternateViewFormat,
        };

        m_currentTexture = new WebGpuTexture();
        m_currentTexture.WrapExternal(surfaceTexture.texture, textureDesc);
        m_currentTextureHandle = Tables!.Textures.Add(m_currentTexture, "swap chain image");

        // Released at the next AcquireNextImage, or at Cleanup.
        m_ownedHandle = surfaceTexture.texture;

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = m_format,
        };

        m_currentView = new WebGpuTextureView();
        if (m_currentView.Initialize(surfaceTexture.texture, m_currentTextureHandle,
            textureDesc, viewDesc).IsError)
        {
            // DropCurrent releases whatever exists, so the borrow goes back even though the
            // image never became current.
            ForgetHandles();
            m_currentView.Destroy();
            m_currentView = null;
            m_currentTexture.Destroy();
            m_currentTexture = null;
            DropCurrent();
            return Result.Fail(ErrorCode.Unknown);
        }

        if (AlternateViewFormat != TextureFormat.Undefined)
        {
            TextureViewDesc alternateDesc = new TextureViewDesc
            {
                Format = AlternateViewFormat,
            };

            m_currentAlternateView = new WebGpuTextureView();
            if (m_currentAlternateView.Initialize(surfaceTexture.texture,
                m_currentTextureHandle, textureDesc, alternateDesc).IsError)
            {
                ForgetHandles();
                m_currentAlternateView.Destroy();
                m_currentAlternateView = null;
                m_currentView.Destroy();
                m_currentView = null;
                m_currentTexture.Destroy();
                m_currentTexture = null;
                DropCurrent();
                return Result.Fail(ErrorCode.Unknown);
            }
        }

        m_currentViewHandle = Tables.Views.Add(m_currentView, "swap chain image/view");
        if (m_currentAlternateView != null)
        {
            m_currentAlternateViewHandle = Tables.Views.Add(m_currentAlternateView,
                "swap chain image/alternate view");
        }

        m_haveImage = true;

        // From here until Present the canvas texture is LIVE, and a yield to the browser would
        // expire it under the frame. See WebGpuApi.YieldToEventLoop.
        WebGpuApi.NoteFrameOpen();
        m_frameIndex++;
        return Result.Ok;
    }

    public Result Present(IQueue queue)
    {
        if (!m_haveImage)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        // The frame is closing, so a yield past this point is no longer mid frame.
        WebGpuApi.NoteFrameClosed();

        if (OperatingSystem.IsBrowser())
        {
            // The browser presents the canvas automatically once the requestAnimationFrame
            // callback, the web runner's frame, returns; emdawnwebgpu ABORTS on an explicit
            // wgpuSurfacePresent.
            //
            // Do NOT release the borrowed surface texture here, or on any fixed frame
            // boundary. On web wgpuQueueSubmit validates and executes ASYNCHRONOUSLY (the
            // browser drains the queue after the rAF returns) so releasing our only reference
            // before this frame's submit has been consumed destroys the texture out from under
            // it: "Destroyed texture used in a submit", and Dawn drops the whole command
            // buffer. That is the startup race that silently killed the one shot IBL env bake,
            // and every resize's reconfigure. Hand the borrow to the queue, which releases it
            // from a work done callback, provably after the submit has been consumed whatever
            // the drain latency.
            if ((m_queue != null) && (m_ownedHandle != null))
            {
                m_queue.ReleaseTextureWhenConsumed(m_ownedHandle);

                // The callback owns it now.
                m_ownedHandle = null;
            }

            // The image STAYS current: the wrapper and its view are torn down by the next
            // acquire's DropCurrent, which by then has no handle left to release.
            return Result.Ok;
        }

        WGPUStatus status = WgpuNative.wgpuSurfacePresent(m_surface!.Handle);
        DropCurrent();
        return (status == WGPUStatus.WGPUStatus_Success)
            ? Result.Ok
            : Result.Fail(ErrorCode.Unknown);
    }

    public Result Resize(uint width, uint height)
    {
        DropCurrent();
        return Configure(width, height);
    }

    public void Cleanup()
    {
        DropCurrent();

        if (m_configured)
        {
            WgpuNative.wgpuSurfaceUnconfigure(m_surface!.Handle);
            m_configured = false;
        }
    }

    /// The non sRGB companion of an sRGB colour format, identity otherwise. A WebGPU canvas
    /// context only accepts a non sRGB config format, so an sRGB swapchain is configured with
    /// this base format plus the sRGB format as a view format.
    private static TextureFormat BaseColorFormat(TextureFormat format) => format switch
    {
        TextureFormat.BGRA8UnormSrgb => TextureFormat.BGRA8Unorm,
        TextureFormat.RGBA8UnormSrgb => TextureFormat.RGBA8Unorm,
        _ => format,
    };

    /// The sRGB companion of a non sRGB 8 bit colour format, identity otherwise. The inverse
    /// of BaseColorFormat, for adopting the browser's preferred canvas format as an sRGB
    /// backbuffer.
    private static TextureFormat SrgbColorFormat(TextureFormat format) => format switch
    {
        TextureFormat.BGRA8Unorm => TextureFormat.BGRA8UnormSrgb,
        TextureFormat.RGBA8Unorm => TextureFormat.RGBA8UnormSrgb,
        _ => format,
    };

    /// The browser's preferred canvas base format, which is formats[0] of the surface caps.
    /// Configuring the canvas with anything else forces an extra copy at present. Falls back
    /// to the engine default when the caps are unavailable, or are not an 8 bit unorm format
    /// this understands.
    private TextureFormat PreferredBaseFormat(TextureFormat fallback)
    {
        WGPUSurfaceCapabilities caps = new WGPUSurfaceCapabilities();
        if (WgpuNative.wgpuSurfaceGetCapabilities(m_surface!.Handle, m_adapter, &caps)
            != WGPUStatus.WGPUStatus_Success)
        {
            return fallback;
        }

        if (caps.formatCount == 0)
        {
            // A successful query still allocated the caps members; free before bailing.
            WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(caps);
            return fallback;
        }

        WGPUTextureFormat preferred = caps.formats[0];
        WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(caps);

        return preferred switch
        {
            WGPUTextureFormat.WGPUTextureFormat_RGBA8Unorm => TextureFormat.RGBA8Unorm,
            WGPUTextureFormat.WGPUTextureFormat_BGRA8Unorm => TextureFormat.BGRA8Unorm,
            _ => fallback,
        };
    }

    /// The requested format when the surface offers it, else the closest thing it does.
    ///
    /// Preference order is the requested format, then its sRGB sibling in the other channel
    /// order, then the surface's own first choice. The sibling is tried before falling back
    /// because sRGB-ness is what a renderer's output actually depends on; channel order is the
    /// pipeline's business and it reads that back off Format.
    private static TextureFormat NegotiatedFormat(WGPUSurfaceCapabilities caps,
        TextureFormat requested)
    {
        WGPUTextureFormat wanted = WebGpuConversions.ToWgpuTextureFormat(requested);
        for (nuint i = 0; i < caps.formatCount; i++)
        {
            if (caps.formats[i] == wanted)
            {
                return Report(requested, requested);
            }
        }

        TextureFormat sibling = SwappedChannelOrder(requested);
        if (sibling != requested)
        {
            WGPUTextureFormat wantedSibling = WebGpuConversions.ToWgpuTextureFormat(sibling);
            for (nuint i = 0; i < caps.formatCount; i++)
            {
                if (caps.formats[i] == wantedSibling)
                {
                    return Report(requested, sibling);
                }
            }
        }

        TextureFormat first = FromWgpuColorFormat(caps.formats[0]);
        return Report(requested, (first != TextureFormat.Undefined) ? first : requested);
    }

    /// Says what the surface settled on, the way the Vulkan swapchain does, so a colour that
    /// comes out wrong can be traced to the format rather than to the shader.
    ///
    /// ALWAYS, including when the request was met: the same binary on this machine gets RGBA
    /// from a Wayland surface and only BGRA from an X11 one, and a line that appears solely on
    /// the fallback path makes that difference invisible in the logs of the run that is
    /// behaving.
    private static TextureFormat Report(TextureFormat requested, TextureFormat negotiated)
    {
        Console.WriteLine(
            $"[RHI] swapchain surface format: requested {requested}, negotiated {negotiated}");

        if (!TextureFormats.IsSrgb(negotiated))
        {
            Console.WriteLine(
                $"[RHI] swapchain negotiated a NON-sRGB format ({negotiated}); the surface offered no sRGB target, and output may look washed out where the final pass assumes encode-on-write");
        }

        return negotiated;
    }

    /// The same format in the other channel order, identity where there is no pair.
    private static TextureFormat SwappedChannelOrder(TextureFormat format) => format switch
    {
        TextureFormat.RGBA8Unorm => TextureFormat.BGRA8Unorm,
        TextureFormat.RGBA8UnormSrgb => TextureFormat.BGRA8UnormSrgb,
        TextureFormat.BGRA8Unorm => TextureFormat.RGBA8Unorm,
        TextureFormat.BGRA8UnormSrgb => TextureFormat.RGBA8UnormSrgb,
        _ => format,
    };

    /// The RHI name for a wgpu colour format, for reading a surface's own choice back.
    /// Undefined for anything outside the four a surface actually presents.
    private static TextureFormat FromWgpuColorFormat(WGPUTextureFormat format) => format switch
    {
        WGPUTextureFormat.WGPUTextureFormat_RGBA8Unorm => TextureFormat.RGBA8Unorm,
        WGPUTextureFormat.WGPUTextureFormat_RGBA8UnormSrgb => TextureFormat.RGBA8UnormSrgb,
        WGPUTextureFormat.WGPUTextureFormat_BGRA8Unorm => TextureFormat.BGRA8Unorm,
        WGPUTextureFormat.WGPUTextureFormat_BGRA8UnormSrgb => TextureFormat.BGRA8UnormSrgb,
        _ => TextureFormat.Undefined,
    };

    private Result Configure(uint width, uint height)
    {
        m_width = width;
        m_height = height;

        if ((width == 0) || (height == 0))
        {
            // A zero size surface is illegal (WebGPU errors "size is zero") and a canvas hits
            // this transiently across a fullscreen or minimize transition. Skip configuring:
            // the last valid configuration stays, AcquireNextImage fails, the host skips the
            // frame, and the resize pump reconfigures once a real size arrives.
            return Result.Ok;
        }

        WGPUSurfaceConfiguration config = new WGPUSurfaceConfiguration
        {
            device = m_device,

            // The pipeline's final hop COPIES the tonemapped output into the backbuffer, so
            // the surface needs CopyDst alongside RenderAttachment, which wgpu surfaces
            // universally support.
            usage = WGPUTextureUsage.WGPUTextureUsage_RenderAttachment
                | WGPUTextureUsage.WGPUTextureUsage_CopyDst,
        };

        // CopySrc when the surface offers it: what a screenshot reads the presented
        // backbuffer through. The spec does not guarantee it, so it is asked for, not assumed.
        if (SupportsUsage(WGPUTextureUsage.WGPUTextureUsage_CopySrc))
        {
            config.usage |= WGPUTextureUsage.WGPUTextureUsage_CopySrc;
        }

        config.width = width;
        config.height = height;
        config.presentMode =
            SupportedPresentMode(WebGpuConversions.ToWgpuPresentMode(m_presentMode));

        WGPUTextureFormat viewFormat = default;

        if (OperatingSystem.IsBrowser())
        {
            // A WebGPU canvas context does not accept an sRGB config format, so configure with
            // the base format and expose the sRGB format as a view format. AcquireNextImage
            // then creates the per frame view in m_format, the sRGB format, so the engine's
            // default sRGB swapchain renders correctly with no app side change. Desktop
            // wgpu-native accepts sRGB config formats directly and is left exactly as it was.
            //
            // ADOPT THE BROWSER'S PREFERRED base format: rgba8unorm against bgra8unorm varies
            // by device. Configuring the canvas with a non preferred format forces the browser
            // to copy the whole frame at every present ("configured with a different format
            // than preferred"). Take the preferred base and retarget the engine to its sRGB
            // companion, so the renderer still produces an sRGB backbuffer, just in the format
            // the compositor wants.
            TextureFormat baseFormat = PreferredBaseFormat(BaseColorFormat(m_format));
            m_format = SrgbColorFormat(baseFormat);
            config.format = WebGpuConversions.ToWgpuTextureFormat(baseFormat);
            viewFormat = WebGpuConversions.ToWgpuTextureFormat(m_format);
            if (baseFormat != m_format)
            {
                config.viewFormatCount = 1;
                config.viewFormats = &viewFormat;
            }
        }
        else
        {
            // Refuse CLEANLY when this adapter cannot present to the surface: wgpu-native
            // PANICS inside configure otherwise ("Surface does not support the adapter's queue
            // family", seen on Windows hybrid and multi adapter machines). Zero supported
            // formats means no present support for this surface and adapter pair; the backend
            // logs the adapter list at startup and ENV_WEBGPU_ADAPTER overrides the pick.
            //
            // The same query answers the FORMAT question, so both come off one call.
            WGPUSurfaceCapabilities caps = new WGPUSurfaceCapabilities();
            if (WgpuNative.wgpuSurfaceGetCapabilities(m_surface!.Handle, m_adapter, &caps)
                == WGPUStatus.WGPUStatus_Success)
            {
                if (caps.formatCount == 0)
                {
                    WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(caps);
                    GlobalLogger.Log(LogLevel.Error,
                        $"[webgpu] this adapter cannot present to the window surface, set ENV_WEBGPU_ADAPTER=<index> (adapter list logged at startup)");
                    return Result.Fail(ErrorCode.Unknown);
                }

                // A requested format the surface does not offer is a PANIC inside configure,
                // not an error return, so it has to be caught here. Passing the requested
                // format straight through holds on Windows, where a surface offers both
                // channel orders; an X11 surface through wgpu's Vulkan backend offers only the
                // BGRA pair, and the engine's RGBA8UnormSrgb default kills it.
                //
                // So negotiate, the way the web branch above already does for the canvas: take
                // what the surface offers and retarget the engine to it. Callers read Format
                // off the swapchain for their colour targets, so a sample follows.
                m_format = NegotiatedFormat(caps, m_format);
                WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(caps);
            }

            config.format = WebGpuConversions.ToWgpuTextureFormat(m_format);
        }

        WgpuNative.wgpuSurfaceConfigure(m_surface!.Handle, &config);
        m_configured = true;
        m_width = width;
        m_height = height;
        return Result.Ok;
    }

    /// Whether the surface's capabilities include `usage`, false when the query fails.
    private bool SupportsUsage(WGPUTextureUsage usage)
    {
        WGPUSurfaceCapabilities capabilities = new WGPUSurfaceCapabilities();
        if (WgpuNative.wgpuSurfaceGetCapabilities(m_surface!.Handle, m_adapter, &capabilities)
            != WGPUStatus.WGPUStatus_Success)
        {
            return false;
        }

        bool supported = (capabilities.usages & usage) != 0;
        WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(capabilities);
        return supported;
    }

    /// The requested mode when the surface offers it, else the closest match: Immediate and
    /// Mailbox degrade toward each other, everything else to Fifo, the only mode WebGPU
    /// guarantees.
    private WGPUPresentMode SupportedPresentMode(WGPUPresentMode requested)
    {
        WGPUSurfaceCapabilities capabilities = new WGPUSurfaceCapabilities();
        if (WgpuNative.wgpuSurfaceGetCapabilities(m_surface!.Handle, m_adapter, &capabilities)
            != WGPUStatus.WGPUStatus_Success)
        {
            return WGPUPresentMode.WGPUPresentMode_Fifo;
        }

        WGPUPresentMode chosen = WGPUPresentMode.WGPUPresentMode_Fifo;
        if (Offers(capabilities, requested))
        {
            chosen = requested;
        }
        else if (((requested == WGPUPresentMode.WGPUPresentMode_Immediate)
                || (requested == WGPUPresentMode.WGPUPresentMode_Mailbox))
            && Offers(capabilities, WGPUPresentMode.WGPUPresentMode_Mailbox))
        {
            chosen = WGPUPresentMode.WGPUPresentMode_Mailbox;
        }

        WgpuNative.wgpuSurfaceCapabilitiesFreeMembers(capabilities);
        return chosen;
    }

    private static bool Offers(WGPUSurfaceCapabilities capabilities, WGPUPresentMode mode)
    {
        for (nuint i = 0; i < capabilities.presentModeCount; i++)
        {
            if (capabilities.presentModes[i] == mode)
            {
                return true;
            }
        }

        return false;
    }

    /// Takes the current image's handles back out of the device's tables: stale at once, the
    /// objects the chain's to free.
    private void ForgetHandles()
    {
        if (Tables == null)
        {
            return;
        }

        Tables.Views.Remove(ref m_currentAlternateViewHandle);
        Tables.Views.Remove(ref m_currentViewHandle);
        Tables.Textures.Remove(ref m_currentTextureHandle);
    }

    /// Releases WHATEVER exists, rather than returning early when no image is current.
    ///
    /// The flag is only set once the per frame view has built, so an early exit keyed on it
    /// strands the borrowed surface texture down any path that fails before then.
    private void DropCurrent()
    {
        ForgetHandles();
        if (m_haveImage)
        {
            m_currentView?.Destroy();
            m_currentView = null;
            m_currentAlternateView?.Destroy();
            m_currentAlternateView = null;
            m_currentTexture?.Destroy();
            m_currentTexture = null;
        }

        if (m_ownedHandle != null)
        {
            WgpuNative.wgpuTextureRelease(m_ownedHandle);
            m_ownedHandle = null;
        }

        m_haveImage = false;
    }
}
