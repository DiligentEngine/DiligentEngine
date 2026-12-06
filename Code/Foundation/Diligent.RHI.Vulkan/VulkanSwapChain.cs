using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// The surface's back buffers and the semaphores that order drawing against presenting.
///
/// The chain does not submit anything itself. The submit that renders the acquired image,
/// Queue.SubmitFrame, names the chain: it waits on the image's acquire semaphore and signals
/// its present semaphore, and presenting waits on that. No other submit touches them.
public sealed unsafe class VulkanSwapChain : ISwapChain
{
    /// The device's tables, BORROWED; set before Initialize.
    public VulkanTables? Tables;

    private VkDevice m_device;
    private VkPhysicalDevice m_physicalDevice;
    private VkSurfaceKHR m_surface;
    private VkSwapchainKHR m_swapChain = VkSwapchainKHR.Null;
    private VulkanDevice? m_owner;

    private TextureFormat m_format = TextureFormat.Undefined;
    private PresentMode m_presentMode = PresentMode.Fifo;
    private uint m_width;
    private uint m_height;
    private uint m_bufferCount;
    private uint m_currentImageIndex;

    /// Which acquire semaphore to use, which cycles independently of the image index
    /// because the image an acquire returns is the driver's choice, not a sequence.
    private uint m_frameIndex;

    private readonly List<VulkanTexture> m_textures = [];
    private readonly List<VulkanTextureView> m_views = [];

    /// The views in m_alternate, when it is honoured.
    private readonly List<VulkanTextureView> m_alternateViews = [];

    /// The images' handles: they sit in the device's tables while the chain holds them, taken
    /// back out (not retired) as it lets them go, since they are the chain's own.
    private readonly List<TextureHandle> m_textureHandles = [];
    private readonly List<TextureViewHandle> m_viewHandles = [];
    private readonly List<TextureViewHandle> m_alternateViewHandles = [];

    /// VK_KHR_swapchain_mutable_format is enabled on the device.
    private bool m_mutableFormat;

    private TextureFormat m_requestedAlternate = TextureFormat.Undefined;

    /// The format first asked for: a rebuild asks it again, so it negotiates as the first did
    /// and the alternate view asked as its twin follows (the format negotiated may be
    /// another).
    private TextureFormat m_requestedFormat = TextureFormat.Undefined;

    private TextureFormat m_alternate = TextureFormat.Undefined;
    private readonly List<VkSemaphore> m_acquireSemaphores = [];
    private readonly List<VkSemaphore> m_presentSemaphores = [];

    // Pre-rotation (SwapChainDesc.PreRotate): the turn the images are drawn with, the surface
    // transform the swap chain was made for, the window size it was asked for (to make it
    // again when only the transform changes), and whether a present said the surface may have
    // turned.
    private bool m_preRotate;
    private ContentRotation m_rotation = ContentRotation.None;
    private VkSurfaceTransformFlagsKHR m_transform =
        VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR;
    private uint m_askedWidth;
    private uint m_askedHeight;
    private bool m_checkTransform;

    /// The last failure logged, so one that repeats every frame is said once and a new one is
    /// said when it comes.
    private VkResult m_reportedFailure = VkResult.VK_SUCCESS;

    public TextureFormat Format => m_format;

    public uint Width => m_width;

    public uint Height => m_height;

    public uint BufferCount => m_bufferCount;

    public uint CurrentImageIndex => m_currentImageIndex;

    public VkSwapchainKHR Handle => m_swapChain;

    /// What the acquired image's frame waits on before it writes the image; null with no
    /// chain.
    public VkSemaphore CurrentAcquireSemaphore =>
        (m_frameIndex < (uint)m_acquireSemaphores.Count)
            ? m_acquireSemaphores[(int)m_frameIndex]
            : VkSemaphore.Null;

    /// What that frame signals, and Present waits on; null with no chain.
    public VkSemaphore CurrentPresentSemaphore =>
        (m_currentImageIndex < (uint)m_presentSemaphores.Count)
            ? m_presentSemaphores[(int)m_currentImageIndex]
            : VkSemaphore.Null;

    public TextureHandle CurrentTexture
    {
        get
        {
            if (m_currentImageIndex >= (uint)m_textureHandles.Count)
            {
                return TextureHandle.Invalid;
            }

            return m_textureHandles[(int)m_currentImageIndex];
        }
    }

    public TextureViewHandle CurrentTextureView
    {
        get
        {
            if (m_currentImageIndex >= (uint)m_viewHandles.Count)
            {
                return TextureViewHandle.Invalid;
            }

            return m_viewHandles[(int)m_currentImageIndex];
        }
    }

    public TextureFormat AlternateViewFormat => m_alternate;

    public ContentRotation PreRotation => m_rotation;

    public TextureViewHandle CurrentAlternateTextureView
    {
        get
        {
            if (m_currentImageIndex >= (uint)m_alternateViewHandles.Count)
            {
                return TextureViewHandle.Invalid;
            }

            return m_alternateViewHandles[(int)m_currentImageIndex];
        }
    }

