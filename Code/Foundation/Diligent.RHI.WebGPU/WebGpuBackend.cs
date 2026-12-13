using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Wgpu;

using static Wgpu.WgpuConstants;

namespace Diligent.RHI.WebGPU;

/// The WebGPU instance, the adapters on it, and the surfaces made from native windows.
public sealed unsafe class WebGpuBackend : IBackend
{
    private WGPUInstance* m_instance;
    private bool m_initialized;

    private readonly List<WebGpuAdapter> m_adapters = [];
    private readonly List<IAdapter> m_adapterHandles = [];
    private readonly List<WebGpuSurface> m_surfaces = [];

    public bool IsInitialized => m_initialized;

    public WGPUInstance* Instance => m_instance;

    public Result Initialize()
    {
        if (OperatingSystem.IsBrowser())
        {
            // A browser has neither piece of the desktop descriptor. InstanceExtras is a
            // wgpu-native extension whose sType means nothing to emdawnwebgpu, and SPIR-V
            // ingestion does not exist there at all: requesting it logs "ShaderSourceSPIRV
            // requested, but not supported in Wasm" and then hands back a WORKING instance
            // anyway, so the null check below would read that refusal as an acceptance.
            // Believing it makes PreferredShaderFormat answer SpirV, and the shader system
            // then asks a WGSL only pack for a format it does not carry.
            m_instance = WgpuNative.wgpuCreateInstance(null);
            WebGpuApi.SpirvIngestion = false;
        }
        else
        {
            // Keep GL OUT of the instance. Left unset, wgpu-native enables every backend
            // including GL, whose WGL instance thread on Windows dies with a fatal callback
            // exception when an instance is created and torn down without the event loop
            // being pumped in between. Adapter choice is Vulkan or DX12, so nothing is lost.
            //
            // The extension STypes are a separate enum that extends the standard range, and
            // the chain field is typed as the standard one, so the value is cast across.
            WGPUInstanceExtras extras = new WGPUInstanceExtras();
            extras.chain.sType = (WGPUSType)WGPUNativeSType.WGPUSType_InstanceExtras;
            extras.backends = WGPUInstanceBackend.WGPUInstanceBackend_Primary;

            // SPIRV ingestion is a STANDARD instance feature and the desktop DXC loop rides
            // on it. There is no way to ask whether it is available first, because
            // wgpuGetInstanceFeatures panics "not implemented" in wgpu-native v29 exactly as
            // WaitAny does, so it is requested optimistically and refused politely.
            WGPUInstanceFeatureName spirv =
                WGPUInstanceFeatureName.WGPUInstanceFeatureName_ShaderSourceSPIRV;

            WGPUInstanceDescriptor desc = new WGPUInstanceDescriptor
            {
                nextInChain = &extras.chain,
                requiredFeatureCount = 1,
                requiredFeatures = &spirv,
            };

            m_instance = WgpuNative.wgpuCreateInstance(&desc);
            WebGpuApi.SpirvIngestion = m_instance != null;

            if (m_instance == null)
            {
                // Refused. A plain instance, with GL still kept out of it.
                WGPUInstanceDescriptor plain = new WGPUInstanceDescriptor
                {
                    nextInChain = &extras.chain,
                };

                m_instance = WgpuNative.wgpuCreateInstance(&plain);
            }
        }

        if (m_instance == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"WebGpuBackend: wgpuCreateInstance returned null");
            return Result.Fail(ErrorCode.Unknown);
        }

