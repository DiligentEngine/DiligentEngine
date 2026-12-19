using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.RHI;
using Diligent.Shell;

namespace Diligent.Graphics;

/// The SHARED GPU: a backend, a logical device, a graphics queue, and the CPU's frame ring index.
///
/// Created once for the whole application and handed out to every window. Backend agnostic: a GPU
/// backend is built elsewhere and passed to FromBackend, which is what keeps this free of any one
/// backend's types.
public sealed class GraphicsDevice : IDisposable
{
    private IBackend? m_backend;

    /// The unwrapped backend, which is what has to be destroyed: the validation wrapper borrows its
    /// inner, so both are kept.
    private IBackend? m_innerBackend;

    private IDevice? m_device;
    private readonly IQueue m_queue;
    private readonly uint m_framesInFlight;
    private uint m_currentFrame;

    /// Takes ownership of backend and innerBackend; the queue is borrowed from the device. Built
    /// through FromBackend, which is what checks any of it.
    public GraphicsDevice(IBackend backend, IBackend innerBackend, IDevice device, IQueue queue,
        uint framesInFlight)
    {
        m_backend = backend;
        m_innerBackend = innerBackend;
        m_device = device;
        m_queue = queue;
        m_framesInFlight = framesInFlight;
    }

    public IDevice? Raw => m_device;

    /// The adapter the device was made on, as its backend names it ("NVIDIA GeForce RTX 2060");
    /// empty where it says nothing.
    public string AdapterName { get; init; } = string.Empty;

    /// The graphics API the device runs on, by its usual name.
    public string ApiName => (m_device != null) ? NameOf(m_device.Type) : string.Empty;

    /// A device type's usual name: what a user reads in an About box or a bug report.
    public static string NameOf(DeviceType type) => type switch
    {
        DeviceType.Vulkan => "Vulkan",
        DeviceType.DX12 => "Direct3D 12",
        DeviceType.WebGPU => "WebGPU",
        DeviceType.Null => "Null",
        _ => type.ToString(),
    };

    public IQueue GraphicsQueue => m_queue;

    public uint FramesInFlight => m_framesInFlight;

    public uint CurrentFrame => m_currentFrame;

    /// Brings a device up on a backend that already exists: pick the adapter, create the logical
    /// device, take the graphics queue.
    ///
    /// backend is what everything is reached through, and may be a validation wrapper;
    /// innerBackend is the real one underneath, which is the same object when nothing wrapped it.
    /// On failure BOTH are destroyed, so a caller never has to unwind a half built device.
    public static Result<GraphicsDevice> FromBackend(IBackend? backend, IBackend? innerBackend,
        uint framesInFlight, DeviceFeatures features = default)
    {
        if (backend == null)
        {
            GlobalLogger.Log(LogLevel.Error, $"GraphicsDevice.FromBackend: the backend is null");
            DestroyBackends(backend, innerBackend);
            return Result<GraphicsDevice>.Fail(ErrorCode.InvalidArgument);
        }

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            GlobalLogger.Log(LogLevel.Error, $"GraphicsDevice.FromBackend: no adapters");
            DestroyBackends(backend, innerBackend);
            return Result<GraphicsDevice>.Fail(ErrorCode.NotFound);
        }

        DeviceDesc desc = new DeviceDesc
        {
            GraphicsQueueCount = 1,
            RequiredFeatures = features,
        };

