using System;
using System.Diagnostics;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Imaging;
using Diligent.RHI;
using Diligent.RHI.Capture;
using Diligent.RHI.Validation;
using Diligent.RHI.DX12;
using Diligent.RHI.Vulkan;
using Diligent.RHI.WebGPU;
using Diligent.Shell;
using Diligent.Shell.SDL3;
using Diligent.VFS;

namespace Diligent.Samples.Framework;

/// The base every RHI sample derives from.
///
/// Brings up a window, a backend, a device, a queue and a swap chain; pumps events, tracks timing,
/// and calls OnRender. A sample supplies only what it actually draws.
///
/// Validation is ON by default. These are development samples, and a sample that renders something
/// wrong is far more useful when the layer says why.
public abstract class SampleApp : IDisposable
{
    private readonly ScreenshotCapture m_screenshot = new ScreenshotCapture();
    private readonly SampleShaders m_shaders = new SampleShaders();

    private ScreenshotOptions m_screenshotOptions = new ScreenshotOptions();
    private BackendType m_backendType;
    private bool m_validationEnabled;

    /// The unwrapped backend, which is what has to be destroyed: the validation wrapper borrows it
    /// rather than owning it.
    private IBackend? m_innerBackend;

    private IFileSystem? m_dataMount;

    /// How many frames to render before quitting, or zero to run until the window closes.
    ///
    /// Not engine behaviour: it exists so a sweep across every sample can exercise the REAL
    /// shutdown path. Killing a sample on a timeout instead leaves teardown untested, which is
    /// exactly how a double free in the backend's surface list survived a green looking run of the
    /// whole suite.
    private int m_frameLimit;
    private int m_framesRendered;

    private ulong m_renderedFrames;
    private uint m_screenshotsTaken;
    private uint m_screenshotSerial;
    private bool m_screenshotExitPending;

    protected SampleApp(BackendType backend = BackendType.Vulkan, bool validation = true)
    {
        m_backendType = backend;
        m_validationEnabled = validation;
    }

    /// Where engine data was found, and the mount over it. The mount is what a consumer of engine
    /// data takes; the path is for the few things that want one.
    public string DataRoot { get; private set; } = string.Empty;

    public IFileSystem? DataFileSystem => m_dataMount;

    protected SDL3Shell? Shell { get; private set; }

    protected IWindow? Window { get; private set; }

    protected IBackend? Backend { get; private set; }

    protected IDevice? Device { get; private set; }

    protected IQueue? GraphicsQueue { get; private set; }

    protected ISurface? Surface { get; private set; }

    protected ISwapChain? SwapChain { get; private set; }

    protected uint Width { get; private set; } = 1280;

    protected uint Height { get; private set; } = 720;

    /// The window's size before it opens, for a sample that wants another: the Beef's samples
    /// assigned mWidth and mHeight in their constructors, which a property with a private setter
    /// cannot take, so one that wants a different window states it here and Initialize reads it.
    protected void SetWindowSize(uint width, uint height)
    {
        Width = width;
        Height = height;
    }

    protected bool Running { get; private set; }

    protected float DeltaTime { get; private set; }

    protected float TotalTime { get; private set; }

    // ---- what a sample overrides ----

    protected virtual string Title => "RHI Sample";

    protected virtual DeviceFeatures RequiredFeatures => default;

    protected virtual TextureFormat SwapChainFormat => TextureFormat.RGBA8UnormSrgb;

    protected virtual PresentMode PresentMode => PresentMode.Fifo;

    protected virtual uint BufferCount => 2;

    /// Whether the sample draws an IME's composition in its own text fields (the shell then sends
    /// it the composition, WindowSettings.DrawsTextComposition).
    protected virtual bool DrawsTextComposition => false;

    /// How many DEDICATED compute queues the sample needs.
    ///
    /// One by default, asked for unconditionally. The device clamps the request to what the
    /// adapter actually has, so a GPU with no compute only family still gets zero and a sample
    /// that checks GetQueueCount sees the real answer rather than the framework's silence. A
    /// sample wanting none, or more, says so here.
    protected virtual uint ComputeQueueCount => 1;

    /// How many dedicated transfer queues the sample needs.
    protected virtual uint TransferQueueCount => 0;

    /// Whether a screenshot waits on frames being drawn: one armed, or a --screenshot run not yet
    /// done (it counts drawn frames). A sample that skips idle frames draws while it does.
    protected bool ScreenshotPending => m_screenshot.Armed
        || (m_screenshotOptions.Requested && (m_screenshotsTaken < m_screenshotOptions.Count));

    public void DataPath(string relative, out string outPath) =>
        outPath = VFS.DataRoot.DataPath(DataRoot, relative);

