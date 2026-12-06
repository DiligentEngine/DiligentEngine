using System;
using Diligent.Core;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Xunit;

namespace Diligent.RHI.Vulkan.Integration.Tests;

/// A real window, a real surface, and a device that can present to it.
///
/// A window is the ONLY way to test a swap chain honestly: a chain negotiates against a
/// surface's capabilities, and there is no surface without one. It is a visible window,
/// not a headless one, because SDL's dummy video driver has no surface for Vulkan to
/// create: the window is small and is torn down at the end, so the suite stays runnable on
/// a desktop session without leaving anything behind.
///
/// This is what the Beef did with statics, a lazy `Ready()` and a `ZzTearDown` test named
/// to sort last. xunit owns a fixture's lifetime, so the teardown is `Dispose` and the fake
/// test goes, as the unit suites' `VulkanFixture` did.
public sealed class SwapChainFixture : IDisposable
{
    private IBackend? m_backend;

    public SwapChainFixture()
    {
        WindowSettings settings = WindowSettings.Create();
        settings.Title = "Diligent RHI swap chain test";
        settings.Width = 320;
        settings.Height = 240;
        Shell = new SDL3Shell(settings);
        Window = Shell.MainWindow;
        if (Window == null)
        {
            return;
        }

        if (!VulkanRhi.CreateBackend(false).TryGetValue(out IBackend? backend))
        {
            return;
        }

        m_backend = backend;

        NativeWindow native = Window.Native;
        SurfacePlatform platform = ToSurfacePlatform(native.System);
        if (platform == SurfacePlatform.Unknown)
        {
            return;
        }

        if (!backend.CreateSurface(native.Window, native.Display, platform)
            .TryGetValue(out ISurface? surface))
        {
            return;
        }

        Surface = surface;

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return;
        }

        Adapter = adapters[0];

        AdapterInfo info = new AdapterInfo();
        Adapter.GetInfo(info);
        DeviceDesc desc = new DeviceDesc();
        desc.RequiredFeatures = info.SupportedFeatures;
        if (Adapter.CreateDevice(desc).TryGetValue(out IDevice? device))
        {
            Device = device;
        }
    }

    /// The shell that owns the window. Never null: a shell with no display still constructs,
    /// it just has no main window.
    public SDL3Shell Shell { get; }

    /// The window, or null on a machine with no display.
    public IWindow? Window { get; }

    /// The surface, or null where there is no window, no Vulkan, or no window system the
    /// RHI knows how to make one for.
    public ISurface? Surface { get; private set; }

    /// The adapter the device was made from, which a case reads to know what to expect.
    public IAdapter? Adapter { get; private set; }

    /// The device, or null for any of the reasons above.
    public IDevice? Device { get; private set; }

    /// Whether there is anything to test against.
    public bool Ready => (Device != null) && (Surface != null) && (Window != null);

    /// Skips the calling case where this machine cannot present, and otherwise hands over
    /// the three things every case needs.
    public (IDevice Device, ISurface Surface, IWindow Window) Require()
    {
        if (!Ready)
        {
            Assert.Skip("no display, no Vulkan, or no presentation support on this machine");
        }

        return (Device!, Surface!, Window!);
    }

    /// A chain at the window's size, in the format the whole suite asks for.
    public Result<ISwapChain> MakeSwapChain(PresentMode presentMode = PresentMode.Fifo)
    {
        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = Window!.Width;
        desc.Height = Window.Height;
        desc.Format = TextureFormat.BGRA8UnormSrgb;
        desc.PresentMode = presentMode;
        desc.BufferCount = 2;
        return Device!.CreateSwapChain(Surface!, desc);
    }

    private static SurfacePlatform ToSurfacePlatform(WindowSystem system) => system switch
    {
        WindowSystem.Win32 => SurfacePlatform.Win32,
        WindowSystem.X11 => SurfacePlatform.X11,
        WindowSystem.Wayland => SurfacePlatform.Wayland,
        WindowSystem.Cocoa => SurfacePlatform.Cocoa,
        _ => SurfacePlatform.Unknown,
    };

    public void Dispose()
    {
        if (Device != null)
        {
            Device.WaitIdle();

            // The surface goes through the DEVICE, so it has to be released before the
            // device that owns the instance behind it.
            if (Surface != null)
            {
                ISurface? surface = Surface;
                Device.DestroySurface(ref surface);
                Surface = null;
            }

            Device.Destroy();
            Device = null;
        }

        if (m_backend != null)
        {
            m_backend.Destroy();
            m_backend = null;
        }

        Shell.Dispose();
    }
}

/// The swap chain cases, one at a time.
///
/// The fixture runs SDL_Init and opens a window, and the readback suite beside it drives a
/// device of its own: neither wants the other happening at the same time.
[CollectionDefinition("VulkanSwapChain", DisableParallelization = true)]
public sealed class SwapChainCollection : ICollectionFixture<SwapChainFixture>
{
}
