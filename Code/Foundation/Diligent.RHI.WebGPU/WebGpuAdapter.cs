using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// One WebGPU adapter: what it is, what it can do, and the device made from it.
///
/// BORROWS its backend, which outlives every adapter on it.
public sealed unsafe class WebGpuAdapter : IAdapter
{
    private readonly WebGpuBackend m_backend;
    private WGPUAdapter* m_handle;

    /// OWNED. Torn down FIRST in Destroy, so a device releases its wgpu handle while the
    /// adapter that made it is still alive.
    private readonly List<WebGpuDevice> m_devices = [];

    public WGPUAdapter* Handle => m_handle;

    public WebGpuBackend Backend => m_backend;

    /// TAKES the handle. Releasing it is this object's job.
    /// THE DEVICE THIS ADAPTER STANDS FOR, when the page made it and the engine adopted it.
    /// Null for an adapter the engine requested itself, which is every desktop one.
    private readonly WGPUDevice* m_adopted;

    /// Whether this adapter is standing in for a device the page already made. Such an adapter
    /// has NO WGPUAdapter handle: the C API can answer a device's adapter INFO
    /// (wgpuDeviceGetAdapterInfo) but hands out no adapter object, so every query here goes to
    /// the device instead and CreateDevice hands the device over rather than requesting one.
    public bool IsAdopted => m_adopted != null;

    public WebGpuAdapter(WebGpuBackend backend, WGPUAdapter* handle)
    {
        m_backend = backend;
        m_handle = handle;
    }

    /// Wraps the device the page made, with no request and no pump.
    ///
    /// NO DEVICE LOST ROUTE AND NO UNCAPTURED ERROR CALLBACK are installed, where a requested
    /// device gets both in its descriptor: both are set when a device is CREATED, and this one
    /// was created in JavaScript. The page installs them there instead, on the GPUDevice it
    /// awaited, which is the only place they can be set for an adopted device.
    private Result<IDevice> AdoptDevice()
    {
        // The adapter handle is null here and the device wrapper takes it as such: it uses one
        // only to ask a surface for its capabilities, which already falls back to the engine's
        // default format when the query cannot be answered. See WebGpuSwapChain's
        // PreferredBaseFormat, and the note in PORT_STATUS about asking the page for
        // navigator.gpu.getPreferredCanvasFormat instead.
        WebGpuDevice wrapper = new WebGpuDevice(m_backend.Instance, null, m_adopted);
        m_devices.Add(wrapper);
        return Result<IDevice>.Ok(wrapper);
    }

    /// An adapter standing for an adopted device. See IsAdopted.
    public WebGpuAdapter(WebGpuBackend backend, WGPUDevice* adopted)
    {
        m_backend = backend;
        m_handle = null;
        m_adopted = adopted;
    }

    /// Which wgpu backend this adapter belongs to.
    ///
    /// ONE physical GPU appears once per backend, so this is what tells two entries for the
    /// same card apart. The backend orders on it; see WebGpuBackend.EnumerateNow.
    public WGPUBackendType WgpuBackendType()
    {
        WGPUAdapterInfo info = new WGPUAdapterInfo();
        ReadAdapterInfo(&info);
        WGPUBackendType type = info.backendType;
        WgpuNative.wgpuAdapterInfoFreeMembers(info);
        return type;
    }

    /// The adapter info, from whichever object this adapter has: an adopted device answers it
    /// through wgpuDeviceGetAdapterInfo, there being no adapter object to ask.
    private void ReadAdapterInfo(WGPUAdapterInfo* outInfo)
    {
        if (m_adopted != null)
        {
            _ = WgpuNative.wgpuDeviceGetAdapterInfo(m_adopted, outInfo);
            return;
        }

        _ = WgpuNative.wgpuAdapterGetInfo(m_handle, outInfo);
    }