    public Result Initialize(VkDevice device, VkPhysicalDevice physicalDevice,
        VkSurfaceKHR surface, SwapChainDesc desc, VulkanDevice owner, bool mutableFormat)
    {
        m_device = device;
        m_physicalDevice = physicalDevice;
        m_surface = surface;
        m_owner = owner;
        m_presentMode = desc.PresentMode;
        m_mutableFormat = mutableFormat;
        m_requestedAlternate = desc.AlternateViewFormat;
        m_requestedFormat = desc.Format;
        m_preRotate = desc.PreRotate;
        return Create(desc.Width, desc.Height, desc.Format, desc.BufferCount,
            VkSwapchainKHR.Null);
    }

    /// Takes the next back buffer; the frame's SubmitFrame waits on its acquire.
    public Result AcquireNextImage()
    {
        // Pre-rotated: when a present said the surface may have turned (a phone turned from
        // one landscape to the other keeps its size, so nothing else would say), make the swap
        // chain again for the new transform. Only a changed transform does: a surface that
        // keeps answering suboptimal must not be made again every frame.
        if (m_preRotate && m_checkTransform)
        {
            m_checkTransform = false;
            VkSurfaceCapabilitiesKHR capabilities = default;
            if ((VulkanNative.vkGetPhysicalDeviceSurfaceCapabilitiesKHR(m_physicalDevice,
                    m_surface, &capabilities) == VkResult.VK_SUCCESS)
                && (capabilities.currentTransform != m_transform)
                && Resize(m_askedWidth, m_askedHeight).IsError)
            {
                return ErrorCode.OutOfDate;
            }
        }

        // A chain whose rebuild failed after the old one went has no images to give.
        if ((m_swapChain == VkSwapchainKHR.Null)
            || (m_frameIndex >= (uint)m_acquireSemaphores.Count)
            || (m_presentSemaphores.Count == 0))
        {
            return ErrorCode.OutOfDate;
        }

        VkSemaphore acquireSemaphore = m_acquireSemaphores[(int)m_frameIndex];
        uint imageIndex = 0;
        VkResult result = VulkanNative.vkAcquireNextImageKHR(m_device, m_swapChain,
            ulong.MaxValue, acquireSemaphore, VkFence.Null, &imageIndex);
        m_currentImageIndex = imageIndex;
        if ((result == VkResult.VK_ERROR_OUT_OF_DATE_KHR) && m_preRotate)
        {
            // Turned past what the images can be presented as: made again for the surface as
            // it is now, then acquired once more.
            if (Resize(m_askedWidth, m_askedHeight).IsError
                || (m_acquireSemaphores.Count == 0))
            {
                return ErrorCode.OutOfDate;
            }

            acquireSemaphore = m_acquireSemaphores[(int)m_frameIndex];
            result = VulkanNative.vkAcquireNextImageKHR(m_device, m_swapChain, ulong.MaxValue,
                acquireSemaphore, VkFence.Null, &imageIndex);
            m_currentImageIndex = imageIndex;
        }

        // OUT_OF_DATE means the surface changed under us and the caller makes the chain again,
        // at the same size if need be; SUBOPTIMAL still presents, so it is not worth failing
        // an otherwise usable frame.
        if (result == VkResult.VK_ERROR_OUT_OF_DATE_KHR)
        {
            return ErrorCode.OutOfDate;
        }

        if ((result != VkResult.VK_SUCCESS) && (result != VkResult.VK_SUBOPTIMAL_KHR))
        {
            ReportFailure("acquire", result);
            return ErrorCode.Unknown;
        }

        m_reportedFailure = VkResult.VK_SUCCESS;
        return Result.Ok;
    }

    public Result Present(IQueue queue)
    {
        if ((queue is not VulkanQueue vulkanQueue) || (m_swapChain == VkSwapchainKHR.Null))
        {
            return ErrorCode.InvalidArgument;
        }

        VkSemaphore waitSemaphore = m_presentSemaphores[(int)m_currentImageIndex];
        VkSwapchainKHR swapChain = m_swapChain;
        uint imageIndex = m_currentImageIndex;

        VkPresentInfoKHR presentInfo = new VkPresentInfoKHR();
        presentInfo.waitSemaphoreCount = 1;
        presentInfo.pWaitSemaphores = &waitSemaphore;
        presentInfo.swapchainCount = 1;
        presentInfo.pSwapchains = &swapChain;
        presentInfo.pImageIndices = &imageIndex;

        VkResult result = VulkanNative.vkQueuePresentKHR(vulkanQueue.Handle, &presentInfo);

        // Advanced whatever the result: the acquire semaphore for this frame has been used
        // and reusing it before the next cycle would wait on a signal that never comes.
        m_frameIndex = (m_frameIndex + 1) % m_bufferCount;

        if (result == VkResult.VK_ERROR_DEVICE_LOST)
        {
            m_owner?.MarkLost();
        }

        if ((result == VkResult.VK_ERROR_OUT_OF_DATE_KHR)
            || (result == VkResult.VK_SUBOPTIMAL_KHR))
        {
            // The surface may have turned: the next acquire looks.
            m_checkTransform = m_preRotate;

            // Suboptimal still presented; only out of date needs the chain made again (a
            // surface that keeps answering suboptimal must not be rebuilt every frame).
            if (result == VkResult.VK_ERROR_OUT_OF_DATE_KHR)
            {
                return ErrorCode.OutOfDate;
            }

            return Result.Ok;
        }

        if (result == VkResult.VK_SUCCESS)
        {
            return Result.Ok;
        }

        ReportFailure("present", result);
        return ErrorCode.Unknown;
    }

