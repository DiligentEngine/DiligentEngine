using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Logging;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A buffer, with the Map emulation that makes WebGPU keep the RHI's contract.
///
/// That contract is VULKAN SHAPED: a persistent coherent pointer. A caller may Map once, hold
/// the pointer, write to it every frame, and never Unmap, because Vulkan's Unmap is a no-op.
/// WebGPU forbids mapping a buffer that carries normal usages at all, so each memory location
/// gets there differently.
///
/// CpuToGpu maps to a CPU SHADOW. Unmap flushes it with a queue ordered write and closes the
/// mapping. A mapping left OPEN is what emulates coherence: the queue re-flushes every
/// outstanding shadow before each submit, so writes through a held pointer become visible the
/// way Vulkan's would.
///
/// Each flush SKIPS the upload when the shadow is byte identical to what was last sent. That is
/// not a micro optimisation: on web every queue write marshals a copy across the wasm to JS
/// boundary, and re-sending unchanged persistent buffers every submit was the dominant frame
/// cost. A compare is nearly free beside it, and the skip is safe because the GPU provably
/// already holds those exact bytes.
///
/// GpuToCpu is a genuine WebGPU mapping, an async map plus a pump. Its usage is forced to
/// MapRead and CopyDst, which is all WebGPU allows alongside MapRead.
///
/// GpuOnly returns null, as it does on every backend.
public sealed unsafe class WebGpuBuffer : IBuffer
{
    private WGPUInstance* m_instance;
    private WGPUDevice* m_device;
    private WGPUQueue* m_queue;
    private WGPUBuffer* m_handle;
    private BufferDesc m_desc;

    /// The shadow and the ledger of what was last uploaded, both in UNMANAGED memory.
    ///
    /// Map hands the shadow's address to a caller that keeps it across frames and writes
    /// through it, so the address must not move. A managed array would be free to move at the
    /// next collection and the held pointer would be stale; this is the same reason the audio
    /// engine keeps its callbacks table unmanaged.
    private byte* m_shadow;
    private byte* m_lastUploaded;
    private int m_shadowSize;
    private bool m_shadowOutstanding;

    /// This mapping's writes went through FlushRange, so Unmap has nothing left to send.
    private bool m_rangeFlushed;
    private bool m_readMapped;
    private ulong m_uploadCount;

    /// The device's Describe answers this, BY VALUE where Beef handed out a pointer into the
    /// object.
    public BufferDesc Desc => m_desc;

    public WGPUBuffer* Handle => m_handle;

    /// How many queue writes this buffer has actually issued. A redundant flush is skipped and
    /// NOT counted, which is what lets a test prove the skip fires.
    public ulong UploadCount => m_uploadCount;

    /// Queue writes require a size that is a multiple of four, so both the shadow and the
    /// buffer itself round up.
    private ulong AlignedSize => (m_desc.Size + 3) & ~(ulong)3;

    private Span<byte> Shadow => new Span<byte>(m_shadow, m_shadowSize);

    private Span<byte> LastUploaded => new Span<byte>(m_lastUploaded, m_shadowSize);

    public Result Initialize(WGPUInstance* instance, WGPUDevice* device, WGPUQueue* queue,
        BufferDesc desc)
    {
        m_instance = instance;
        m_device = device;
        m_queue = queue;
        m_desc = desc;

        // wgpu does NOT return null for an invalid descriptor. It returns an "invalid" object
        // and raises an uncaptured error, so the cases the validator would reject are rejected
        // here instead: a buffer needs a size and at least one usage. GpuToCpu is exempt, its
        // usage being forced to MapRead and CopyDst below.
        if ((desc.Size == 0)
            || ((desc.Usage == BufferUsage.None) && (desc.Memory != MemoryLocation.GpuToCpu)))
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        using WebGpuStrings.Label label = new WebGpuStrings.Label(desc.Label);

        WGPUBufferDescriptor wgpu = new WGPUBufferDescriptor
        {
            label = label.View,
            usage = WebGpuConversions.ToWgpuBufferUsage(desc.Usage, desc.Memory),
            size = AlignedSize,
        };

        m_handle = WgpuNative.wgpuDeviceCreateBuffer(device, &wgpu);
        if (m_handle == null)
        {
            return Result.Fail(ErrorCode.Unknown);
        }

        if ((desc.Memory == MemoryLocation.CpuToGpu) || (desc.Memory == MemoryLocation.Auto))
        {
            m_shadowSize = (int)AlignedSize;

            // Zeroed, both of them: the GPU side of a fresh buffer is zero initialised too,
            // so a zeroed ledger is an honest picture of what the GPU holds.
            m_shadow = (byte*)NativeMemory.AllocZeroed((nuint)m_shadowSize);
            m_lastUploaded = (byte*)NativeMemory.AllocZeroed((nuint)m_shadowSize);
        }

        return Result.Ok;
    }

    public void* Map()
    {
        if (m_shadow != null)
        {
            // Flushed on Unmap AND before every submit, which is the coherence part.
            m_shadowOutstanding = true;

            // A fresh mapping: Unmap flushes the whole of it unless ranged.
            m_rangeFlushed = false;
            return m_shadow;
        }

        if (m_desc.Memory != MemoryLocation.GpuToCpu)
        {
            // GpuOnly has no host view.
            return null;
        }

        return MapForRead();
    }

