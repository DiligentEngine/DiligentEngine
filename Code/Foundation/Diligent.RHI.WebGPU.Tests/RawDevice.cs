using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Wgpu;

namespace Diligent.RHI.WebGPU.Tests;

/// A raw wgpu device, bypassing the RHI wrapper.
///
/// Some cases construct a backend object directly (a WebGpuBuffer, a WebGpuBindGroupLayout)
/// because the behaviour they pin is that object's own, and those take the wgpu handle rather
/// than an IDevice. Shared because two suites want it, where the Beef repeated the helper in
/// each: a Beef lambda cannot capture, so its version had nowhere else to live.
internal static unsafe class RawDevice
{
    /// Null when this machine has no usable WebGPU, which every caller treats as a skip. The
    /// CALLER releases what comes back.
    public static WGPUDevice* Request(WebGpuBackend backend)
    {
        if (backend.Initialize().IsError)
        {
            return null;
        }

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return null;
        }

        // A heap record and a GCHandle where Beef passed the addresses of two stack locals,
        // for the reason the backend's own adapter request gives: the callback stays
        // registered after the pump returns, and a write through a dead frame is undefined.
        Pending pending = new Pending();
        GCHandle handle = GCHandle.Alloc(pending);

        WGPURequestDeviceCallbackInfo callback = new WGPURequestDeviceCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnDevice,
            userdata1 = (void*)GCHandle.ToIntPtr(handle),
        };

        WGPUDeviceDescriptor desc = new WGPUDeviceDescriptor();
        WgpuNative.wgpuAdapterRequestDevice(((WebGpuAdapter)adapters[0]).Handle, &desc,
            callback);

        bool done = pending.Done;
        _ = WebGpuApi.PumpUntil(backend.Instance, ref done);

        if (!pending.Done)
        {
            // The callback owns the record, and releases whatever it is handed.
            pending.Orphaned = true;
            return null;
        }

        nint device = pending.Device;
        handle.Free();
        return (WGPUDevice*)device;
    }

    private sealed class Pending
    {
        public nint Device;

        public bool Done;

        public bool Orphaned;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDevice(WGPURequestDeviceStatus status, WGPUDevice* got,
        WGPUStringView message, void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        Pending pending = (Pending)handle.Target!;
        bool ok = status == WGPURequestDeviceStatus.WGPURequestDeviceStatus_Success;

        if (pending.Orphaned)
        {
            if (ok && (got != null))
            {
                WgpuNative.wgpuDeviceRelease(got);
            }

            handle.Free();
            return;
        }

        pending.Device = ok ? (nint)got : 0;
        pending.Done = true;
    }
}