    /// Logs a failure the first time it comes: the render window skips frames quietly while it
    /// lasts, so without this a swap chain that stopped working leaves no trace.
    private void ReportFailure(string what, VkResult result)
    {
        if (result == m_reportedFailure)
        {
            return;
        }

        m_reportedFailure = result;
        RhiLog.Error($"[RHI] swapchain {what} failed: {result}");
    }

    public Result Resize(uint width, uint height)
    {
        VulkanNative.vkDeviceWaitIdle(m_device);

        // The old chain is passed in rather than destroyed first, which lets the driver reuse
        // its images, and Create lets it go only once the new one exists: a rebuild that fails
        // leaves the old chain working, its settings put back. Destroying first left empty
        // semaphore lists that the next acquire indexed.
        VkSwapchainKHR before = m_swapChain;
        uint oldWidth = m_width;
        uint oldHeight = m_height;
        uint oldCount = m_bufferCount;
        uint oldAskedWidth = m_askedWidth;
        uint oldAskedHeight = m_askedHeight;
        TextureFormat oldFormat = m_format;
        TextureFormat oldAlternate = m_alternate;
        ContentRotation oldRotation = m_rotation;
        VkSurfaceTransformFlagsKHR oldTransform = m_transform;
        bool oldCheckTransform = m_checkTransform;
        Result made = Create(width, height, m_requestedFormat, m_bufferCount, m_swapChain);
        if (made.IsError && (m_swapChain == before))
        {
            m_width = oldWidth;
            m_height = oldHeight;
            m_bufferCount = oldCount;
            m_askedWidth = oldAskedWidth;
            m_askedHeight = oldAskedHeight;
            m_format = oldFormat;
            m_alternate = oldAlternate;
            m_rotation = oldRotation;
            m_transform = oldTransform;
            m_checkTransform = oldCheckTransform;
        }

        return made;
    }

    public void Cleanup()
    {
        VulkanNative.vkDeviceWaitIdle(m_device);
        CleanupImages();
        DestroySyncObjects();
        if (m_swapChain != VkSwapchainKHR.Null)
        {
            VulkanNative.vkDestroySwapchainKHR(m_device, m_swapChain, null);
            m_swapChain = VkSwapchainKHR.Null;
        }
    }

