using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Evergine.Bindings.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// The swapchain's surface format and its alternate view, from what a surface offers. A
/// desktop's surface offers BGRA formats, an Android phone's RGBA only; asked for BGRA sRGB, a
/// phone must still get an sRGB format, and its UNORM view to match. Pure; no device.
///
/// The Beef's file also held the once-per-site failure reporter case. That one needs no
/// swap chain either, so it landed with the conversions in the first commit.
public class VulkanSwapChainTests
{
    private static VkSurfaceFormatKHR Offered(VkFormat format)
    {
        VkSurfaceFormatKHR offered = default;
        offered.format = format;
        offered.colorSpace = VkColorSpaceKHR.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR;
        return offered;
    }

    [Fact]
    public void TheFormatAskedForIsTakenWhenTheSurfaceOffersIt()
    {
        VkSurfaceFormatKHR[] offered =
        [
            Offered(VkFormat.VK_FORMAT_B8G8R8A8_UNORM),
            Offered(VkFormat.VK_FORMAT_B8G8R8A8_SRGB),
        ];
        Assert.Equal(VkFormat.VK_FORMAT_B8G8R8A8_SRGB,
            VulkanSwapChain.ChooseSurfaceFormat(offered,
                VkFormat.VK_FORMAT_B8G8R8A8_SRGB).format);
    }

    /// A surface like an Android phone's: RGBA formats, UNORM first.
    [Fact]
    public void ASurfaceWithRgbaFormatsOnlyGivesAnSrgbOneForABgraSrgbRequest()
    {
        VkSurfaceFormatKHR[] offered =
        [
            Offered(VkFormat.VK_FORMAT_R8G8B8A8_UNORM),
            Offered(VkFormat.VK_FORMAT_R8G8B8A8_SRGB),
            Offered(VkFormat.VK_FORMAT_R5G6B5_UNORM_PACK16),
        ];
        VkSurfaceFormatKHR chosen = VulkanSwapChain.ChooseSurfaceFormat(offered,
            VkFormat.VK_FORMAT_B8G8R8A8_SRGB);
        Assert.Equal(VkFormat.VK_FORMAT_R8G8B8A8_SRGB, chosen.format);
        Assert.Equal(VkColorSpaceKHR.VK_COLOR_SPACE_SRGB_NONLINEAR_KHR, chosen.colorSpace);
    }

    [Fact]
    public void WithNoSrgbFormatOfferedAnEightBitUnormOneElseTheFirst()
    {
        VkSurfaceFormatKHR[] unorm =
        [
            Offered(VkFormat.VK_FORMAT_R5G6B5_UNORM_PACK16),
            Offered(VkFormat.VK_FORMAT_R8G8B8A8_UNORM),
        ];
        Assert.Equal(VkFormat.VK_FORMAT_R8G8B8A8_UNORM,
            VulkanSwapChain.ChooseSurfaceFormat(unorm,
                VkFormat.VK_FORMAT_B8G8R8A8_SRGB).format);

        VkSurfaceFormatKHR[] other =
            [Offered(VkFormat.VK_FORMAT_A2B10G10R10_UNORM_PACK32)];
        Assert.Equal(VkFormat.VK_FORMAT_A2B10G10R10_UNORM_PACK32,
            VulkanSwapChain.ChooseSurfaceFormat(other,
                VkFormat.VK_FORMAT_B8G8R8A8_SRGB).format);
    }

    [Fact]
    public void TheAlternateViewFollowsTheFormatNegotiated()
    {
        // Asked as the requested format's twin: the twin of what the surface gave.
        Assert.Equal(TextureFormat.BGRA8Unorm,
            VulkanSwapChain.AlternateViewFor(TextureFormat.BGRA8UnormSrgb,
                TextureFormat.BGRA8Unorm, TextureFormat.BGRA8UnormSrgb));
        Assert.Equal(TextureFormat.RGBA8Unorm,
            VulkanSwapChain.AlternateViewFor(TextureFormat.BGRA8UnormSrgb,
                TextureFormat.BGRA8Unorm, TextureFormat.RGBA8UnormSrgb));

        // Asked for the negotiated format's own twin: honoured as asked.
        Assert.Equal(TextureFormat.RGBA8Unorm,
            VulkanSwapChain.AlternateViewFor(TextureFormat.BGRA8UnormSrgb,
                TextureFormat.RGBA8Unorm, TextureFormat.RGBA8UnormSrgb));

        // None asked, or a negotiated format with no twin: none.
        Assert.Equal(TextureFormat.Undefined,
            VulkanSwapChain.AlternateViewFor(TextureFormat.BGRA8UnormSrgb,
                TextureFormat.Undefined, TextureFormat.BGRA8UnormSrgb));
        Assert.Equal(TextureFormat.Undefined,
            VulkanSwapChain.AlternateViewFor(TextureFormat.BGRA8UnormSrgb,
                TextureFormat.BGRA8Unorm, TextureFormat.RGB10A2Unorm));
    }
}
