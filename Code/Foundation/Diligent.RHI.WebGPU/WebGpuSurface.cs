using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A WebGPU surface: the window the swapchain will present to.
///
/// Owns the handle it is given. The backend makes these and keeps them, because a surface
/// outlives the swapchain built on it.
public sealed unsafe class WebGpuSurface : ISurface
{
    private WGPUSurface* m_handle;

    /// TAKES the handle. Releasing it is this object's job from here.
    public WebGpuSurface(WGPUSurface* handle) => m_handle = handle;

    public WGPUSurface* Handle => m_handle;

    /// Releases the surface. Owned by the BACKEND, which created it and outlives every
    /// swapchain built on it; where Beef had a destructor, the owner calls this.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuSurfaceRelease(m_handle);
            m_handle = null;
        }
    }
}