    private Result Create(uint width, uint height, TextureFormat requestedFormat,
        uint requestedCount, VkSwapchainKHR old)
    {
        VkSurfaceCapabilitiesKHR capabilities = default;
        VulkanNative.vkGetPhysicalDeviceSurfaceCapabilitiesKHR(m_physicalDevice, m_surface,
            &capabilities);
        m_askedWidth = width;
        m_askedHeight = height;
        m_checkTransform = false;

        // The picture is drawn as the window stands and the display turns it, unless
        // pre-rotation was asked: then the images are made in the display's orientation, the
        // surface's current transform their pre-transform, and the caller draws the window's
        // picture turned into them (PreRotation), so the display has no turning to do.
        m_transform = capabilities.supportedTransforms.HasFlag(
            VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR)
            ? VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR
            : capabilities.currentTransform;
        m_rotation = ContentRotation.None;
        if (m_preRotate && (RotationOf(capabilities.currentTransform) != ContentRotation.None)
            && capabilities.supportedTransforms.HasFlag(capabilities.currentTransform))
        {
            m_transform = capabilities.currentTransform;
            m_rotation = RotationOf(capabilities.currentTransform);
        }

        // The size asked (the window's pixels), within what the surface allows. Most surfaces
        // allow only their current extent, so it decides; Android allows a range and scales
        // the images to the window, and its current extent lags a turn of the phone: taken as
        // reported, a window just turned upright gets landscape images, stretched. Both are
        // the window's way round (Android reports its extent turned with the phone), so a
        // quarter of pre-rotation swaps them for the images.
        bool asked = (width != 0) && (height != 0);
        bool fromSurface = !asked && (capabilities.currentExtent.width != uint.MaxValue);
        uint wantWidth = fromSurface ? capabilities.currentExtent.width : width;
        uint wantHeight = fromSurface ? capabilities.currentExtent.height : height;
        if (ContentFit.TurnSwapsSides(m_rotation))
        {
            (wantWidth, wantHeight) = (wantHeight, wantWidth);
        }

        if (fromSurface)
        {
            m_width = wantWidth;
            m_height = wantHeight;
        }
        else
        {
            m_width = uint.Clamp(wantWidth, capabilities.minImageExtent.width,
                capabilities.maxImageExtent.width);
            m_height = uint.Clamp(wantHeight, capabilities.minImageExtent.height,
                capabilities.maxImageExtent.height);
        }

        // A minimised window, which cannot have a swap chain at all.
        if ((m_width == 0) || (m_height == 0))
        {
            return ErrorCode.Unknown;
        }

        VkPresentModeKHR presentMode = ChoosePresentMode(m_presentMode);

        // Mailbox needs a third image to race ahead of the display without stalling; two is
        // enough for FIFO and immediate.
        uint wantedCount = requestedCount;
        if ((presentMode == VkPresentModeKHR.VK_PRESENT_MODE_MAILBOX_KHR)
            && (wantedCount < 3))
        {
            wantedCount = 3;
        }

        m_bufferCount = uint.Max(wantedCount, capabilities.minImageCount);
        if (capabilities.maxImageCount > 0)
        {
            m_bufferCount = uint.Min(m_bufferCount, capabilities.maxImageCount);
        }

        // How the display paces frames: under FIFO the CPU waits in the acquire for an image
        // the compositor gives back, and how many images there are bounds how far it can run
        // ahead, so a long acquire in a capture is read against these.
        if (m_preRotate)
        {
            Console.WriteLine($"[RHI] swapchain pre-rotation: surface transform "
                + $"0x{(uint)capabilities.currentTransform:X}, drawn turned "
                + $"{(int)m_rotation} quarter(s), images {m_width}x{m_height}");
        }

        Console.WriteLine($"[RHI] swapchain present mode: requested "
            + $"{PresentModeName(VulkanConversions.ToVkPresentMode(m_presentMode))}, chosen "
            + $"{PresentModeName(presentMode)}; {m_bufferCount} images (the surface allows "
            + $"{capabilities.minImageCount} to {capabilities.maxImageCount})");

        VkSurfaceFormatKHR surfaceFormat = ChooseSurfaceFormat(requestedFormat);
        m_format = FromVkFormat(surfaceFormat.format);
        if (m_format == TextureFormat.Undefined)
        {
            m_format = requestedFormat;
        }

        ReportNegotiatedFormat(requestedFormat, surfaceFormat);

        VkImageUsageFlags usage = VkImageUsageFlags.VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;

        // Transfer usage is what a screenshot or a blit to the back buffer needs, and it is
        // not universally offered, so it is taken only where the surface has it.
        if (capabilities.supportedUsageFlags.HasFlag(
            VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_DST_BIT))
        {
            usage |= VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_DST_BIT;
        }

        if (capabilities.supportedUsageFlags.HasFlag(
            VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_SRC_BIT))
        {
            usage |= VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
        }

        VkCompositeAlphaFlagsKHR compositeAlpha = capabilities.supportedCompositeAlpha.HasFlag(
            VkCompositeAlphaFlagsKHR.VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR)
            ? VkCompositeAlphaFlagsKHR.VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR
            : VkCompositeAlphaFlagsKHR.VK_COMPOSITE_ALPHA_INHERIT_BIT_KHR;

        VkSwapchainCreateInfoKHR createInfo = new VkSwapchainCreateInfoKHR();
        createInfo.surface = m_surface;
        createInfo.minImageCount = m_bufferCount;
        createInfo.imageFormat = surfaceFormat.format;
        createInfo.imageColorSpace = surfaceFormat.colorSpace;
        createInfo.imageExtent = new VkExtent2D { width = m_width, height = m_height };
        createInfo.imageArrayLayers = 1;
        createInfo.imageUsage = usage;
        createInfo.imageSharingMode = VkSharingMode.VK_SHARING_MODE_EXCLUSIVE;

        // Identity, or with pre-rotation the surface's turn: claiming a turn the picture was
        // not drawn with would show it turned twice.
        createInfo.preTransform = m_transform;
        createInfo.compositeAlpha = compositeAlpha;
        createInfo.presentMode = presentMode;
        createInfo.clipped = VulkanNative.VK_TRUE;
        createInfo.oldSwapchain = old;

        // The images viewable in their sRGB or UNORM twin too, when asked and the device can.
        m_alternate = m_mutableFormat
            ? AlternateViewFor(requestedFormat, m_requestedAlternate, m_format)
            : TextureFormat.Undefined;
        if (m_requestedAlternate != TextureFormat.Undefined)
        {
            string outcome = (m_alternate != TextureFormat.Undefined)
                ? "honoured as "
                : (m_mutableFormat
                    ? "not the swapchain format's sRGB or UNORM twin"
                    : "unavailable (no VK_KHR_swapchain_mutable_format)");
            string named = (m_alternate != TextureFormat.Undefined)
                ? VkFormatName(VulkanConversions.ToVkFormat(m_alternate))
                : string.Empty;
            Console.WriteLine("[RHI] swapchain alternate view format "
                + $"{VkFormatName(VulkanConversions.ToVkFormat(m_requestedAlternate))}: "
                + $"{outcome}{named}");
        }

        VkFormat* viewFormats = stackalloc VkFormat[2]
        {
            surfaceFormat.format,
            VulkanConversions.ToVkFormat(m_alternate),
        };
        VkImageFormatListCreateInfo formatList = new VkImageFormatListCreateInfo();
        if (m_alternate != TextureFormat.Undefined)
        {
            formatList.viewFormatCount = 2;
            formatList.pViewFormats = viewFormats;
            createInfo.pNext = &formatList;
            createInfo.flags |=
                VkSwapchainCreateFlagsKHR.VK_SWAPCHAIN_CREATE_MUTABLE_FORMAT_BIT_KHR;
        }

        // The new chain first; only once it exists do the old one, its images and its
        // semaphores go. A failure before here leaves the old chain whole (Resize puts its
        // settings back).
        VkSwapchainKHR created = VkSwapchainKHR.Null;
        VkResult createResult =
            VulkanNative.vkCreateSwapchainKHR(m_device, &createInfo, null, &created);
        if (createResult != VkResult.VK_SUCCESS)
        {
            ReportFailure("create", createResult);
            return ErrorCode.Unknown;
        }

        CleanupImages();
        DestroySyncObjects();
        if (old != VkSwapchainKHR.Null)
        {
            VulkanNative.vkDestroySwapchainKHR(m_device, old, null);
        }

        m_swapChain = created;

        if (RetrieveImages(surfaceFormat.format).IsError)
        {
            return ErrorCode.Unknown;
        }

        if (CreateSyncObjects().IsError)
        {
            return ErrorCode.Unknown;
        }

        m_frameIndex = 0;
        return Result.Ok;
    }

