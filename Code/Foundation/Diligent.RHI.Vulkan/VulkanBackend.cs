using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// The Vulkan instance, its adapters, and the surfaces made from native windows.
public sealed unsafe class VulkanBackend : IBackend
{
    private VkInstance m_instance;
    private VkDebugUtilsMessengerEXT m_debugMessenger;
    private bool m_validationEnabled;
    private bool m_initialized;

    private readonly List<VulkanAdapter> m_adapters = [];
    private readonly List<IAdapter> m_adapterHandles = [];
    private readonly List<VulkanSurface> m_surfaces = [];

    /// The adapters as the span EnumerateAdapters hands back; see there.
    private IAdapter[] m_adapterArray = [];

    /// Which Linux surface extensions the instance actually enabled. Both are usually
    /// present, and which one a window needs is not known until it exists.
    private bool m_hasXlib;
    private bool m_hasWayland;

    /// Whether the instance enabled VK_EXT_debug_utils, and so whether the command label
    /// entry points resolved to anything.
    ///
    /// STATIC because the binding's entry points are: they are resolved once for the process, so
    /// what a caller needs to know is whether THOSE are live, not which backend object it
    /// came through.
    private static bool s_debugUtilsEnabled;

    /// Every validation ERROR the messenger has seen, process wide: the messenger is per
    /// backend but the count is one, so a test can snapshot it around a frame and fail on a
    /// stage interface or layout mistake the driver itself tolerates.
    private static int s_validationErrorCount;

    public static bool DebugUtilsEnabled => s_debugUtilsEnabled;

    /// The count so far, nought where validation is off or the layer is not installed.
    public static int ValidationErrorCount => Volatile.Read(ref s_validationErrorCount);

    public bool IsInitialized => m_initialized;

    public VkInstance Instance => m_instance;