    public void GetInfo(AdapterInfo outInfo)
    {
        WGPUAdapterInfo info = new WGPUAdapterInfo();
        ReadAdapterInfo(&info);

        // The strings belong to wgpu until FreeMembers, so the name is COPIED out before that
        // runs rather than referenced.
        outInfo.Name = Spell(info.device);
        outInfo.VendorId = info.vendorID;
        outInfo.DeviceId = info.deviceID;

        outInfo.Type = info.adapterType switch
        {
            WGPUAdapterType.WGPUAdapterType_DiscreteGPU => AdapterType.DiscreteGpu,
            WGPUAdapterType.WGPUAdapterType_IntegratedGPU => AdapterType.IntegratedGpu,
            WGPUAdapterType.WGPUAdapterType_CPU => AdapterType.Cpu,
            _ => AdapterType.Unknown,
        };

        WgpuNative.wgpuAdapterInfoFreeMembers(info);

        WGPULimits limits = new WGPULimits();
        WGPUStatus limitStatus = (m_adopted != null)
            ? WgpuNative.wgpuDeviceGetLimits(m_adopted, &limits)
            : WgpuNative.wgpuAdapterGetLimits(m_handle, &limits);
        if (limitStatus == WGPUStatus.WGPUStatus_Success)
        {
            outInfo.SupportedFeatures.MaxBindGroups = limits.maxBindGroups;

            // WebGPU has no single "bindings per group" limit; the sampled texture count is
            // the one that actually binds first in practice.
            outInfo.SupportedFeatures.MaxBindingsPerGroup =
                limits.maxSampledTexturesPerShaderStage;
            outInfo.SupportedFeatures.MaxTextureDimension2D = limits.maxTextureDimension2D;
            outInfo.SupportedFeatures.MaxTextureArrayLayers = limits.maxTextureArrayLayers;
            outInfo.SupportedFeatures.MaxComputeWorkgroupSizeX =
                limits.maxComputeWorkgroupSizeX;
            outInfo.SupportedFeatures.MaxComputeWorkgroupSizeY =
                limits.maxComputeWorkgroupSizeY;
            outInfo.SupportedFeatures.MaxComputeWorkgroupSizeZ =
                limits.maxComputeWorkgroupSizeZ;
            outInfo.SupportedFeatures.MaxComputeWorkgroupsPerDimension =
                limits.maxComputeWorkgroupsPerDimension;
            outInfo.SupportedFeatures.MinUniformBufferOffsetAlignment =
                limits.minUniformBufferOffsetAlignment;
            outInfo.SupportedFeatures.MinStorageBufferOffsetAlignment =
                limits.minStorageBufferOffsetAlignment;
            outInfo.SupportedFeatures.MaxBufferSize = limits.maxBufferSize;
        }

        WGPUSupportedFeatures features = new WGPUSupportedFeatures();
        if (m_adopted != null)
        {
            WgpuNative.wgpuDeviceGetFeatures(m_adopted, &features);
        }
        else
        {
            WgpuNative.wgpuAdapterGetFeatures(m_handle, &features);
        }
        for (nuint i = 0; i < features.featureCount; i++)
        {
            switch (features.features[i])
            {
                case WGPUFeatureName.WGPUFeatureName_TimestampQuery:
                    outInfo.SupportedFeatures.TimestampQueries = true;
                    break;

                case WGPUFeatureName.WGPUFeatureName_TextureCompressionBC:
                    outInfo.SupportedFeatures.TextureCompressionBC = true;
                    break;

                case WGPUFeatureName.WGPUFeatureName_TextureCompressionASTC:
                    outInfo.SupportedFeatures.TextureCompressionASTC = true;
                    break;

                case WGPUFeatureName.WGPUFeatureName_DepthClipControl:
                    outInfo.SupportedFeatures.DepthClamp = true;
                    break;

                default:
                    break;
            }
        }

        WgpuNative.wgpuSupportedFeaturesFreeMembers(features);

        // Not probed, because WebGPU guarantees them. Per attachment blend state is in the
        // spec, and occlusion works through the pass begin declaration rather than through a
        // feature. Push constants are decided at device creation, which is where
        // MaxPushConstantSize gets stamped.
        outInfo.SupportedFeatures.IndependentBlend = true;
        outInfo.SupportedFeatures.OcclusionQueries = true;
    }