    /// What the surface offers, chosen from for `requested`.
    private VkSurfaceFormatKHR ChooseSurfaceFormat(TextureFormat requested)
    {
        uint count = 0;
        VkResult result = VulkanNative.vkGetPhysicalDeviceSurfaceFormatsKHR(m_physicalDevice,
            m_surface, &count, null);
        if ((result == VkResult.VK_SUCCESS) || (result == VkResult.VK_INCOMPLETE))
        {
            if (count == 0)
            {
                return default;
            }

            VkSurfaceFormatKHR* formats = stackalloc VkSurfaceFormatKHR[(int)count];
            result = VulkanNative.vkGetPhysicalDeviceSurfaceFormatsKHR(m_physicalDevice,
                m_surface, &count, formats);
            if ((result == VkResult.VK_SUCCESS) || (result == VkResult.VK_INCOMPLETE))
            {
                return ChooseSurfaceFormat(
                    new ReadOnlySpan<VkSurfaceFormatKHR>(formats, (int)count),
                    VulkanConversions.ToVkFormat(requested));
            }
        }

        // A query that failed offers nothing: the chooser's default, the format asked for,
        // stands.
        ReportFailure("surface format query", result);
        return ChooseSurfaceFormat(default, VulkanConversions.ToVkFormat(requested));
    }

    /// The surface format a swapchain asked for `desired` takes from what the surface offers:
    /// the format itself; else an 8-bit sRGB format in the sRGB colour space, in either
    /// channel order (a desktop's surface offers BGRA, an Android phone's RGBA only); else an
    /// 8-bit UNORM one; else the first offered.
    public static VkSurfaceFormatKHR ChooseSurfaceFormat(
        ReadOnlySpan<VkSurfaceFormatKHR> offered, VkFormat desired)
    {
        if (offered.IsEmpty)
        {
            VkSurfaceFormatKHR asked = default;
            asked.format = desired;
            asked.colorSpace = VkColorSpaceKHR.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR;
            return asked;
        }

        foreach (VkSurfaceFormatKHR format in offered)
        {
            if (format.format == desired)
            {
                return format;
            }
        }

        ReadOnlySpan<VkFormat> srgb =
        [
            VkFormat.VK_FORMAT_B8G8R8A8_SRGB,
            VkFormat.VK_FORMAT_R8G8B8A8_SRGB,
        ];
        foreach (VkFormat wanted in srgb)
        {
            foreach (VkSurfaceFormatKHR format in offered)
            {
                if ((format.format == wanted)
                    && (format.colorSpace
                        == VkColorSpaceKHR.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR))
                {
                    return format;
                }
            }
        }

        ReadOnlySpan<VkFormat> unorm =
        [
            VkFormat.VK_FORMAT_B8G8R8A8_UNORM,
            VkFormat.VK_FORMAT_R8G8B8A8_UNORM,
        ];
        foreach (VkFormat wanted in unorm)
        {
            foreach (VkSurfaceFormatKHR format in offered)
            {
                if (format.format == wanted)
                {
                    return format;
                }
            }
        }

        return offered[0];
    }