    public Result Initialize(bool enableValidation)
    {
        // The Beef asked `VulkanNative.Initialize()` whether the loader was there. The binding
        // here loads it from a static constructor instead, which THROWS when there is no
        // Vulkan on the machine, so the question is asked by running that constructor inside a
        // try: a machine without a driver has to come back as an error a caller can fall back
        // from, not as an exception out of the first command called. The failure is sticky, the
        // type staying broken for the process, which is the same thing the Beef's flag meant.
        try
        {
            RuntimeHelpers.RunClassConstructor(typeof(VulkanNative).TypeHandle);
        }
        catch (Exception e)
        {
            Log($"VulkanBackend: the Vulkan loader could not be loaded ({e.Message})");
            return ErrorCode.Unknown;
        }

        // Validation asked for where its layer is not installed (a phone, a machine without
        // the SDK): run without it rather than fail to make an instance at all.
        bool validation = enableValidation;
        if (validation && !HasValidationLayer())
        {
            Log("[Vulkan] validation was asked for, but VK_LAYER_KHRONOS_validation is not "
                + "installed: running without it");
            validation = false;
        }

        m_validationEnabled = validation;

        // Announced so a perf run can confirm the layers are off: the layer validates every
        // command, and a profile taken with it on measures the layer rather than the engine.
        if (validation)
        {
            Log("[Vulkan] validation layers: ENABLED - this build has device validation "
                + "enabled, which is known to be slow. For real numbers use a build with "
                + "device validation disabled (Release, or --no-gpu-validation).");
        }
        else
        {
            Log("[Vulkan] validation layers: DISABLED");
        }

        using VulkanStrings.Utf8 applicationName = new VulkanStrings.Utf8("Diligent");
        using VulkanStrings.Utf8List extensions = new VulkanStrings.Utf8List();
        using VulkanStrings.Utf8List layers = new VulkanStrings.Utf8List();

        extensions.Add(VulkanNative.VK_KHR_SURFACE_EXTENSION_NAME);

        // Chosen at RUN time, not by a compile time symbol: one assembly runs on all of them
        // (PORT_STATUS, the host platform tag row). Android is asked BEFORE Linux, a .NET
        // Android build being a Linux one too.
        if (OperatingSystem.IsWindows())
        {
            extensions.Add(VulkanNative.VK_KHR_WIN32_SURFACE_EXTENSION_NAME);
        }
        else if (OperatingSystem.IsAndroid())
        {
            // Every Android loader with Vulkan has it: the platform's one window surface.
            extensions.Add(VulkanNative.VK_KHR_ANDROID_SURFACE_EXTENSION_NAME);
        }
        else if (OperatingSystem.IsLinux())
        {
            // Asked for rather than assumed: enabling an extension the loader does not have
            // fails instance creation outright, and a machine may have only one of these.
            if (!ProbeSurfaceExtensions(extensions))
            {
                return ErrorCode.Unknown;
            }
        }

        // Anywhere else there is no window surface yet: the instance is made without one, and
        // CreateSurface refuses.

        // ASKED FOR rather than tied to validation. The debug label calls are made
        // UNCONDITIONALLY by the render graph, once per pass, and the loader only resolves
        // their entry points when the extension is enabled: leaving it off validation
        // builds left every one of those calls pointing at null, which is a crash on the
        // first pass of the first frame on the SHIPPING path. It is also what a frame
        // capture reads the pass names out of, which nobody wants only in a validation
        // build.
        if (ProbeDebugUtils())
        {
            extensions.Add("VK_EXT_debug_utils");
        }

        if (validation)
        {
            layers.Add("VK_LAYER_KHRONOS_validation");
        }

        VkApplicationInfo appInfo = new VkApplicationInfo();
        appInfo.pApplicationName = applicationName.Pointer;
        appInfo.applicationVersion = VulkanNative.VK_MAKE_API_VERSION(0, 1, 0, 0);
        appInfo.pEngineName = applicationName.Pointer;
        appInfo.engineVersion = VulkanNative.VK_MAKE_API_VERSION(0, 1, 0, 0);
        appInfo.apiVersion = VulkanNative.VK_API_VERSION_1_3;

        VkInstanceCreateInfo createInfo = new VkInstanceCreateInfo();
        createInfo.pApplicationInfo = &appInfo;
        createInfo.enabledExtensionCount = (uint)extensions.Count;
        createInfo.ppEnabledExtensionNames = extensions.Pointers();
        createInfo.enabledLayerCount = (uint)layers.Count;
        createInfo.ppEnabledLayerNames = layers.Pointers();

        VkInstance instance;
        VkResult result = VulkanNative.vkCreateInstance(&createInfo, null, &instance);
        if (result != VkResult.VK_SUCCESS)
        {
            Log($"VulkanBackend: vkCreateInstance failed ({result})");
            return ErrorCode.Unknown;
        }

        m_instance = instance;

        // The second loader pass, and the one that matters. Only the core entry points are in
        // the library's export table: measured on a Windows machine, 597 of the 862 commands
        // are not, the debug utils calls and all of ray tracing and mesh shaders among them. An
        // extension entry point comes from vkGetInstanceProcAddr, which needs the instance that
        // now exists. This one call is the Beef's LoadInstanceFunctions and
        // LoadPostInstanceFunctions together.
        //
        // A failure to resolve an OPTIONAL function is not fatal: the driver may legitimately
        // lack one, and the call site checks. What the pass leaves unresolved is in
        // NativeLib.Missing, which is this binding's answer to the Beef's per command error.
        VulkanNative.LoadFunctionPointers(m_instance);

        if (validation)
        {
            SetupDebugMessenger();
        }

        EnumeratePhysicalDevices();

        m_initialized = true;
        return Result.Ok;
    }