    public void Unmap()
    {
        if (m_shadow != null)
        {
            // A mapping that flushed its writes by range has nothing left to send: the whole
            // shadow compare would only re-read every byte to learn that.
            if (!m_rangeFlushed)
            {
                UploadShadowIfChanged();
            }

            // A paired caller pays exactly one upload.
            m_shadowOutstanding = false;
            m_rangeFlushed = false;
            return;
        }

        if (m_readMapped)
        {
            WgpuNative.wgpuBufferUnmap(m_handle);
            m_readMapped = false;
        }
    }

    /// The ranged half of the emulation: uploads exactly the window, aligned OUTWARD to four
    /// bytes as a queue write demands, and skips it when the GPU already holds those bytes.
    ///
    /// Marks the mapping range flushed, so neither Unmap nor the submit hook walks the whole
    /// shadow again: from here the caller owns every write.
    public void FlushRange(ulong offset, ulong size)
    {
        if ((m_shadow == null) || (size == 0))
        {
            return;
        }

        ulong total = (ulong)m_shadowSize;
        ulong begin = offset & ~(ulong)3;
        if (begin >= total)
        {
            return;
        }

        ulong end = (offset + size + 3) & ~(ulong)3;
        end = System.Math.Min(end, total);

        int first = (int)begin;
        int count = (int)(end - begin);

        m_rangeFlushed = true;
        m_shadowOutstanding = false;

        // SequenceEqual is the vectorised compare, which is what Beef's memcmp intrinsic was:
        // a megabyte window compares at memory speed.
        if (Shadow.Slice(first, count).SequenceEqual(LastUploaded.Slice(first, count)))
        {
            return;
        }

        WgpuNative.wgpuQueueWriteBuffer(m_queue, m_handle, begin, m_shadow + first,
            (nuint)count);
        Shadow.Slice(first, count).CopyTo(LastUploaded.Slice(first, count));
        m_uploadCount++;
    }

    /// The queue's hook: re-upload the shadow while a mapping is left open, which is the
    /// persistent coherent emulation.
    public void FlushShadowIfOutstanding()
    {
        if (m_shadowOutstanding)
        {
            UploadShadowIfChanged();
        }
    }

    /// Releases the buffer and its shadow. Its table frees it through the device, where Beef
    /// had a destructor.
    public void Destroy()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuBufferRelease(m_handle);
            m_handle = null;
        }

        if (m_shadow != null)
        {
            NativeMemory.Free(m_shadow);
            m_shadow = null;
        }

        if (m_lastUploaded != null)
        {
            NativeMemory.Free(m_lastUploaded);
            m_lastUploaded = null;
        }

        m_shadowSize = 0;
    }

    /// What a MapAsync callback fills in.
    ///
    /// Heap allocated and ORPHANED on timeout rather than kept on the stack: a pump that gives
    /// up leaves the callback registered, and a later ProcessEvents will still deliver it. A
    /// stack record would be a dead frame by then.
    private sealed class MapRequest
    {
        public bool Done;

        public bool Mapped;

        /// The waiter gave up, so the callback owns freeing the handle.
        public bool Orphaned;
    }

    /// The map callback, which must be a STATIC function pointer: C# cannot hand an instance
    /// method to native code, and the record travels as a GCHandle where Beef passed a raw
    /// object pointer. The same shape as the audio engine's VFS callbacks.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnMapped(WGPUMapAsyncStatus status, WGPUStringView message,
        void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        MapRequest request = (MapRequest)handle.Target!;

        if (request.Orphaned)
        {
            handle.Free();
            return;
        }

        request.Mapped = status == WGPUMapAsyncStatus.WGPUMapAsyncStatus_Success;
        request.Done = true;
    }

    private void* MapForRead()
    {
        MapRequest request = new MapRequest();
        GCHandle handle = GCHandle.Alloc(request);

        WGPUBufferMapCallbackInfo callback = new WGPUBufferMapCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnMapped,
            userdata1 = (void*)GCHandle.ToIntPtr(handle),
        };

        WgpuNative.wgpuBufferMapAsync(m_handle, WGPUMapMode.WGPUMapMode_Read, 0,
            (nuint)AlignedSize, callback);

        bool done = request.Done;
        _ = WebGpuApi.PumpUntilDevice(m_instance, m_device, ref done);

        if (!request.Done)
        {
            // STILL PENDING, and a pending map keeps the buffer in the mapped state, so every
            // later submission touching it fails. Loud, because the caller only ever sees a
            // null back.
            GlobalLogger.Log(LogLevel.Error,
                $"[webgpu] Buffer.Map timed out with the map request PENDING");

            // The callback owns the record now.
            request.Orphaned = true;
            return null;
        }

        bool mapped = request.Mapped;
        handle.Free();

        if (!mapped)
        {
            GlobalLogger.Log(LogLevel.Error, $"[webgpu] Buffer.Map failed (MapAsync error)");
            return null;
        }

        m_readMapped = true;

        // Readback is a read ONLY view. The RHI hands out a plain pointer, so reading through
        // it is fine and writing through it would be lost, as documented.
        return (void*)WgpuNative.wgpuBufferGetConstMappedRange(m_handle, 0, (nuint)AlignedSize);
    }

    /// Sends the shadow unless the GPU already holds exactly these bytes. See the type's own
    /// notes for why the compare earns its keep.
    private void UploadShadowIfChanged()
    {
        if (Shadow.SequenceEqual(LastUploaded))
        {
            return;
        }

        WgpuNative.wgpuQueueWriteBuffer(m_queue, m_handle, 0, m_shadow, (nuint)m_shadowSize);
        Shadow.CopyTo(LastUploaded);
        m_uploadCount++;
    }
}
