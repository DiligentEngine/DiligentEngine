using Windows.Win32.Foundation;

namespace Diligent.RHI.DX12;

/// A window to present to, which on this backend is just its HWND.
///
/// Nothing is created here. DXGI takes the window handle at swap chain creation, so unlike
/// Vulkan there is no surface object to own or destroy.
internal sealed class DxSurface : ISurface
{
    private readonly HWND m_hwnd;

    public DxSurface(HWND hwnd) => m_hwnd = hwnd;

    public HWND Handle => m_hwnd;
}