    /// Whether VK_LAYER_KHRONOS_validation is installed.
    private static bool HasValidationLayer()
    {
        uint layerCount = 0;
        VulkanNative.vkEnumerateInstanceLayerProperties(&layerCount, null);
        if (layerCount == 0)
        {
            return false;
        }

        VkLayerProperties[] available = new VkLayerProperties[layerCount];
        fixed (VkLayerProperties* properties = available)
        {
            VulkanNative.vkEnumerateInstanceLayerProperties(&layerCount, properties);
        }

        for (uint i = 0; i < layerCount; i++)
        {
            fixed (byte* name = available[(int)i].layerName)
            {
                if (VulkanStrings.FromFixed(name) == "VK_LAYER_KHRONOS_validation")
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// Whether the loader has the debug utils extension at all. Enabling one it does not
    /// have fails instance creation outright, so this is asked rather than assumed, exactly
    /// as the surface extensions are.
    private static bool ProbeDebugUtils()
    {
        foreach (string name in InstanceExtensionNames())
        {
            if (name == "VK_EXT_debug_utils")
            {
                s_debugUtilsEnabled = true;
                return true;
            }
        }

        return false;
    }

    /// Enables whichever Linux window system extensions the loader actually has.
    ///
    /// Both are enabled when both are present, because the surface type is not decided
    /// until a window exists: a shell may hand back a Wayland surface even where X11 is
    /// also available.
    private bool ProbeSurfaceExtensions(VulkanStrings.Utf8List extensions)
    {
        foreach (string name in InstanceExtensionNames())
        {
            if (name == "VK_KHR_xlib_surface")
            {
                m_hasXlib = true;
            }
            else if (name == "VK_KHR_wayland_surface")
            {
                m_hasWayland = true;
            }
        }

        if (m_hasXlib)
        {
            extensions.Add(VulkanNative.VK_KHR_XLIB_SURFACE_EXTENSION_NAME);
        }

        if (m_hasWayland)
        {
            extensions.Add(VulkanNative.VK_KHR_WAYLAND_SURFACE_EXTENSION_NAME);
        }

        if (!m_hasXlib && !m_hasWayland)
        {
            Log("VulkanBackend: no surface extension available, needing xlib or wayland");
            return false;
        }

        return true;
    }

    /// The instance extension names the loader offers.
    ///
    /// One place, where the Beef enumerated them separately in each of its two probes. Both
    /// probes run before the instance exists and read the same list.
    private static List<string> InstanceExtensionNames()
    {
        List<string> names = [];

        uint count = 0;
        VulkanNative.vkEnumerateInstanceExtensionProperties(null, &count, null);
        if (count == 0)
        {
            return names;
        }

        VkExtensionProperties[] available = new VkExtensionProperties[count];
        fixed (VkExtensionProperties* properties = available)
        {
            VulkanNative.vkEnumerateInstanceExtensionProperties(null, &count, properties);
        }

        for (uint i = 0; i < count; i++)
        {
            fixed (byte* name = available[(int)i].extensionName)
            {
                names.Add(VulkanStrings.FromFixed(name));
            }
        }

        return names;
    }

    /// The Beef handed back its own adapter list directly, as a span over the list's storage.
    /// `EnumerateAdapters` is allowed to allocate nothing per call, so the array is built ONCE
    /// when the devices are enumerated and the span is over that.
    public ReadOnlySpan<IAdapter> EnumerateAdapters() => m_adapterArray;

    public Result<ISurface> CreateSurface(nint windowHandle, nint displayHandle,
        SurfacePlatform platform = SurfacePlatform.Unknown)
    {
        if (windowHandle == 0)
        {
            Log("VulkanBackend: the window handle is null");
            return ErrorCode.Unknown;
        }

        VkSurfaceKHR surface = VkSurfaceKHR.Null;
        VkResult result = VkResult.VK_ERROR_INITIALIZATION_FAILED;

        if (OperatingSystem.IsWindows())
        {
            VkWin32SurfaceCreateInfoKHR createInfo = new VkWin32SurfaceCreateInfoKHR();
            createInfo.hinstance = IntPtr.Zero;
            createInfo.hwnd = windowHandle;
            result = VulkanNative.vkCreateWin32SurfaceKHR(m_instance, &createInfo, null,
                &surface);
        }
        else if (OperatingSystem.IsAndroid())
        {
            // The ANativeWindow the shell holds for the app's surface; there is no display.
            VkAndroidSurfaceCreateInfoKHR createInfo = new VkAndroidSurfaceCreateInfoKHR();
            createInfo.window = windowHandle;
            result = VulkanNative.vkCreateAndroidSurfaceKHR(m_instance, &createInfo, null,
                &surface);
        }
        else if (OperatingSystem.IsLinux())
        {
            // The platform the SHELL reports is authoritative, because it is the video driver
            // that actually made the window. Handing an X11 Display to the Wayland entry point
            // dereferences a pointer that is not a wl_display and segfaults inside the driver,
            // which is the classic crash from forcing X11 under a Wayland session. Only when
            // the caller says Unknown is the environment guessed at.
            SurfacePlatform effective = platform;
            if (effective == SurfacePlatform.Unknown)
            {
                string? waylandDisplay =
                    Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
                bool hasWaylandDisplay = !string.IsNullOrEmpty(waylandDisplay);
                effective = (m_hasWayland && hasWaylandDisplay)
                    ? SurfacePlatform.Wayland
                    : SurfacePlatform.X11;
            }

            if ((effective == SurfacePlatform.Wayland) && m_hasWayland)
            {
                VkWaylandSurfaceCreateInfoKHR createInfo =
                    new VkWaylandSurfaceCreateInfoKHR();
                createInfo.display = displayHandle;
                createInfo.surface = windowHandle;
                result = VulkanNative.vkCreateWaylandSurfaceKHR(m_instance, &createInfo, null,
                    &surface);
            }
            else if ((effective == SurfacePlatform.X11) && m_hasXlib)
            {
                VkXlibSurfaceCreateInfoKHR createInfo = new VkXlibSurfaceCreateInfoKHR();
                createInfo.dpy = displayHandle;
                createInfo.window = windowHandle;
                result = VulkanNative.vkCreateXlibSurfaceKHR(m_instance, &createInfo, null,
                    &surface);
            }
        }
        else
        {
            // No window surface here yet: the failure below says so.
            Log("VulkanBackend: window surfaces are not supported on this platform");
        }

        if (result != VkResult.VK_SUCCESS)
        {
            Log($"VulkanBackend: surface creation failed ({result})");
            return ErrorCode.Unknown;
        }

        VulkanSurface wrapper = new VulkanSurface(surface, m_instance);
        m_surfaces.Add(wrapper);
        return wrapper;
    }

    public void Destroy()
    {
        foreach (VulkanSurface surface in m_surfaces)
        {
            surface.Destroy();
        }

        m_surfaces.Clear();

        // The devices the adapters handed out go before the instance they were made from: the
        // Beef's `delete` ran down the owned lists in this order, and a C# finalizer cannot.
        foreach (VulkanAdapter adapter in m_adapters)
        {
            adapter.DestroyDevices();
        }

        m_adapters.Clear();
        m_adapterHandles.Clear();
        m_adapterArray = [];

        if (m_debugMessenger != VkDebugUtilsMessengerEXT.Null)
        {
            VulkanNative.vkDestroyDebugUtilsMessengerEXT(m_instance, m_debugMessenger, null);
            m_debugMessenger = VkDebugUtilsMessengerEXT.Null;
        }

        if (m_instance != VkInstance.Null)
        {
            VulkanNative.vkDestroyInstance(m_instance, null);
            m_instance = VkInstance.Null;
        }

        m_initialized = false;
    }

    /// Every physical device, ordered best GPU first so a caller taking element zero gets
    /// the discrete one where there is one.
    private void EnumeratePhysicalDevices()
    {
        uint count = 0;
        VulkanNative.vkEnumeratePhysicalDevices(m_instance, &count, null);
        if (count == 0)
        {
            return;
        }

        VkPhysicalDevice[] devices = new VkPhysicalDevice[count];
        fixed (VkPhysicalDevice* handles = devices)
        {
            VulkanNative.vkEnumeratePhysicalDevices(m_instance, &count, handles);
        }

        for (uint i = 0; i < count; i++)
        {
            VulkanAdapter adapter = new VulkanAdapter(devices[(int)i], m_instance);
            m_adapters.Add(adapter);
            m_adapterHandles.Add(adapter);
        }

        AdapterSelection.SortByPreference(m_adapterHandles);
        m_adapterArray = m_adapterHandles.ToArray();
    }

    private void SetupDebugMessenger()
    {
        VkDebugUtilsMessengerCreateInfoEXT createInfo =
            new VkDebugUtilsMessengerCreateInfoEXT();
        createInfo.messageSeverity =
            VkDebugUtilsMessageSeverityFlagsEXT.VK_DEBUG_UTILS_MESSAGE_SEVERITY_WARNING_BIT_EXT
            | VkDebugUtilsMessageSeverityFlagsEXT
                .VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT;
        createInfo.messageType =
            VkDebugUtilsMessageTypeFlagsEXT.VK_DEBUG_UTILS_MESSAGE_TYPE_GENERAL_BIT_EXT
            | VkDebugUtilsMessageTypeFlagsEXT.VK_DEBUG_UTILS_MESSAGE_TYPE_VALIDATION_BIT_EXT
            | VkDebugUtilsMessageTypeFlagsEXT.VK_DEBUG_UTILS_MESSAGE_TYPE_PERFORMANCE_BIT_EXT;
        createInfo.pfnUserCallback = (IntPtr)(delegate* unmanaged[Cdecl]<
            VkDebugUtilsMessageSeverityFlagsEXT,
            VkDebugUtilsMessageTypeFlagsEXT,
            VkDebugUtilsMessengerCallbackDataEXT*,
            void*,
            uint>)&DebugCallback;

        VkDebugUtilsMessengerEXT messenger;
        VulkanNative.vkCreateDebugUtilsMessengerEXT(m_instance, &createInfo, null, &messenger);
        m_debugMessenger = messenger;
    }

    /// Prints validation output straight out rather than only through a log sink, because a
    /// swallowed sink defeats the whole point of running with the layers on.
    ///
    /// `[UnmanagedCallersOnly]` where the Beef cast a `function`: the driver calls this from its
    /// own thread, so it has to be a real native entry point with no managed prologue. It
    /// therefore cannot throw across the boundary and cannot be called from managed code at all,
    /// which is why the counter rather than the callback is what a test reads.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static uint DebugCallback(VkDebugUtilsMessageSeverityFlagsEXT severity,
        VkDebugUtilsMessageTypeFlagsEXT types,
        VkDebugUtilsMessengerCallbackDataEXT* data, void* userData)
    {
        if (data != null)
        {
            string message = VulkanStrings.FromFixed(data->pMessage);
            if (severity.HasFlag(VkDebugUtilsMessageSeverityFlagsEXT
                .VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT))
            {
                Interlocked.Increment(ref s_validationErrorCount);
                Console.Error.WriteLine($"[Vulkan ERROR] {message}");
            }
            else if (severity.HasFlag(VkDebugUtilsMessageSeverityFlagsEXT
                .VK_DEBUG_UTILS_MESSAGE_SEVERITY_WARNING_BIT_EXT))
            {
                Console.Error.WriteLine($"[Vulkan WARN] {message}");
            }
        }

        return 0;
    }

    private static void Log(string message) => Console.Error.WriteLine(message);
}

/// Bringing the Vulkan backend up.
public static class VulkanRhi
{
    /// Every validation ERROR the layers have reported in this process, nought where
    /// validation is off or the layer is not installed. A test snapshots it around a frame,
    /// so a stage interface or layout mistake the driver tolerates still fails.
    public static int ValidationErrorCount => VulkanBackend.ValidationErrorCount;

    /// A Vulkan backend, or an error when there is no loader, no surface extension, or no
    /// instance. The CALLER owns what comes back.
    public static Result<IBackend> CreateBackend(bool enableValidation = false)
    {
        VulkanBackend backend = new VulkanBackend();
        if (backend.Initialize(enableValidation).IsError)
        {
            backend.Destroy();
            return ErrorCode.Unknown;
        }

        return backend;
    }
}