    /// Arms a screenshot of the next frame to path (empty: a new file under
    /// user data/screenshots).
    public void RequestScreenshot(string path = "")
    {
        if (path.Length != 0)
        {
            m_screenshot.Request(path);
            return;
        }

        string directory = SystemPaths.GetUserDataDirectory() + "/screenshots";
        if (!FileSystem.CreateDirectory(directory))
        {
            Console.Error.WriteLine("SampleApp: could not create the screenshots directory");
            return;
        }

        m_screenshotSerial++;
        m_screenshot.Request(string.Create(CultureInfo.InvariantCulture,
            $"{directory}/sample-{DateTime.Now.Ticks}-{m_screenshotSerial}.png"));
    }

    /// Runs the sample to completion, returning a process exit code.
    public int Run(string[]? args = null)
    {
        ReadOnlySpan<string> arguments = args ?? [];
        ParseArguments(args);
        m_screenshotOptions = ScreenshotOptions.FromArguments(arguments);

        // These samples have no application above them, so this is where the data root is
        // resolved: --data-root if it was given, otherwise the discovery walk.
        //
        // The Beef also had an Android branch reading the data in place out of the app's APK
        // (--apk, through a ZipFileSystem over assets/Data). There is no Android host in this tree
        // yet, so that branch has no counterpart here; VFS.Zip is ported and ready for it.
        DataRoot = VFS.DataRoot.ResolveDataRoot(args ?? []);
        if (DataRoot.Length == 0)
        {
            Console.Error.WriteLine(
                "SampleApp: no data root. Put Data with its .dataroot marker beside the sample, or pass --data-root <dir>.");
            return 1;
        }

        m_dataMount = new NativeFileSystem(DataRoot);
        m_shaders.Open(m_dataMount, "Samples/RHI");

        if (!Initialize().IsOk)
        {
            Shutdown();
            return 1;
        }

        MainLoop();
        Shutdown();
        return 0;
    }

    public void Dispose()
    {
        m_shaders.Dispose();
        (m_dataMount as IDisposable)?.Dispose();
        GC.SuppressFinalize(this);
    }

    protected abstract Result OnInit();

    protected abstract void OnRender();

    protected virtual void OnResize(uint width, uint height)
    {
    }

    protected abstract void OnShutdown();

    protected void Exit() => Running = false;

    /// One entry point of the sample's shader file (relative to Data/Samples/RHI, as
    /// "Sample001_Triangle/Shader.hlsl"), compiled as the sample starts or, where there is no
    /// shader compiler, read from the pack cooked from the same files.
    protected Result<ShaderModuleHandle> LoadShader(string file,

        // QUALIFIED: Diligent.RHI has its own ShaderStage, a set of stages.
        Shaders.ShaderStage stage, string entryPoint, string label, string shaderModel = "6_0") =>
        m_shaders.Load(Device!, file, stage, entryPoint, label, shaderModel);

    // ---- screenshots ----
    // A sample calls CaptureBackbuffer once a frame, after it has drawn and before the backbuffer
    // goes to present; the framework arms it from F12 (to user data/screenshots) or the
    // --screenshot flags, and writes the PNG once the GPU has run the copy.

    /// Records the armed screenshot's copy of backbuffer (the swap chain's current image, in
    /// RenderTarget) into encoder, leaving it as it found it.
    protected void CaptureBackbuffer(ICommandEncoder encoder, TextureHandle backbuffer)
    {
        m_renderedFrames++;

        // The --screenshot run: from the due frame, one file a frame until --screenshot-count are
        // taken, and --screenshot-exit only after the last.
        if (m_screenshotOptions.Requested && (m_screenshotsTaken < m_screenshotOptions.Count)
            && ((m_screenshotsTaken > 0)
                || m_screenshotOptions.Due(m_renderedFrames, TotalTime)))
        {
            m_screenshot.Request(m_screenshotOptions.PathFor(m_screenshotsTaken));
            m_screenshotsTaken++;
            m_screenshotExitPending = m_screenshotOptions.ExitAfter
                && (m_screenshotsTaken == m_screenshotOptions.Count);
        }

        if (!m_screenshot.Armed || (SwapChain == null))
        {
            return;
        }

        if (!m_screenshot.Record(Device!, encoder, backbuffer, SwapChain.Format, Width, Height)
            && m_screenshotExitPending)
        {
            Console.Error.WriteLine(
                "SampleApp: the screenshot could not be taken (this surface cannot be copied)");
            Exit();
        }
    }