    /// The alternate view a swapchain of `negotiated` images honours, asked for
    /// `requestedAlternate` with `requested` images: the one asked when it is the negotiated
    /// format's sRGB or UNORM twin; asked as the twin of the format requested, the twin of the
    /// one negotiated (the surface had RGBA where BGRA was asked); else none.
    public static TextureFormat AlternateViewFor(TextureFormat requested,
        TextureFormat requestedAlternate, TextureFormat negotiated)
    {
        if (requestedAlternate == TextureFormat.Undefined)
        {
            return TextureFormat.Undefined;
        }

        if (requestedAlternate == TextureFormats.SrgbTwin(negotiated))
        {
            return requestedAlternate;
        }

        if (requestedAlternate == TextureFormats.SrgbTwin(requested))
        {
            return TextureFormats.SrgbTwin(negotiated);
        }

        return TextureFormat.Undefined;
    }

    /// The clockwise turn a surface transform asks of the picture drawn for it; a mirrored one
    /// is not drawn turned (the display turns it).
    private static ContentRotation RotationOf(VkSurfaceTransformFlagsKHR transform) =>
        transform switch
        {
            VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_ROTATE_90_BIT_KHR =>
                ContentRotation.Quarter,
            VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_ROTATE_180_BIT_KHR =>
                ContentRotation.Half,
            VkSurfaceTransformFlagsKHR.VK_SURFACE_TRANSFORM_ROTATE_270_BIT_KHR =>
                ContentRotation.ThreeQuarter,
            _ => ContentRotation.None,
        };

    private static string PresentModeName(VkPresentModeKHR mode) => mode switch
    {
        VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR => "FIFO",
        VkPresentModeKHR.VK_PRESENT_MODE_FIFO_RELAXED_KHR => "FIFO_RELAXED",
        VkPresentModeKHR.VK_PRESENT_MODE_MAILBOX_KHR => "MAILBOX",
        VkPresentModeKHR.VK_PRESENT_MODE_IMMEDIATE_KHR => "IMMEDIATE",
        _ => "(other)",
    };

