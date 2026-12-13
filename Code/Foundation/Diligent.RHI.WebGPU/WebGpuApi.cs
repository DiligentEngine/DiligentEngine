using System;
using System.Runtime.InteropServices;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// What the backend needs around the raw WebGPU entry points: how a future is waited on, and
/// the two flags the rest of the backend reads.
///
/// No loaded FUNCTION TABLE here: wgpu-Net links the sidecar as an ordinary library, so the
/// entry points ARE the table, and what is left is the part that was never about loading.
///
/// The web half of that story is the NativeOnly class below: a browser has none of the
/// wgpu-native extensions, so every call to one is behind a browser check there.
///
/// THE BROWSER SPLIT IS AT RUN TIME, not compile time. Beef wrote `#if BF_PLATFORM_WASM`, and
/// this port asks `OperatingSystem.IsBrowser()`, which is what Core's DynamicLibrary,
/// SystemPaths and TaskPool already do. One assembly either way, and an entry point a browser
/// does not export is simply never called: .NET resolves a LibraryImport at its first call, so
/// a guarded one is never resolved.
public static unsafe partial class WebGpuApi
{
    /// wgpu-native v29 PANICS inside wgpuInstanceWaitAny with a nonzero timeout, "not
    /// implemented", even though the header advertises TimedWaitAny. So NOTHING here waits on
    /// a future. Every async call asks for AllowProcessEvents delivery and is pumped by the
    /// two loops below. Learned the hard way; do not reintroduce WaitAny.
    public const WGPUCallbackMode CallbackMode = WGPUCallbackMode.WGPUCallbackMode_AllowProcessEvents;

    /// Creation time waits, adapter and device requests, where nothing is on the GPU timeline
    /// and ProcessEvents alone makes progress.
    private const uint CreationSpins = 100000;

    /// GPU completion waits, buffer maps and work done, which need the device polled as well,
    /// and are given more room because they wait on real submitted work.
    private const uint CompletionSpins = 1000000;

    /// True when the instance was created with SPIRV ingestion, the standard instance feature
    /// behind the desktop DXC loop. A browser never has it.
    /// A PROPERTY where Beef had a public static field: a mutable public field is what
    /// CA2211 refuses, and the backend is the only writer.
    public static bool SpirvIngestion { get; set; }

    /// Pumps callback delivery until `done` flips or the guard trips.
    ///
    /// For creation time futures only. A map or a work done callback will NOT arrive from this
    /// loop, because those fire off the device timeline; use PumpUntilDevice.
    public static bool PumpUntil(WGPUInstance* instance, ref bool done)
    {
        for (uint i = 0; (i < CreationSpins) && !done; i++)
        {
            WgpuNative.wgpuInstanceProcessEvents(instance);
            YieldToEventLoop();
        }

        return done;
    }

    /// The GPU completion pump: map and work done callbacks only arrive once the DEVICE is
    /// polled, and a bare ProcessEvents spin can starve under real frame load.
    ///
    /// DevicePoll is asked NOT to block. Blocking can hang forever when the queue is already
    /// empty, which is exactly the shape of a map that is pending with nothing in flight
    /// behind it.
    public static bool PumpUntilDevice(WGPUInstance* instance, WGPUDevice* device, ref bool done)
    {
        for (uint i = 0; (i < CompletionSpins) && !done; i++)
        {
            WgpuNative.wgpuInstanceProcessEvents(instance);
            if (done)
            {
                return true;
            }

            if (device != null)
            {
                NativeOnly.DevicePoll(device);
            }

            YieldToEventLoop();
        }

        return done;
    }

    /// Hands control back to the host's event loop.
    ///
    /// Nothing to do on desktop, where wgpu-native delivers callbacks from the pumps above. On
    /// web it is the ONLY way a future ever resolves, because the callback fires from a
    /// microtask that cannot run while wasm spins, so every pump above already has the call in
    /// the right place and only gains a progress path there.
    public static void YieldToEventLoop()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        // The canvas texture the swapchain acquired EXPIRES when the requestAnimationFrame
        // callback returns: the browser destroys it at composite time. Yielding between
        // AcquireNextImage and Present hands control back MID FRAME, so this frame's later
        // submit lands on a destroyed texture and the whole command buffer is dropped,
        // silently losing any one shot work it carried. Said once, and loudly.
        if (s_frameOpen && !s_frameYieldWarned)
        {
            s_frameYieldWarned = true;
            Console.Error.WriteLine("[webgpu] YieldToEventLoop DURING an open frame. The "
                + "browser will expire the canvas texture and this frame's submit will be "
                + "dropped: find the mid frame waiter.");
        }