    /// The backend and validation flags.
    ///
    /// One built sample can then be pointed at whichever backend a machine has, rather than
    /// needing a build per backend.
    private void ParseArguments(string[]? args)
    {
        if (args == null)
        {
            return;
        }

        foreach (string argument in args)
        {
            switch (argument)
            {
                case "--dx12":
                case "--d3d12":
                    m_backendType = BackendType.DX12;
                    break;
                case "--webgpu":
                case "--wgpu":
                    m_backendType = BackendType.WebGPU;
                    break;
                case "--vk":
                case "--vulkan":
                    m_backendType = BackendType.Vulkan;
                    break;
                case "--novalidation":
                    m_validationEnabled = false;
                    break;
                default:
                    if (argument.StartsWith("--frames=", StringComparison.Ordinal)
                        && int.TryParse(argument.AsSpan("--frames=".Length),
                            CultureInfo.InvariantCulture, out int count))
                    {
                        m_frameLimit = count;
                    }

                    break;
            }
        }
    }

    private Result Initialize()
    {
        WindowSettings settings = WindowSettings.Create() with
        {
            Title = Title,
            Width = Width,
            Height = Height,
            DrawsTextComposition = DrawsTextComposition,
        };

        Shell = new SDL3Shell(settings);
        Window = Shell.MainWindow;
        if (Window == null)
        {
            Console.Error.WriteLine("SampleApp: the shell produced no window");
            return ErrorCode.Unknown;
        }

        // The shell may not have honoured the requested size, so the real one is taken back.
        Width = Window.Width;
        Height = Window.Height;

        if (!CreateBackend().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateSurface().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateDevice().IsOk)
        {
            return ErrorCode.Unknown;
        }

        if (!CreateSwapChain().IsOk)
        {
            return ErrorCode.Unknown;
        }

        return OnInit();
    }

    private Result CreateBackend()
    {
        switch (m_backendType)
        {
            case BackendType.Vulkan:
                if (!VulkanRhi.CreateBackend(m_validationEnabled)
                    .TryGetValue(out IBackend? backend))
                {
                    Console.Error.WriteLine(
                        "SampleApp: the Vulkan backend could not be created");
                    return ErrorCode.Unknown;
                }

                m_innerBackend = backend;
                break;

            case BackendType.WebGPU:
                // No validation flag to pass: wgpu-native validates unconditionally and has
                // no layer to switch on. ValidationRhi still wraps it below.
                if (!WebGpuRhi.CreateBackend().TryGetValue(out IBackend? webgpu))
                {
                    Console.Error.WriteLine(
                        "SampleApp: the WebGPU backend could not be created");
                    return ErrorCode.Unknown;
                }

                m_innerBackend = webgpu;
                break;

            case BackendType.DX12:
                // WINDOWS ONLY, and checked at RUN TIME rather than by the build: this
                // framework is cross platform, and the backend's assembly declares a Windows
                // floor, so the guard is what lets the arm exist at all. The WebGPU backend
                // tests OperatingSystem.IsBrowser() for the same kind of reason.
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
                {
                    Console.Error.WriteLine(
                        "SampleApp: D3D12 needs Windows 10 1809 or later; run with --vulkan");
                    return ErrorCode.NotSupported;
                }

                if (!DxRhi.CreateBackend(m_validationEnabled)
                    .TryGetValue(out IBackend? dx12))
                {
                    Console.Error.WriteLine(
                        "SampleApp: the DX12 backend could not be created");
                    return ErrorCode.Unknown;
                }

                m_innerBackend = dx12;
                break;

            default:
                return ErrorCode.InvalidArgument;
        }

        // The wrapper BORROWS the real backend, so both are kept: one to use, one to destroy.
        Backend = m_validationEnabled ? ValidationRhi.Wrap(m_innerBackend) : m_innerBackend;
        return Result.Ok;
    }

    /// Builds the surface against the windowing system the shell ACTUALLY used.
    ///
    /// Not the one the platform might suggest: handing X11 handles to the Wayland entry point is
    /// the classic crash on a session that has both.
    private Result CreateSurface()
    {
        NativeWindow native = Window!.Native;
        SurfacePlatform platform = native.System switch
        {
            WindowSystem.Win32 => SurfacePlatform.Win32,
            WindowSystem.X11 => SurfacePlatform.X11,
            WindowSystem.Wayland => SurfacePlatform.Wayland,
            WindowSystem.Cocoa => SurfacePlatform.Cocoa,
            _ => SurfacePlatform.Unknown,
        };

        if (!Backend!.CreateSurface(native.Window, native.Display, platform)
            .TryGetValue(out ISurface? surface))
        {
            Console.Error.WriteLine("SampleApp: the surface could not be created");
            return ErrorCode.Unknown;
        }

        Surface = surface;
        return Result.Ok;
    }

    private Result CreateDevice()
    {
        ReadOnlySpan<IAdapter> adapters = Backend!.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            Console.Error.WriteLine("SampleApp: no adapters");
            return ErrorCode.Unknown;
        }

        // The backend ranks them, so the first is the best available GPU.
        IAdapter adapter = adapters[0];

