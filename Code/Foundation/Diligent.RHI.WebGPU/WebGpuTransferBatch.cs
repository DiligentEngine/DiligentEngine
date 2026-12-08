using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A batch of uploads, replayed as queue writes.
///
/// WebGPU's queue writes ARE staged uploads, the runtime owning the staging ring, so there is
/// nothing here to stage into. What the batch does instead is record COPIES of the payloads and
/// replay them at Submit, which is what preserves the RHI's ordering contract: a write lands at
/// submit time rather than at write time.
public sealed unsafe class WebGpuTransferBatch : ITransferBatch
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    /// The device's counts, BORROWED; null counts nothing.
    public DeviceCounterBlock? Counters;

    private struct BufferWrite
    {
        public nint Destination;
        public ulong Offset;
        public int DataOffset;
        public int Size;
    }

    private struct TextureWrite
    {
        public nint Destination;
        public TextureDataLayout Layout;
        public Extent3D Extent;
        public uint MipLevel;
        public uint ArrayLayer;
        public int DataOffset;
        public int Size;
    }

    private WGPUInstance* m_instance;
    private WGPUDevice* m_device;
    private WGPUQueue* m_queue;

    /// An ARRAY with its own length where Beef kept a List: the payload is read through a
    /// pointer at replay time, and a List has no address to take.
    private byte[] m_payload = [];
    private int m_payloadLength;

    private readonly List<BufferWrite> m_bufferWrites = [];
    private readonly List<TextureWrite> m_textureWrites = [];

    public void Initialize(WGPUInstance* instance, WGPUDevice* device, WGPUQueue* queue)
    {
        m_instance = instance;
        m_device = device;
        m_queue = queue;
    }

    public void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data)
    {
        WebGpuBuffer? destination = WebGpuTables.LookUp(Tables, dst);
        if (destination == null)
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        m_bufferWrites.Add(new BufferWrite
        {
            Destination = (nint)destination.Handle,
            Offset = dstOffset,
            DataOffset = m_payloadLength,
            Size = data.Length,
        });

        AppendPayload(data);
    }

    public void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data,
        TextureDataLayout layout, Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0)
    {
        WebGpuTexture? destination = WebGpuTables.LookUp(Tables, dst);
        if (destination == null)
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        // The RHI's extent is the level's size in texels; WebGPU copies a block compressed
        // texture in whole blocks only, so a level smaller than a block (a 2x2 or 1x1 mip of a
        // 4x4 block format) is written as one block, which the data already holds. Vulkan
        // takes the texel size as it is; a browser refuses it and leaves the mip chain's tail
        // unwritten.
        TextureFormat format = destination.Desc.Format;
        if (TextureFormats.IsCompressed(format))
        {
            uint blockWidth = TextureFormats.BlockWidth(format);
            uint blockHeight = TextureFormats.BlockHeight(format);
            extent.Width = (extent.Width + blockWidth - 1) / blockWidth * blockWidth;
            extent.Height = (extent.Height + blockHeight - 1) / blockHeight * blockHeight;
        }

        m_textureWrites.Add(new TextureWrite
        {
            Destination = (nint)destination.Handle,
            Layout = layout,
            Extent = extent,
            MipLevel = mipLevel,
            ArrayLayer = arrayLayer,
            DataOffset = m_payloadLength,
            Size = data.Length,
        });

        AppendPayload(data);
    }

    public Result Submit()
    {
        Replay();

        // The Vulkan batch drains the queue before returning, so desktop matches it.
        //
        // On WEB this drain is SKIPPED, and the reason is not performance. A queue write
        // copies its payload at CALL time and the single queue preserves ordering, so every
        // later submit already sees the data and nothing here needs completion. Pumping would
        // yield to the browser MID FRAME, and a lazy first use upload runs inside a frame: the
        // yield returns the animation frame, the browser expires the canvas texture, and that
        // frame's submit is dropped entirely with "Destroyed texture used in a submit". It is
        // the startup killer for one shot bakes and uploads.
        if (!OperatingSystem.IsBrowser())
        {
            // A HEAP record rather than the address of a local, which is where this differs
            // from the Beef. The callback stays registered after the pump returns, and a
            // write through a dead frame's stack slot is undefined; the record costs one
            // allocation per desktop submit and cannot dangle.
            DrainFlag flag = new DrainFlag();
            GCHandle handle = GCHandle.Alloc(flag);

            WGPUQueueWorkDoneCallbackInfo info = new WGPUQueueWorkDoneCallbackInfo
            {
                mode = WebGpuApi.CallbackMode,
                callback = &OnDrained,
                userdata1 = (void*)GCHandle.ToIntPtr(handle),
            };

            WgpuNative.wgpuQueueOnSubmittedWorkDone(m_queue, info);

            bool done = flag.Done;
            _ = WebGpuApi.PumpUntilDevice(m_instance, m_device, ref done);

            if (flag.Done)
            {
                handle.Free();
            }
            else
            {
                // The pump gave up; the callback owns the handle from here.
                flag.Orphaned = true;
            }
        }

        Reset();
        return Result.Ok;
    }

    public Result SubmitAsync(IFence fence, ulong signalValue)
    {
        Replay();

        if (fence is WebGpuFence wgpuFence)
        {
            WebGpuPendingSignal pending = new WebGpuPendingSignal
            {
                Fence = wgpuFence,
                Value = signalValue,
            };

            wgpuFence.AttachPending(pending);

            WGPUQueueWorkDoneCallbackInfo info = new WGPUQueueWorkDoneCallbackInfo
            {
                mode = WebGpuApi.CallbackMode,
                callback = &OnSignalled,
                userdata1 = (void*)GCHandle.ToIntPtr(GCHandle.Alloc(pending)),
            };

            WgpuNative.wgpuQueueOnSubmittedWorkDone(m_queue, info);
        }

        Reset();
        return Result.Ok;
    }

    public void Reset()
    {
        m_payloadLength = 0;
        m_bufferWrites.Clear();
        m_textureWrites.Clear();
    }

    /// Drops the recorded work. The QUEUE owns this object and frees it through
    /// DestroyTransferBatch, so this clears rather than releases anything.
    public void Destroy() => Reset();

    /// Whether the desktop drain's callback has arrived, and whether the waiter gave up.
    private sealed class DrainFlag
    {
        public bool Done;

        public bool Orphaned;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDrained(WGPUQueueWorkDoneStatus status, WGPUStringView message,
        void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        DrainFlag flag = (DrainFlag)handle.Target!;
        flag.Done = true;

        if (flag.Orphaned)
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSignalled(WGPUQueueWorkDoneStatus status, WGPUStringView message,
        void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        WebGpuPendingSignal pending = (WebGpuPendingSignal)handle.Target!;

        // Null once the fence has been destroyed, which is the signal to do nothing but let
        // the record go.
        if (pending.Fence != null)
        {
            pending.Fence.DetachPending(pending);
            pending.Fence.SignalFromCallback(pending.Value);
        }

        handle.Free();
    }

    private void AppendPayload(ReadOnlySpan<byte> data)
    {
        int required = m_payloadLength + data.Length;
        if (required > m_payload.Length)
        {
            // Doubling, so a batch of many small writes does not copy on every one.
            int capacity = (m_payload.Length == 0) ? 4096 : m_payload.Length;
            while (capacity < required)
            {
                capacity *= 2;
            }

            Array.Resize(ref m_payload, capacity);
        }

        data.CopyTo(m_payload.AsSpan(m_payloadLength));
        m_payloadLength = required;
    }

    private void Replay()
    {
        fixed (byte* payload = m_payload)
        {
            foreach (BufferWrite write in m_bufferWrites)
            {
                // A queue write's size must be a multiple of four. Rounding up WITHIN the
                // payload would read past this record into the next one, so a write whose tail
                // is short is copied into an aligned scratch first.
                int aligned = (write.Size + 3) & ~3;
                if (aligned == write.Size)
                {
                    WgpuNative.wgpuQueueWriteBuffer(m_queue,
                        (WGPUBuffer*)write.Destination, write.Offset,
                        payload + write.DataOffset, (nuint)write.Size);
                    continue;
                }

                byte[] padded = new byte[aligned];
                new ReadOnlySpan<byte>(payload + write.DataOffset, write.Size)
                    .CopyTo(padded);

                fixed (byte* first = padded)
                {
                    WgpuNative.wgpuQueueWriteBuffer(m_queue,
                        (WGPUBuffer*)write.Destination, write.Offset, first, (nuint)aligned);
                }
            }

            foreach (TextureWrite write in m_textureWrites)
            {
                WGPUTexelCopyTextureInfo destination = new WGPUTexelCopyTextureInfo
                {
                    texture = (WGPUTexture*)write.Destination,
                    mipLevel = write.MipLevel,
                };

                destination.origin.z = write.ArrayLayer;

                WGPUTexelCopyBufferLayout layout = new WGPUTexelCopyBufferLayout
                {
                    offset = write.Layout.Offset,
                    bytesPerRow = write.Layout.BytesPerRow,
                    rowsPerImage = write.Layout.RowsPerImage,
                };

                WGPUExtent3D extent = new WGPUExtent3D
                {
                    width = write.Extent.Width,
                    height = write.Extent.Height,
                    depthOrArrayLayers = write.Extent.Depth,
                };

                WgpuNative.wgpuQueueWriteTexture(m_queue, &destination,
                    payload + write.DataOffset, (nuint)write.Size, &layout, &extent);
            }
        }
    }
}
