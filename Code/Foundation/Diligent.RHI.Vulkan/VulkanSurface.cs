using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A presentable surface over a native window.
public sealed unsafe class VulkanSurface : ISurface
{
    private VkSurfaceKHR m_surface;
    private readonly VkInstance m_instance;

    public VulkanSurface(VkSurfaceKHR surface, VkInstance instance)
    {
        m_surface = surface;
        m_instance = instance;
    }

    public VkSurfaceKHR Handle => m_surface;

    public VkInstance Instance => m_instance;

    /// Destroys the surface. Owned by the BACKEND, which created it and outlives every
    /// swap chain built on it.
    public void Destroy()
    {
        if (m_surface != VkSurfaceKHR.Null)
        {
            VulkanNative.vkDestroySurfaceKHR(m_instance, m_surface, null);
            m_surface = VkSurfaceKHR.Null;
        }
    }
}