        AdapterInfo info = new AdapterInfo();
        adapter.GetInfo(info);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"SampleApp: backend={m_backendType} adapter={info.Name}"));

        DeviceDesc desc = new DeviceDesc
        {
            GraphicsQueueCount = 1,
            ComputeQueueCount = ComputeQueueCount,
            TransferQueueCount = TransferQueueCount,
            RequiredFeatures = RequiredFeatures,
        };

        if (!adapter.CreateDevice(desc).TryGetValue(out IDevice? device))
        {
            Console.Error.WriteLine("SampleApp: the device could not be created");
            return ErrorCode.Unknown;
        }

        Device = device;

        GraphicsQueue = Device.GetQueue(QueueType.Graphics);
        if (GraphicsQueue == null)
        {
            Console.Error.WriteLine("SampleApp: the device has no graphics queue");
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private Result CreateSwapChain()
    {
        SwapChainDesc desc = new SwapChainDesc
        {
            Width = Width,
            Height = Height,
            Format = SwapChainFormat,
            PresentMode = PresentMode,
            BufferCount = BufferCount,
            Label = "main",
        };

        if (!Device!.CreateSwapChain(Surface!, desc).TryGetValue(out ISwapChain? swapChain))
        {
            Console.Error.WriteLine("SampleApp: the swap chain could not be created");
            return ErrorCode.Unknown;
        }

        SwapChain = swapChain;
        return Result.Ok;
    }

    /// A screenshot recorded this frame: once the GPU has run it (a one off, so wait for all),
    /// map, write, and honour --screenshot-exit.
    private void FinishScreenshot()
    {
        if (!m_screenshot.Recorded)
        {
            return;
        }

        Device!.WaitIdle();
        Imaging.Image written = new Imaging.Image();
        if (m_screenshot.Complete(Device, written).IsOk)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"SampleApp: screenshot written to {m_screenshot.Path}"));
        }

        if (m_screenshotExitPending)
        {
            Exit();
        }
    }

    private void MainLoop()
    {
        Running = true;

        Stopwatch clock = Stopwatch.StartNew();
        double lastSeconds = 0.0;

        while (Running && Shell!.IsRunning)
        {
            Shell.ProcessEvents();

            double nowSeconds = clock.Elapsed.TotalSeconds;
            DeltaTime = (float)(nowSeconds - lastSeconds);
            lastSeconds = nowSeconds;
            TotalTime += DeltaTime;

            // A minimised window has no extent, so there is nothing to render into and a swap
            // chain cannot even be rebuilt for it.
            if (!Window!.IsMinimized)
            {
                CheckAndResize();
                IKeyboard? keyboard = Shell.Input?.Keyboard;
                if ((keyboard != null) && keyboard.IsKeyPressed(KeyCode.F12))
                {
                    RequestScreenshot();
                }

                OnRender();
                FinishScreenshot();

                m_framesRendered++;
                if ((m_frameLimit > 0) && (m_framesRendered >= m_frameLimit))
                {
                    Running = false;
                }
            }
        }
    }

    /// Resize is POLLED rather than driven by an event, so a sample needs no event handler of its
    /// own and a window manager that resizes without telling us still works.
    private void CheckAndResize()
    {
        uint width = Window!.Width;
        uint height = Window.Height;
        if ((width == 0) || (height == 0))
        {
            return;
        }

        if ((width == Width) && (height == Height))
        {
            return;
        }

        Width = width;
        Height = height;

        // The old back buffers may still be in flight, and resizing frees them.
        Device!.WaitIdle();
        _ = SwapChain!.Resize(Width, Height);
        OnResize(Width, Height);
    }

    private void Shutdown()
    {
        // Everything below is destroyed while the GPU may still be using it, so the device is
        // drained first.
        Device?.WaitIdle();

        OnShutdown();
        m_shaders.Close();
        if (Device != null)
        {
            m_screenshot.Release(Device);
        }

        if (SwapChain != null)
        {
            ISwapChain? swapChain = SwapChain;
            Device!.DestroySwapChain(ref swapChain);
            SwapChain = null;
        }

        if (Surface != null)
        {
            ISurface? surface = Surface;
            Device!.DestroySurface(ref surface);
            Surface = null;
        }

        if (Device != null)
        {
            Device.Destroy();
            Device = null;
        }

        // The validation wrapper borrowed the real backend, so the wrapper goes and the real one
        // is destroyed.
        if ((Backend != null) && !ReferenceEquals(Backend, m_innerBackend))
        {
            (Backend as IDisposable)?.Dispose();
        }

        Backend = null;
        if (m_innerBackend != null)
        {
            m_innerBackend.Destroy();
            (m_innerBackend as IDisposable)?.Dispose();
            m_innerBackend = null;
        }

        if (Shell != null)
        {
            Shell.Dispose();
            Shell = null;
            Window = null;
        }
    }
}