        // The backend ranks them, so the first is the best available GPU.
        if (!adapters[0].CreateDevice(desc).TryGetValue(out IDevice? device))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"GraphicsDevice.FromBackend: the device could not be created");
            DestroyBackends(backend, innerBackend);
            return Result<GraphicsDevice>.Fail(ErrorCode.Unknown);
        }

        IQueue? queue = device.GetQueue(QueueType.Graphics);
        if (queue == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"GraphicsDevice.FromBackend: the device has no graphics queue");
            device.Destroy();
            DestroyBackends(backend, innerBackend);
            return Result<GraphicsDevice>.Fail(ErrorCode.NotSupported);
        }

        // The Beef pinned this to ONE frame in flight under BF_PLATFORM_WASM, because a browser
        // surface hands out a single current texture that is reused every frame while
        // wgpuQueueSubmit validates asynchronously: with more than one frame in flight the next
        // acquire releases that shared texture while the previous frame's submit still references
        // it, the submit is dropped, and a one shot bake silently produces nothing. The web
        // backend is not ported yet, so there is no symbol to test; the note stays here so the
        // clamp is put back with it rather than rediscovered.
        uint frames = (framesInFlight == 0) ? 1u : framesInFlight;
        // innerBackend is the SAME object when nothing wrapped it, which is what every caller
        // passes; null would mean a wrapper with nothing under it, which no builder produces.
        AdapterInfo adapter = new AdapterInfo();
        adapters[0].GetInfo(adapter);
        return Result<GraphicsDevice>.Ok(
            new GraphicsDevice(backend, innerBackend ?? backend, device, queue, frames)
            {
                AdapterName = adapter.Name,
            });
    }

    /// Steps the CPU frame ring, ONCE per application frame after every window has been rendered.
    /// A consumer keys its per frame resources on CurrentFrame.
    public void AdvanceFrame() => m_currentFrame = (m_currentFrame + 1) % m_framesInFlight;

    /// The window's surface and swap chain, made from its native handle as it is now (false when
    /// the backend cannot). CreateRenderWindow makes them first, and RenderWindow again after a
    /// suspension.
    public bool MakePresentation(IWindow window, RenderWindowDesc desc, out ISurface? outSurface,
        out ISwapChain? outSwapChain)
    {
        ArgumentNullException.ThrowIfNull(window);

        outSurface = null;
        outSwapChain = null;
        if ((m_backend == null) || (m_device == null))
        {
            return false;
        }

        NativeWindow native = window.Native;
        if (!m_backend.CreateSurface(native.Window, native.Display,
            ToSurfacePlatform(native.System)).TryGetValue(out ISurface? surface))
        {
            return false;
        }

        SwapChainDesc swapDesc = new SwapChainDesc
        {
            // The drawable's pixels, not the OS's window units.
            Width = window.PixelWidth,
            Height = window.PixelHeight,
            Format = desc.Format,
            PresentMode = desc.PresentMode,
            BufferCount = desc.BufferCount,
            PreRotate = desc.PreRotate,

            // Viewable in its sRGB or UNORM twin too, for UI that blends encoded values (VG's
            // Encoded blend space); the swap chain says whether it could.
            AlternateViewFormat = TextureFormats.SrgbTwin(desc.Format),
            Label = "renderwindow",
        };

        if (!m_device.CreateSwapChain(surface, swapDesc).TryGetValue(out ISwapChain? swapChain))
        {
            m_device.DestroySurface(ref surface);
            return false;
        }

        outSurface = surface;
        outSwapChain = swapChain;
        return true;
    }

    /// A presentation target for a window: surface, swap chain, and the per frame pools and
    /// fences. The window must outlive what comes back.
    public Result<RenderWindow> CreateRenderWindow(IWindow window, RenderWindowDesc desc)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (m_device == null)
        {
            return Result<RenderWindow>.Fail(ErrorCode.Unavailable);
        }

        ISurface? surface = null;
        ISwapChain? swapChain = null;

        // An Android window with no surface yet (the platform gave it one and took it back as the
        // window went fullscreen, say) starts suspended: its first frame makes the surface and
        // swap chain once the new one is there.
        bool suspended = (window.Native.System == WindowSystem.Android)
            && (window.Native.Window == 0);
        if (!suspended && !MakePresentation(window, desc, out surface, out swapChain))
        {
            return Result<RenderWindow>.Fail(ErrorCode.Unknown);
        }

        List<ICommandPool> pools = [];
        List<IFence> fences = [];
        for (uint i = 0; i < m_framesInFlight; i++)
        {
            if (!m_device.CreateCommandPool(QueueType.Graphics).TryGetValue(out ICommandPool? pool))
            {
                UnwindRings(pools, fences, ref swapChain, ref surface);
                return Result<RenderWindow>.Fail(ErrorCode.Unknown);
            }

            pools.Add(pool);

            if (!m_device.CreateFence(0).TryGetValue(out IFence? fence))
            {
                UnwindRings(pools, fences, ref swapChain, ref surface);
                return Result<RenderWindow>.Fail(ErrorCode.Unknown);
            }

            fences.Add(fence);
        }

        return Result<RenderWindow>.Ok(
            new RenderWindow(this, window, desc, surface, swapChain, pools, fences));
    }

    public void Dispose()
    {
        if (m_device != null)
        {
            m_device.WaitIdle();
            m_device.Destroy();
            m_device = null;
        }

        // The wrapper borrowed the real backend, so the wrapper goes and the real one is
        // destroyed. The Beef deleted both objects; here only the native teardown is ours to
        // call.
        m_backend = null;
        if (m_innerBackend != null)
        {
            m_innerBackend.Destroy();
            m_innerBackend = null;
        }
    }

    private static void DestroyBackends(IBackend? backend, IBackend? innerBackend)
    {
        if (innerBackend != null)
        {
            innerBackend.Destroy();
        }
        else if (backend != null)
        {
            // Nothing underneath it to tear down, so the wrapper is all there is.
            backend.Destroy();
        }
    }

    /// Which windowing system the shell ACTUALLY used, so the backend builds the matching surface
    /// rather than guessing: handing X11 handles to the Wayland entry point is the classic crash
    /// on a session that has both.
    private static SurfacePlatform ToSurfacePlatform(WindowSystem system) => system switch
    {
        WindowSystem.Win32 => SurfacePlatform.Win32,
        WindowSystem.X11 => SurfacePlatform.X11,
        WindowSystem.Wayland => SurfacePlatform.Wayland,
        WindowSystem.Cocoa => SurfacePlatform.Cocoa,

        // The browser. WITHOUT this the canvas fell through to Unknown, the backend was handed a
        // selector it was not told to read as one, the surface failed, and the host registered no
        // RenderWindow at all: every frame ticked and nothing ever acquired a back buffer, which
        // presents as a wholly black page and not one error.
        WindowSystem.Web => SurfacePlatform.Web,
        WindowSystem.Android => SurfacePlatform.Android,
        _ => SurfacePlatform.Unknown,
    };

    /// Frees a half built window. The lists are the caller's scratch, so what is in them is
    /// exactly what was created before the failure.
    private void UnwindRings(List<ICommandPool> pools, List<IFence> fences,
        ref ISwapChain? swapChain, ref ISurface? surface)
    {
        for (int i = 0; i < pools.Count; i++)
        {
            ICommandPool? pool = pools[i];
            m_device!.DestroyCommandPool(ref pool);
        }

        for (int i = 0; i < fences.Count; i++)
        {
            IFence? fence = fences[i];
            m_device!.DestroyFence(ref fence);
        }

        m_device!.DestroySwapChain(ref swapChain);
        m_device!.DestroySurface(ref surface);
    }
}