    public Result<IDevice> CreateDevice(DeviceDesc desc)
    {
        // AN ADOPTED DEVICE IS ALREADY MADE, so there is nothing to request and nothing to pump:
        // the page awaited it and the features it carries are the ones the page asked for. The
        // desc is therefore not a request here but a description of what arrived, which is why
        // nothing below it runs. See IsAdopted, and WebGpuApi.TryGetPreinitializedDevice for why
        // the web cannot do this any other way.
        if (m_adopted != null)
        {
            return AdoptDevice();
        }

        // The wrapper does not exist until the request completes, so loss routes through a
        // record the callback fills lazily. The device adopts it and drops it at Destroy.
        WebGpuDeviceLostRoute lostRoute = new WebGpuDeviceLostRoute();

        List<WGPUFeatureName> required = [];
        AdapterInfo info = new AdapterInfo();
        GetInfo(info);

        // Enable what the adapter HAS, the way the Vulkan backend does. Callers gate on the
        // device's features, not on what was asked for.
        if (info.SupportedFeatures.TimestampQueries)
        {
            required.Add(WGPUFeatureName.WGPUFeatureName_TimestampQuery);
        }

        if (info.SupportedFeatures.TextureCompressionBC)
        {
            required.Add(WGPUFeatureName.WGPUFeatureName_TextureCompressionBC);
        }

        // ASTC is the mobile web compressed family. A desktop browser usually exposes only
        // BC, a mobile one only ASTC, so whichever the adapter has is what gets asked for.
        if (info.SupportedFeatures.TextureCompressionASTC)
        {
            required.Add(WGPUFeatureName.WGPUFeatureName_TextureCompressionASTC);
        }

        if (info.SupportedFeatures.DepthClamp)
        {
            required.Add(WGPUFeatureName.WGPUFeatureName_DepthClipControl);
        }

        // Push constants are WebGPU IMMEDIATES, a wgpu-native feature today, though the field
        // is in the STANDARD pipeline layout descriptor, so browsers will follow. The feature
        // ENUM is native only; Dawn has no immediates path, so web routes SetPushConstants
        // through the uniform buffer emulation. Fully functional, just not immediates.
        bool immediatesSupported = false;
        bool encoderTimestampsEnabled = false;
        if (!OperatingSystem.IsBrowser())
        {
            WGPUFeatureName immediates =
                (WGPUFeatureName)WGPUNativeFeature.WGPUNativeFeature_Immediates;
            immediatesSupported = WgpuNative.wgpuAdapterHasFeature(m_handle, immediates) != 0;
            if (immediatesSupported)
            {
                required.Add(immediates);
            }

            // 32 bit float textures are non filterable in core WebGPU, and the renderer
            // linear samples HDR sky and IBL sources, so filtering goes on where it is
            // available.
            bool f32Filter = WgpuNative.wgpuAdapterHasFeature(m_handle,
                WGPUFeatureName.WGPUFeatureName_Float32Filterable) != 0;
            if (f32Filter)
            {
                required.Add(WGPUFeatureName.WGPUFeatureName_Float32Filterable);
            }

            string state = f32Filter ? "ENABLED" : "MISSING (rgba32f linear-sample will fail)";
            GlobalLogger.Log(LogLevel.Information, $"[webgpu] float32-filterable {state}");

            // Encoder level WriteTimestamp, the RHI's ICommandEncoder.WriteTimestamp, which
            // the GPU graph profiler uses, is a SEPARATE wgpu feature from pass boundary
            // timestamps. The enum is wgpu-native only, so a browser never has it.
            WGPUFeatureName encoderTimestamps = (WGPUFeatureName)WGPUNativeFeature
                .WGPUNativeFeature_TimestampQueryInsideEncoders;
            if (info.SupportedFeatures.TimestampQueries
                && (WgpuNative.wgpuAdapterHasFeature(m_handle, encoderTimestamps) != 0))
            {
                required.Add(encoderTimestamps);
                encoderTimestampsEnabled = true;
            }
        }

        // The adapter's OWN limits are requested wholesale, which is always legal and unlocks
        // the real texture size and buffer ceilings. The immediates budget is the RHI's 128
        // byte push constant contract.
        WGPULimits adapterLimits = new WGPULimits();
        WGPULimits requiredLimits = new WGPULimits();
        bool haveLimits = WgpuNative.wgpuAdapterGetLimits(m_handle, &adapterLimits)
            == WGPUStatus.WGPUStatus_Success;
        if (haveLimits)
        {
            // Adapter supported values are always legal.
            requiredLimits = adapterLimits;
            if (immediatesSupported && (requiredLimits.maxImmediateSize < 128)
                && (adapterLimits.maxImmediateSize >= 128))
            {
                requiredLimits.maxImmediateSize = 128;
            }
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUDevice* device = null;
        WebGpuPendingDeviceRequest request = new WebGpuPendingDeviceRequest();
        GCHandle requestHandle = GCHandle.Alloc(request);
        GCHandle routeHandle = GCHandle.Alloc(lostRoute);

        WGPUFeatureName[] features = required.ToArray();
        fixed (WGPUFeatureName* first = features)
        {
            WGPUDeviceDescriptor deviceDesc = new WGPUDeviceDescriptor
            {
                label = label.View,
                requiredFeatureCount = (nuint)features.Length,
                requiredFeatures = first,
            };

            if (haveLimits)
            {
                deviceDesc.requiredLimits = &requiredLimits;
            }

            deviceDesc.deviceLostCallbackInfo.mode = WebGpuApi.CallbackMode;
            deviceDesc.deviceLostCallbackInfo.callback = &OnDeviceLost;
            deviceDesc.deviceLostCallbackInfo.userdata1 =
                (void*)GCHandle.ToIntPtr(routeHandle);

            deviceDesc.uncapturedErrorCallbackInfo.callback = &OnUncapturedError;

            // A HEAP record that orphans on timeout, which is the same pattern the fence
            // uses: a stack one would leave the still registered callback writing through a
            // dead frame if the pump gives up before the request resolves.
            WGPURequestDeviceCallbackInfo callback = new WGPURequestDeviceCallbackInfo
            {
                mode = WebGpuApi.CallbackMode,
                callback = &OnDeviceRequested,
                userdata1 = (void*)GCHandle.ToIntPtr(requestHandle),
            };

            WgpuNative.wgpuAdapterRequestDevice(m_handle, &deviceDesc, callback);

            bool done = request.Done;
            _ = WebGpuApi.PumpUntil(m_backend.Instance, ref done);

            if (!request.Done)
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"[webgpu] RequestDevice callback did not fire (pump timed out)");

                // The callback owns the record now.
                request.Orphaned = true;
            }
            else
            {
                device = request.Device;
                requestHandle.Free();
            }
        }