    /// The requested mode where the surface has it, otherwise the closest mode with the same
    /// INTENT.
    ///
    /// Immediate and Mailbox both mean "do not block on the refresh", so an unavailable one
    /// falls to the other before settling for FIFO, which Wayland needs since it commonly
    /// offers Mailbox but not Immediate. FIFO is the only mode the spec guarantees.
    private VkPresentModeKHR ChoosePresentMode(PresentMode requested)
    {
        uint count = 0;
        VkResult result = VulkanNative.vkGetPhysicalDeviceSurfacePresentModesKHR(
            m_physicalDevice, m_surface, &count, null);

        // A managed array rather than the Beef's `scope::` block: the span has to outlive the
        // branch that fills it, which a stackalloc inside the branch would not.
        VkPresentModeKHR[] storage = [];
        int available = 0;
        if ((result == VkResult.VK_SUCCESS) || (result == VkResult.VK_INCOMPLETE))
        {
            if (count == 0)
            {
                return VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR;
            }

            storage = new VkPresentModeKHR[count];
            fixed (VkPresentModeKHR* into = storage)
            {
                result = VulkanNative.vkGetPhysicalDeviceSurfacePresentModesKHR(
                    m_physicalDevice, m_surface, &count, into);
            }

            if ((result == VkResult.VK_SUCCESS) || (result == VkResult.VK_INCOMPLETE))
            {
                available = (int)count;
            }
        }

        // A query that failed offers nothing: FIFO, which every surface has, is what remains.
        if ((result != VkResult.VK_SUCCESS) && (result != VkResult.VK_INCOMPLETE))
        {
            ReportFailure("present mode query", result);
        }

        ReadOnlySpan<VkPresentModeKHR> modes =
            new ReadOnlySpan<VkPresentModeKHR>(storage, 0, available);

        VkPresentModeKHR desired = VulkanConversions.ToVkPresentMode(requested);
        if (Has(modes, desired))
        {
            return desired;
        }

        VkPresentModeKHR chosen = VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR;
        if ((requested == PresentMode.Immediate) || (requested == PresentMode.Mailbox))
        {
            if (Has(modes, VkPresentModeKHR.VK_PRESENT_MODE_MAILBOX_KHR))
            {
                chosen = VkPresentModeKHR.VK_PRESENT_MODE_MAILBOX_KHR;
            }
            else if (Has(modes, VkPresentModeKHR.VK_PRESENT_MODE_IMMEDIATE_KHR))
            {
                chosen = VkPresentModeKHR.VK_PRESENT_MODE_IMMEDIATE_KHR;
            }
        }
        else if ((requested == PresentMode.FifoRelaxed)
            && Has(modes, VkPresentModeKHR.VK_PRESENT_MODE_FIFO_RELAXED_KHR))
        {
            chosen = VkPresentModeKHR.VK_PRESENT_MODE_FIFO_RELAXED_KHR;
        }

        Console.WriteLine($"[swapchain] requested present mode (vk {(uint)desired}) "
            + $"unavailable; using vk {(uint)chosen}");
        return chosen;

        static bool Has(ReadOnlySpan<VkPresentModeKHR> candidates, VkPresentModeKHR mode)
        {
            foreach (VkPresentModeKHR candidate in candidates)
            {
                if (candidate == mode)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// Wraps the images the chain owns in textures and views, which is what a render pass
    /// binds. The count comes back from the driver and can exceed what was asked for.
    private Result RetrieveImages(VkFormat format)
    {
        uint imageCount = 0;
        VkResult result = VulkanNative.vkGetSwapchainImagesKHR(m_device, m_swapChain,
            &imageCount, null);
        if ((result != VkResult.VK_SUCCESS) && (result != VkResult.VK_INCOMPLETE))
        {
            ReportFailure("image query", result);
            return ErrorCode.Unknown;
        }

        if (imageCount == 0)
        {
            return ErrorCode.Unknown;
        }

        VkImage[] images = new VkImage[imageCount];
        fixed (VkImage* handles = images)
        {
            result = VulkanNative.vkGetSwapchainImagesKHR(m_device, m_swapChain, &imageCount,
                handles);
        }

        // Incomplete here means the count changed between the two calls: not every image is
        // known.
        if (result != VkResult.VK_SUCCESS)
        {
            ReportFailure("image query", result);
            return ErrorCode.Unknown;
        }

        if (imageCount == 0)
        {
            return ErrorCode.Unknown;
        }

        m_bufferCount = imageCount;

        TextureFormat textureFormat = FromVkFormat(format);
        if (textureFormat == TextureFormat.Undefined)
        {
            textureFormat = m_format;
        }

        for (uint i = 0; i < imageCount; i++)
        {
            TextureDesc textureDesc = new TextureDesc();
            textureDesc.Dimension = TextureDimension.Texture2D;
            textureDesc.Format = textureFormat;
            textureDesc.Width = m_width;
            textureDesc.Height = m_height;
            textureDesc.ArrayLayerCount = 1;
            textureDesc.MipLevelCount = 1;
            textureDesc.SampleCount = 1;
            textureDesc.Usage = TextureUsage.RenderTarget;
            textureDesc.AlternateViewFormat = m_alternate;

            VulkanTexture texture = new VulkanTexture();
            texture.InitializeFromExisting(images[(int)i], textureDesc);
            m_textures.Add(texture);
            TextureHandle textureHandle =
                Tables!.Textures.Add(texture, "swap chain image");
            m_textureHandles.Add(textureHandle);

            TextureViewDesc viewDesc = new TextureViewDesc();
            viewDesc.Format = textureFormat;
            viewDesc.Dimension = TextureViewDimension.Texture2D;
            viewDesc.MipLevelCount = 1;
            viewDesc.ArrayLayerCount = 1;

            VulkanTextureView view = new VulkanTextureView();
            if (view.Initialize(m_device, texture, textureHandle, viewDesc).IsError)
            {
                return ErrorCode.Unknown;
            }

            m_views.Add(view);
            m_viewHandles.Add(Tables.Views.Add(view, "swap chain image/view"));

            if (m_alternate != TextureFormat.Undefined)
            {
                TextureViewDesc alternateDesc = viewDesc;
                alternateDesc.Format = m_alternate;
                VulkanTextureView alternate = new VulkanTextureView();
                if (alternate.Initialize(m_device, texture, textureHandle, alternateDesc)
                    .IsError)
                {
                    return ErrorCode.Unknown;
                }

                m_alternateViews.Add(alternate);
                m_alternateViewHandles.Add(
                    Tables.Views.Add(alternate, "swap chain image/alternate view"));
            }
        }

        return Result.Ok;
    }

    /// One acquire and one present semaphore per image.
    ///
    /// Binary, not timeline: presentation engines take only binary semaphores, which is
    /// also why these do not go through IFence.
    ///
    /// A semaphore that could not be made fails the swap chain: a null one handed to acquire
    /// or present is undefined. The lists are left empty then, which the next acquire reads as
    /// a chain with no images to give.
    private Result CreateSyncObjects()
    {
        VkSemaphoreCreateInfo createInfo = new VkSemaphoreCreateInfo();
        for (uint i = 0; i < m_bufferCount; i++)
        {
            VkSemaphore acquire = VkSemaphore.Null;
            VkSemaphore present = VkSemaphore.Null;
            VkResult result =
                VulkanNative.vkCreateSemaphore(m_device, &createInfo, null, &acquire);
            if (result == VkResult.VK_SUCCESS)
            {
                result = VulkanNative.vkCreateSemaphore(m_device, &createInfo, null, &present);
            }

            if (result != VkResult.VK_SUCCESS)
            {
                if (acquire != VkSemaphore.Null)
                {
                    VulkanNative.vkDestroySemaphore(m_device, acquire, null);
                }

                DestroySyncObjects();
                ReportFailure("semaphore creation", result);
                return ErrorCode.Unknown;
            }

            m_acquireSemaphores.Add(acquire);
            m_presentSemaphores.Add(present);
        }

        return Result.Ok;
    }

    private void CleanupImages()
    {
        // Out of the device's tables first: the handles go stale, the objects are freed here.
        if (Tables != null)
        {
            Span<TextureViewHandle> views = CollectionsMarshal.AsSpan(m_viewHandles);
            for (int i = 0; i < views.Length; i++)
            {
                Tables.Views.Remove(ref views[i]);
            }

            Span<TextureViewHandle> alternates =
                CollectionsMarshal.AsSpan(m_alternateViewHandles);
            for (int i = 0; i < alternates.Length; i++)
            {
                Tables.Views.Remove(ref alternates[i]);
            }

            Span<TextureHandle> textures = CollectionsMarshal.AsSpan(m_textureHandles);
            for (int i = 0; i < textures.Length; i++)
            {
                Tables.Textures.Remove(ref textures[i]);
            }
        }

        m_viewHandles.Clear();
        m_alternateViewHandles.Clear();
        m_textureHandles.Clear();
        foreach (VulkanTextureView view in m_views)
        {
            view.Cleanup(m_device);
        }

        m_views.Clear();
        foreach (VulkanTextureView view in m_alternateViews)
        {
            view.Cleanup(m_device);
        }

        m_alternateViews.Clear();

        // The images belong to the chain, so the textures only drop their description.
        foreach (VulkanTexture texture in m_textures)
        {
            texture.Cleanup(m_device);
        }

        m_textures.Clear();
    }

    private void DestroySyncObjects()
    {
        foreach (VkSemaphore semaphore in m_acquireSemaphores)
        {
            VulkanNative.vkDestroySemaphore(m_device, semaphore, null);
        }

        m_acquireSemaphores.Clear();
        foreach (VkSemaphore semaphore in m_presentSemaphores)
        {
            VulkanNative.vkDestroySemaphore(m_device, semaphore, null);
        }

        m_presentSemaphores.Clear();
    }

    /// Says what was asked for and what the surface gave, and warns when the result is not
    /// sRGB.
    ///
    /// A silent fall to a UNORM target is the known cause of a washed out build: the final
    /// pass still assumes the encode happens on write. Naming the format makes that a
    /// one line diagnosis instead of a hunt.
    private void ReportNegotiatedFormat(TextureFormat requested,
        VkSurfaceFormatKHR negotiated)
    {
        Console.WriteLine("[RHI] swapchain surface format: requested "
            + $"{VkFormatName(VulkanConversions.ToVkFormat(requested))}, negotiated "
            + $"{VkFormatName(negotiated.format)} [{VkColorSpaceName(negotiated.colorSpace)}]");

        if (!TextureFormats.IsSrgb(m_format))
        {
            Console.WriteLine("[RHI] swapchain negotiated a NON-sRGB format "
                + $"({VkFormatName(negotiated.format)}); the surface offered no sRGB target, "
                + "and output may look washed out where the final pass assumes "
                + "encode-on-write");
        }
    }

    /// The formats a surface can plausibly report, back to the RHI's own.
    ///
    /// Deliberately PARTIAL: anything else means the surface offered nothing the RHI can
    /// describe, and the caller keeps the format it asked for.
    private static TextureFormat FromVkFormat(VkFormat format) => format switch
    {
        VkFormat.VK_FORMAT_R8G8B8A8_UNORM => TextureFormat.RGBA8Unorm,
        VkFormat.VK_FORMAT_R8G8B8A8_SRGB => TextureFormat.RGBA8UnormSrgb,
        VkFormat.VK_FORMAT_B8G8R8A8_UNORM => TextureFormat.BGRA8Unorm,
        VkFormat.VK_FORMAT_B8G8R8A8_SRGB => TextureFormat.BGRA8UnormSrgb,
        VkFormat.VK_FORMAT_R16G16B16A16_SFLOAT => TextureFormat.RGBA16Float,
        VkFormat.VK_FORMAT_A2B10G10R10_UNORM_PACK32 => TextureFormat.RGB10A2Unorm,
        _ => TextureFormat.Undefined,
    };

    private static string VkFormatName(VkFormat format) => format switch
    {
        VkFormat.VK_FORMAT_R8G8B8A8_UNORM => "R8G8B8A8_UNORM",
        VkFormat.VK_FORMAT_R8G8B8A8_SRGB => "R8G8B8A8_SRGB",
        VkFormat.VK_FORMAT_B8G8R8A8_UNORM => "B8G8R8A8_UNORM",
        VkFormat.VK_FORMAT_B8G8R8A8_SRGB => "B8G8R8A8_SRGB",
        VkFormat.VK_FORMAT_R16G16B16A16_SFLOAT => "R16G16B16A16_SFLOAT",
        VkFormat.VK_FORMAT_A2B10G10R10_UNORM_PACK32 => "A2B10G10R10_UNORM_PACK32",
        _ => "(other)",
    };

    private static string VkColorSpaceName(VkColorSpaceKHR colorSpace) => colorSpace switch
    {
        VkColorSpaceKHR.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR => "SRGB_NONLINEAR",
        _ => "(other)",
    };
}