        EnumerateNow();
        m_initialized = true;
        return Result.Ok;
    }

    public ReadOnlySpan<IAdapter> EnumerateAdapters() => m_adapterHandles.ToArray();

    /// The handles are NINT, not void*, which is what the C# RHI declares: Beef passed raw
    /// pointers and this port passes the addresses as integers, cast where wgpu wants them.
    public Result<ISurface> CreateSurface(nint windowHandle, nint displayHandle,
        SurfacePlatform platform = SurfacePlatform.Unknown)
    {
        void* windowBits = (void*)windowHandle;
        void* displayBits = (void*)displayHandle;

        if (m_instance == null)
        {
            return Result<ISurface>.Fail(ErrorCode.Unknown);
        }

        WGPUSurfaceDescriptor desc = new WGPUSurfaceDescriptor();

        // EXACTLY ONE platform source chains in. Each is declared out here so the one that
        // gets chained outlives the call that reads it.
        WGPUSurfaceSourceXlibWindow xlib = new WGPUSurfaceSourceXlibWindow();
        WGPUSurfaceSourceWaylandSurface wayland = new WGPUSurfaceSourceWaylandSurface();
        WGPUSurfaceSourceWindowsHWND win32 = new WGPUSurfaceSourceWindowsHWND();
        WebGpuCanvasSurfaceSource canvas = default;

        switch (platform)
        {
            case SurfacePlatform.Web:
                // The handle IS the selector, a null terminated CSS string the shell owns,
                // not an opaque pointer. WGPU_STRLEN tells wgpu to measure it rather than be
                // given a length, which is what keeps this from having to copy the string.
                canvas.Chain.sType = WebGpuCanvasSurfaceSource.SType;
                canvas.Selector = new WGPUStringView
                {
                    data = (byte*)windowBits,
                    length = WGPU_STRLEN,
                };

                desc.nextInChain = &canvas.Chain;
                break;

            case SurfacePlatform.X11:
                xlib.chain.sType = WGPUSType.WGPUSType_SurfaceSourceXlibWindow;
                xlib.display = displayBits;

                // The XID, carried as a pointer.
                xlib.window = (ulong)(nint)windowBits;
                desc.nextInChain = &xlib.chain;
                break;

            case SurfacePlatform.Wayland:
                wayland.chain.sType = WGPUSType.WGPUSType_SurfaceSourceWaylandSurface;
                wayland.display = displayBits;
                wayland.surface = windowBits;
                desc.nextInChain = &wayland.chain;
                break;

            case SurfacePlatform.Win32:
                win32.chain.sType = WGPUSType.WGPUSType_SurfaceSourceWindowsHWND;
                win32.hwnd = windowBits;
                desc.nextInChain = &win32.chain;
                break;

            default:
                // Unknown is a best guess: X11 when a display came with it, else there is
                // nothing to guess from.
                if (displayBits == null)
                {
                    return Result<ISurface>.Fail(ErrorCode.Unknown);
                }

                xlib.chain.sType = WGPUSType.WGPUSType_SurfaceSourceXlibWindow;
                xlib.display = displayBits;
                xlib.window = (ulong)(nint)windowBits;
                desc.nextInChain = &xlib.chain;
                break;
        }

        WGPUSurface* handle = WgpuNative.wgpuInstanceCreateSurface(m_instance, &desc);
        if (handle == null)
        {
            return Result<ISurface>.Fail(ErrorCode.Unknown);
        }

        WebGpuSurface surface = new WebGpuSurface(handle);
        m_surfaces.Add(surface);
        return Result<ISurface>.Ok(surface);
    }

    public void Destroy()
    {
        foreach (WebGpuSurface surface in m_surfaces)
        {
            surface.Destroy();
        }

        m_surfaces.Clear();

        foreach (WebGpuAdapter adapter in m_adapters)
        {
            adapter.Destroy();
        }

        m_adapters.Clear();
        m_adapterHandles.Clear();

        if (m_instance != null)
        {
            WgpuNative.wgpuInstanceRelease(m_instance);
            m_instance = null;
        }

        m_initialized = false;
    }

    /// The adapters, read once at bring up, and ORDERED.
    ///
    /// Enumeration is a wgpu-native EXTENSION: the standard header can only request one
    /// adapter asynchronously by power preference, so a browser build takes that path
    /// instead. Count with a null array first, then fill.
    private void EnumerateNow()
    {
        if (OperatingSystem.IsBrowser())
        {
            // THE PAGE'S DEVICE FIRST, when there is one. A browser cannot enumerate adapters
            // (navigator.gpu hands out ONE, asynchronously, chosen from a power preference) and
            // it cannot wait for one either: every WebGPU future resolves from a microtask that
            // cannot run while wasm spins, and no suspend mechanism on this toolchain unwinds a
            // Mono stack to let it (PORT_STATUS measures all four). A build with none aborts
            // inside _emscripten_sleep at this very call. So the page awaits the adapter and the
            // device and hands the device over, and this stands an adapter in front of it.
            if (WebGpuApi.TryGetPreinitializedDevice(out nint adopted))
            {
                m_adapters.Add(new WebGpuAdapter(this, (WGPUDevice*)adopted));
                foreach (WebGpuAdapter adapter in m_adapters)
                {
                    m_adapterHandles.Add(adapter);
                }

                GlobalLogger.Log(LogLevel.Information,
                    $"[webgpu] adopted the device the page created");
                return;
            }

            // NO DEVICE FROM THE PAGE. Said plainly, because the request below is what aborts
            // and the message would otherwise be emscripten's.
            GlobalLogger.Log(LogLevel.Error,
                $"[webgpu] no device from the page. A browser host must await "
                + $"navigator.gpu's adapter and device and pass the device as "
                + $"Module.preinitializedWebGPUDevice before the runtime starts; "
                + $"requesting one from wasm cannot complete.");

            RequestAdapterNow();
            return;
        }

        int count = WebGpuApi.NativeOnly.EnumerateAdapters(m_instance, null);
        if (count == 0)
        {
            return;
        }

        nint[] handles = new nint[count];
        fixed (nint* first = handles)
        {
            _ = WebGpuApi.NativeOnly.EnumerateAdapters(m_instance, (WGPUAdapter**)first);
        }

        foreach (nint handle in handles)
        {
            if (handle == 0)
            {
                continue;
            }

            m_adapters.Add(new WebGpuAdapter(this, (WGPUAdapter*)handle));
        }

        LogAdapters();
        if (!TakeEnvironmentPick())
        {
            OrderByRank();
        }

        foreach (WebGpuAdapter adapter in m_adapters)
        {
            m_adapterHandles.Add(adapter);
        }
    }

    /// The browser's single adapter, requested asynchronously and pumped until it lands.
    ///
    /// HighPerformance is asked for rather than left default: a laptop otherwise gets the
    /// integrated GPU for a renderer that wants the discrete one, and the browser treats the
    /// preference as a hint it is free to ignore, so this is a request and not a demand.
    private void RequestAdapterNow()
    {
        AdapterRequest request = new AdapterRequest();
        GCHandle handle = GCHandle.Alloc(request);

        WGPURequestAdapterOptions options = new WGPURequestAdapterOptions
        {
            powerPreference = WGPUPowerPreference.WGPUPowerPreference_HighPerformance,
        };

        WGPURequestAdapterCallbackInfo callback = new WGPURequestAdapterCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnAdapterRequested,
            userdata1 = (void*)GCHandle.ToIntPtr(handle),
        };

        WgpuNative.wgpuInstanceRequestAdapter(m_instance, &options, callback);

        bool done = request.Done;
        _ = WebGpuApi.PumpUntil(m_instance, ref done);

        if (!request.Done)
        {
            // The callback owns the record now, and releases whatever it is handed.
            request.Orphaned = true;
            GlobalLogger.Log(LogLevel.Error,
                $"[webgpu] RequestAdapter callback did not fire (pump timed out)");
            return;
        }

        nint adapterHandle = request.Adapter;
        handle.Free();

        if (adapterHandle == 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"[webgpu] no adapter. WebGPU may be unavailable in this browser.");
            return;
        }

        WebGpuAdapter adapter = new WebGpuAdapter(this, (WGPUAdapter*)adapterHandle);
        m_adapters.Add(adapter);
        m_adapterHandles.Add(adapter);
        LogAdapters();
    }

    /// The host takes adapters[0], and wgpu's enumeration order is ARBITRARY. On Windows it
    /// routinely leads with an adapter that cannot PRESENT, a layered, software or non display
    /// GPU entry, and the swapchain then dies at configure with "Surface does not support the
    /// adapter's queue family".
    ///
    /// So real GPUs go first: discrete, then integrated, then the rest, stable within a class
    /// because the insertion walks in enumeration order.
    private void OrderByRank()
    {
        List<WebGpuAdapter> ordered = new List<WebGpuAdapter>(m_adapters.Count);

        for (uint backend = 0; backend < 3; backend++)
        {
            for (uint rank = 0; rank < 4; rank++)
            {
                foreach (WebGpuAdapter adapter in m_adapters)
                {
                    if ((BackendRank(adapter) == backend) && (ClassRank(adapter) == rank))
                    {
                        ordered.Add(adapter);
                    }
                }
            }
        }

        m_adapters.Clear();
        m_adapters.AddRange(ordered);
    }

    /// One physical GPU appears once per wgpu backend. On WINDOWS prefer the D3D12 entry:
    /// DXGI present works on every adapter, while a Vulkan entry's queue family often cannot
    /// present on a hybrid machine and wgpu-native PANICS at configure. Elsewhere Vulkan and
    /// Metal are the real ones.
    private static uint BackendRank(WebGpuAdapter adapter)
    {
        WGPUBackendType type = adapter.WgpuBackendType();

        if (OperatingSystem.IsWindows())
        {
            if (type == WGPUBackendType.WGPUBackendType_D3D12)
            {
                return 0;
            }

            return (type == WGPUBackendType.WGPUBackendType_Vulkan) ? 1u : 2u;
        }

        return ((type == WGPUBackendType.WGPUBackendType_Vulkan)
            || (type == WGPUBackendType.WGPUBackendType_Metal)) ? 0u : 1u;
    }

    /// Software last, because it is never present capable.
    private static uint ClassRank(WebGpuAdapter adapter)
    {
        AdapterInfo info = new AdapterInfo();
        adapter.GetInfo(info);

        return info.Type switch
        {
            AdapterType.DiscreteGpu => 0u,
            AdapterType.IntegratedGpu => 1u,
            AdapterType.Unknown => 2u,
            _ => 3u,
        };
    }

    /// Names every adapter, in enumeration order, because that order is what
    /// ENV_WEBGPU_ADAPTER indexes into.
    private void LogAdapters()
    {
        for (int i = 0; i < m_adapters.Count; i++)
        {
            AdapterInfo info = new AdapterInfo();
            m_adapters[i].GetInfo(info);

            string className = ClassName(info.Type);
            string backendName = BackendName(m_adapters[i].WgpuBackendType());
            GlobalLogger.Log(LogLevel.Information,
                $"[webgpu] adapter {i}: '{info.Name}' ({className}, {backendName})");
        }
    }

    /// The escape hatch for a hybrid GPU machine where the ranking still picks wrong:
    /// ENV_WEBGPU_ADAPTER is an index into the list just logged, and moves that one to the
    /// front INSTEAD of ranking. Returns whether it was honoured.
    private bool TakeEnvironmentPick()
    {
        string? raw = Environment.GetEnvironmentVariable("ENV_WEBGPU_ADAPTER");
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        if (int.TryParse(raw, out int index) && (index >= 0) && (index < m_adapters.Count))
        {
            WebGpuAdapter chosen = m_adapters[index];
            m_adapters.RemoveAt(index);
            m_adapters.Insert(0, chosen);
            GlobalLogger.Log(LogLevel.Information, $"[webgpu] ENV_WEBGPU_ADAPTER={index}");
            return true;
        }

        GlobalLogger.Log(LogLevel.Error,
            $"[webgpu] ENV_WEBGPU_ADAPTER is not a valid index into the list above, using the default order");
        return false;
    }

    private static string ClassName(AdapterType type) => type switch
    {
        AdapterType.DiscreteGpu => "discrete",
        AdapterType.IntegratedGpu => "integrated",
        AdapterType.Cpu => "cpu",
        _ => "unknown",
    };

    private static string BackendName(WGPUBackendType type) => type switch
    {
        WGPUBackendType.WGPUBackendType_Vulkan => "vulkan",
        WGPUBackendType.WGPUBackendType_D3D12 => "d3d12",
        WGPUBackendType.WGPUBackendType_Metal => "metal",
        WGPUBackendType.WGPUBackendType_OpenGL
            or WGPUBackendType.WGPUBackendType_OpenGLES => "gl",
        _ => "?",
    };

    /// What the browser's adapter request fills in. A HEAP record that orphans on timeout,
    /// where Beef passed the addresses of two stack locals: the callback stays registered
    /// after the pump gives up, and writing through a dead frame is undefined.
    private sealed class AdapterRequest
    {
        public nint Adapter;

        public bool Done;

        public bool Orphaned;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAdapterRequested(WGPURequestAdapterStatus status,
        WGPUAdapter* adapter, WGPUStringView message, void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        AdapterRequest request = (AdapterRequest)handle.Target!;
        bool ok = status == WGPURequestAdapterStatus.WGPURequestAdapterStatus_Success;

        if (request.Orphaned)
        {
            if (ok && (adapter != null))
            {
                // Nobody else will.
                WgpuNative.wgpuAdapterRelease(adapter);
            }

            handle.Free();
            return;
        }

        request.Adapter = ok ? (nint)adapter : 0;
        request.Done = true;
    }
}

/// Bringing the WebGPU backend up.
public static class WebGpuRhi
{
    /// A WebGPU backend, or an error when wgpu-native cannot make an instance. The CALLER owns
    /// what comes back.
    ///
    /// No validation flag, unlike the Vulkan entry point: wgpu-native validates
    /// unconditionally and has no layer to switch on. ValidationRhi still wraps this the same
    /// way, and catches what it catches above the backend.
    public static Result<IBackend> CreateBackend()
    {
        WebGpuBackend backend = new WebGpuBackend();
        if (backend.Initialize().IsError)
        {
            backend.Destroy();
            return Result<IBackend>.Fail(ErrorCode.Unknown);
        }

        return Result<IBackend>.Ok(backend);
    }
}