        if (device == null)
        {
            routeHandle.Free();
            return Result<IDevice>.Fail(ErrorCode.Unknown);
        }

        WebGpuDevice wrapper = new WebGpuDevice(m_backend.Instance, m_handle, device);
        DeviceFeatures deviceFeatures = info.SupportedFeatures;

        // SetPushConstants works EITHER way, native immediates or the uniform buffer
        // emulation, so the budget is always advertised. Reporting zero under emulation would
        // make a capability checking caller disable the very paths the emulator exists to
        // serve.
        deviceFeatures.MaxPushConstantSize = 128;

        // The RHI's timestamp feature is ICommandEncoder.WriteTimestamp, which needs the in
        // encoder feature: a browser's TimestampQuery alone writes nothing there.
        deviceFeatures.TimestampQueries = encoderTimestampsEnabled;
        wrapper.SetFeatures(deviceFeatures);
        wrapper.SetImmediatesSupported(immediatesSupported);

        lostRoute.Device = wrapper;
        wrapper.AdoptLostRoute(lostRoute, routeHandle);

        m_devices.Add(wrapper);
        return Result<IDevice>.Ok(wrapper);
    }

    /// Releases every device made from this adapter, then the adapter, where Beef had a
    /// destructor. The devices go FIRST, so each releases its wgpu handle while the adapter
    /// that made it is still alive.
    public void Destroy()
    {
        foreach (WebGpuDevice device in m_devices)
        {
            device.Destroy();
        }

        m_devices.Clear();

        if (m_handle != null)
        {
            WgpuNative.wgpuAdapterRelease(m_handle);
            m_handle = null;
        }
    }

    /// A wgpu string view as a managed string. The bytes are wgpu's and may go at the next
    /// FreeMembers, so this COPIES.
    internal static string Spell(WGPUStringView view) =>
        (view.data == null)
            ? string.Empty
            : System.Text.Encoding.UTF8.GetString(view.data, (int)view.length);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDeviceLost(WGPUDevice** device, WGPUDeviceLostReason reason,
        WGPUStringView message, void* userdata1, void* userdata2)
    {
        if (reason == WGPUDeviceLostReason.WGPUDeviceLostReason_Destroyed)
        {
            // An orderly teardown is not a loss.
            return;
        }

        WebGpuDeviceLostRoute route =
            (WebGpuDeviceLostRoute)GCHandle.FromIntPtr((nint)userdata1).Target!;
        route.Device?.MarkLost();

        // Console, not GlobalLogger, and for the same reason the Vulkan backend writes its
        // validation messages there: a device error nobody sees is the worst case.
        // GlobalLogger has no console sink in a sample, so an uncaptured error vanished and a
        // bind group that failed to build only showed up much later, as an "invalid BindGroup"
        // abort inside an unrelated call.
        Console.Error.WriteLine($"[webgpu] device LOST (reason {reason}): {Spell(message)}");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnUncapturedError(WGPUDevice** device, WGPUErrorType errorType,
        WGPUStringView message, void* userdata1, void* userdata2)
    {
        WebGpuDiagnostics.RecordUncapturedError();
        Console.Error.WriteLine(
            $"[webgpu] uncaptured error (type {errorType}): {Spell(message)}");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDeviceRequested(WGPURequestDeviceStatus status, WGPUDevice* created,
        WGPUStringView message, void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        WebGpuPendingDeviceRequest request = (WebGpuPendingDeviceRequest)handle.Target!;

        if (request.Orphaned)
        {
            if ((status == WGPURequestDeviceStatus.WGPURequestDeviceStatus_Success)
                && (created != null))
            {
                // Nobody else will.
                WgpuNative.wgpuDeviceRelease(created);
            }

            handle.Free();
            return;
        }

        if (status == WGPURequestDeviceStatus.WGPURequestDeviceStatus_Success)
        {
            request.Device = created;
        }
        else
        {
            GlobalLogger.Log(LogLevel.Error,
                $"[webgpu] RequestDevice failed: {Spell(message)}");
        }

        request.Done = true;
    }
}