        // The ONLY way a WebGPU future resolves on web. Adapter, device, buffer map and work
        // done callbacks all fire from a MICROTASK, and a microtask cannot run while wasm is
        // spinning, so a pump without this spins its whole guard and then reports a timeout on
        // a request that was always going to succeed.
        //
        // Requires the linking executable to enable ASYNCIFY, which is what makes a
        // synchronous call able to unwind and resume.
        emscripten_sleep(0);
    }

    private static bool s_frameOpen;
    private static bool s_frameYieldWarned;

    /// Bracket the frame, so a yield inside it can be recognised. Called by the swapchain from
    /// acquire and present. Only a browser can expire a texture this way, so only a browser
    /// tracks it.
    public static void NoteFrameOpen()
    {
        if (OperatingSystem.IsBrowser())
        {
            s_frameOpen = true;
        }
    }

    public static void NoteFrameClosed()
    {
        if (OperatingSystem.IsBrowser())
        {
            s_frameOpen = false;
        }
    }

    /// THE DEVICE THE PAGE ALREADY MADE, or zero when there is none.
    ///
    /// On the web the engine cannot create its own: every WebGPU future resolves from a
    /// microtask, a microtask cannot run while wasm spins, and no suspend mechanism on this
    /// toolchain can unwind a Mono stack to let one run (PORT_STATUS, the WebScene row, measures
    /// all four). So the PAGE awaits navigator.gpu's adapter and device and leaves the device in
    /// `Module.preinitializedWebGPUDevice`; emdawnwebgpu's `emscripten_webgpu_get_device()`
    /// imports that JS object into the C handle space and hands it over with nothing to wait on.
    ///
    /// Answers false off browser, where a host creates its own device the ordinary way, and the
    /// import is never looked for.
    public static bool TryGetPreinitializedDevice(out nint device)
    {
        device = 0;
        if (!OperatingSystem.IsBrowser())
        {
            return false;
        }

        device = (nint)emscripten_webgpu_get_device();
        return device != 0;
    }

    /// emdawnwebgpu's own, defined in its library_webgpu.js as
    /// importJsDevice(Module['preinitializedWebGPUDevice']). A page that set nothing gets an
    /// assert in an ASSERTIONS build and a zero handle otherwise, which is why the caller checks.
    [LibraryImport("*", EntryPoint = "emscripten_webgpu_get_device")]
    private static partial WGPUDevice* emscripten_webgpu_get_device();

    /// Emscripten's asyncify sleep, which exists only in a browser build. Declared
    /// unconditionally and called only under IsBrowser: .NET resolves a LibraryImport at its
    /// first call, so a declaration nothing calls is never looked for.
    [LibraryImport("*", EntryPoint = "emscripten_sleep")]
    private static partial void emscripten_sleep(uint milliseconds);

    /// The wgpu-native EXTENSIONS, which the standard header does not declare and a browser
    /// does not have. Every one is behind this wrapper so the web build has a single place
    /// that answers for them.
    public static class NativeOnly
    {
        /// Polls the device without blocking, which is what lets a completion callback arrive.
        /// See PumpUntilDevice for why this never blocks.
        public static void DevicePoll(WGPUDevice* device)
        {
            // Nothing on web: the browser owns the timeline, and YieldToEventLoop is what
            // actually lets a callback arrive there.
            if (!OperatingSystem.IsBrowser())
            {
                _ = WgpuNative.wgpuDevicePoll(device, 0, null);
            }
        }

        /// Polls the device until ONE specific submission retires, which is the only place a
        /// blocking poll is safe: it is waiting on something specific rather than on the queue
        /// at large. See WebGpuFence.Wait.
        public static void DevicePollUntil(WGPUDevice* device, ref ulong index)
        {
            // A browser has no submission index to wait on; the fence falls to the pump.
            if (OperatingSystem.IsBrowser())
            {
                return;
            }

            fixed (ulong* submission = &index)
            {
                _ = WgpuNative.wgpuDevicePoll(device, 1, submission);
            }
        }

        /// Drains EVERYTHING submitted, which is what a device wide WaitIdle means.
        ///
        /// Blocks, with no submission index to wait on. Safe here and nowhere else in the
        /// general case: a caller asking for idle wants the whole queue retired, and
        /// wgpu-native returns from an already drained queue rather than parking on it.
        public static void DevicePollWaitIdle(WGPUDevice* device)
        {
            // A browser cannot block for idle at all: the work retires while the page runs.
            if (!OperatingSystem.IsBrowser())
            {
                _ = WgpuNative.wgpuDevicePoll(device, 1, null);
            }
        }

        /// Push constants as wgpu's IMMEDIATES, which is the native path. A browser has none
        /// of these, which is exactly why PushConstantEmulator exists: the encoders only reach
        /// here when the pipeline declared immediates rather than emulation.
        public static void RenderSetImmediates(WGPURenderPassEncoder* encoder, uint offset,
            void* data, uint size)
        {
            // UNREACHABLE on web: the adapter reports no immediates there, so every push
            // constant goes through PushConstantEmulator and never arrives here.
            if (!OperatingSystem.IsBrowser())
            {
                WgpuNative.wgpuRenderPassEncoderSetImmediates(encoder, offset, data,
                    (nuint)size);
            }
        }

        public static void ComputeSetImmediates(WGPUComputePassEncoder* encoder, uint offset,
            void* data, uint size)
        {
            if (!OperatingSystem.IsBrowser())
            {
                WgpuNative.wgpuComputePassEncoderSetImmediates(encoder, offset, data,
                    (nuint)size);
            }
        }

        public static void BundleSetImmediates(WGPURenderBundleEncoder* encoder, uint offset,
            void* data, uint size)
        {
            if (!OperatingSystem.IsBrowser())
            {
                WgpuNative.wgpuRenderBundleEncoderSetImmediates(encoder, offset, data,
                    (nuint)size);
            }
        }

        /// An encoder level timestamp, which is a wgpu-native EXTENSION. A browser has no
        /// timestamp query feature and ABORTS on this, so the profiler's timings are
        /// unavailable there rather than fatal.
        public static void EncoderWriteTimestamp(WGPUCommandEncoder* encoder, WGPUQuerySet* set,
            uint index)
        {
            // The adapter never reports the feature on web, so the profiler asks for no
            // encoder timestamps there and this is unreachable rather than silently wrong.
            if (!OperatingSystem.IsBrowser())
            {
                WgpuNative.wgpuCommandEncoderWriteTimestamp(encoder, set, index);
            }
        }

        /// Submits and hands back the submission's INDEX, which is what lets a fence wait on
        /// exactly this submission. A browser has only the plain submit and gets no index
        /// back, so its fences fall to the general pump.
        public static ulong SubmitForIndex(WGPUQueue* queue, nuint count,
            WGPUCommandBuffer** commands)
        {
            if (OperatingSystem.IsBrowser())
            {
                // The browser has only the plain submit and hands nothing back, so the
                // caller's fence waits through the pump instead of on an index.
                WgpuNative.wgpuQueueSubmit(queue, count, commands);
                return 0;
            }

            return WgpuNative.wgpuQueueSubmitForIndex(queue, count, commands);
        }

        /// Nanoseconds per timestamp tick. One when there is no way to ask, which keeps a
        /// timing read honest rather than scaled by a guess.
        public static float QueueTimestampPeriod(WGPUQueue* queue)
        {
            // One rather than a guess: a scaled reading would look plausible and be wrong.
            return OperatingSystem.IsBrowser()
                ? 1.0f
                : WgpuNative.wgpuQueueGetTimestampPeriod(queue);
        }

        /// Lists the adapters. The standard header can only REQUEST one asynchronously by
        /// power preference, so this has no counterpart in a browser, which will have to take
        /// that path instead.
        ///
        /// Called twice: once with a null array to learn the count, then to fill.
        public static int EnumerateAdapters(WGPUInstance* instance, WGPUAdapter** adapters)
        {
            // No enumeration in a browser at all. The backend takes the asynchronous
            // RequestAdapter path instead; see WebGpuBackend.RequestAdapterNow.
            return OperatingSystem.IsBrowser()
                ? 0
                : (int)WgpuNative.wgpuInstanceEnumerateAdapters(instance, null, adapters);
        }
    }
}
