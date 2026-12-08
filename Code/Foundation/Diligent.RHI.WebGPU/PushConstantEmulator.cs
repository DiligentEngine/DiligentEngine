using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The uniform buffer push constant fallback, shared by the pass encoders.
///
/// Where a device has no immediates path, which is a browser or the fallback forced for
/// testing, the block binds as an ordinary uniform buffer at the pipeline's group, binding
/// zero, which is the shape the WGSL cook emits.
///
/// It keeps a CPU shadow of the block and, before each draw, uploads a FRESH uniform buffer and
/// binds it. Fresh rather than reused, so two consecutive draws never alias the same memory and
/// the second cannot overwrite what the first has not issued yet. Everything created that way
/// lives until the pass ends; the recorded commands retain what the GPU needs, so releasing the
/// wrappers after End is safe.
public sealed unsafe class PushConstantEmulator
{
    /// The RHI's push constant contract is 128 bytes; this pads past it.
    public const uint MaxBlockSize = 256;

    /// The block, as inline storage: Beef wrote `uint8[cMaxBlockSize]`, and an [InlineArray]
    /// is its C# counterpart, which is what the rest of the port uses for a fixed array field.
    [InlineArray((int)MaxBlockSize)]
    private struct BlockBytes
    {
        private byte m_first;
    }

    private WGPUDevice* m_device;
    private int m_group = -1;
    private WGPUBindGroupLayout* m_layout;
    private uint m_blockSize;
    private bool m_dirty;

    private BlockBytes m_shadow;

    // nint rather than the pointer types: a managed collection cannot hold a pointer, so the
    // addresses travel as integers and are cast back where WebGPU wants them.
    private readonly List<nint> m_buffers = [];
    private readonly List<nint> m_bindGroups = [];

    /// Called when a pass opens: rebinds the device and clears any residual state.
    public void Begin(WGPUDevice* device)
    {
        m_device = device;
        m_group = -1;
        m_layout = null;
        m_blockSize = 0;
        m_dirty = false;
        m_buffers.Clear();
        m_bindGroups.Clear();

        // The SHADOW is cleared too. Push data is undefined until set, per pass, so a reused
        // pass encoder must not carry the previous pass's bytes into a draw that never called
        // SetPushConstants. Vulkan immediates would not.
        m_shadow = default;
    }

    /// On SetPipeline: adopt the pipeline's emulated binding. A group below zero means the
    /// pipeline issues native immediates, and this helper stays inert for it.
    public void SetPipeline(PushConstantEmulation pushConstants)
    {
        m_group = pushConstants.Group;
        m_layout = pushConstants.Layout;

        if (pushConstants.BlockSize > m_blockSize)
        {
            m_blockSize = pushConstants.BlockSize;
        }

        // A freshly bound pipeline needs its group set before anything draws.
        if (m_group >= 0)
        {
            m_dirty = true;
        }
    }

    /// On SetPushConstants: folds the sub range into the shadow.
    ///
    /// Returns FALSE when the current pipeline is not emulating, which is the caller's signal
    /// to take the native immediates path instead.
    public bool Write(uint offset, uint size, void* data)
    {
        if (m_group < 0)
        {
            return false;
        }

        if ((data != null) && ((ulong)offset + size <= MaxBlockSize))
        {
            new ReadOnlySpan<byte>(data, (int)size)
                .CopyTo(((Span<byte>)m_shadow).Slice((int)offset, (int)size));

            if (offset + size > m_blockSize)
            {
                m_blockSize = offset + size;
            }
        }

        m_dirty = true;
        return true;
    }

    /// Before a draw or dispatch: when a fresh block is pending, uploads it to a NEW uniform
    /// buffer and hands back the group and bind group to set.
    ///
    /// Returns false when nothing needs binding, either because this is not emulating or
    /// because the current block is already bound.
    public bool FlushBeforeDraw(out int group, out WGPUBindGroup* bindGroup)
    {
        group = -1;
        bindGroup = null;

        if ((m_group < 0) || !m_dirty || (m_layout == null) || (m_device == null))
        {
            return false;
        }

        uint size = (m_blockSize > 0) ? m_blockSize : 16;

        // A uniform buffer rounds to sixteen.
        size = (size + 15) & ~(uint)15;
        if (size > MaxBlockSize)
        {
            size = MaxBlockSize;
        }

        WGPUBufferDescriptor bufferDesc = new WGPUBufferDescriptor
        {
            size = size,
            usage = WGPUBufferUsage.WGPUBufferUsage_Uniform
                | WGPUBufferUsage.WGPUBufferUsage_CopyDst,
        };

        WGPUBuffer* buffer = WgpuNative.wgpuDeviceCreateBuffer(m_device, &bufferDesc);
        if (buffer == null)
        {
            return false;
        }

        WGPUQueue* queue = WgpuNative.wgpuDeviceGetQueue(m_device);
        fixed (byte* first = (Span<byte>)m_shadow)
        {
            WgpuNative.wgpuQueueWriteBuffer(queue, buffer, 0, first, size);
        }

        WgpuNative.wgpuQueueRelease(queue);

        WGPUBindGroupEntry entry = new WGPUBindGroupEntry
        {
            binding = 0,
            buffer = buffer,
            offset = 0,
            size = size,
        };

        WGPUBindGroupDescriptor groupDesc = new WGPUBindGroupDescriptor
        {
            layout = m_layout,
            entryCount = 1,
            entries = &entry,
        };

        WGPUBindGroup* created = WgpuNative.wgpuDeviceCreateBindGroup(m_device, &groupDesc);
        if (created == null)
        {
            WgpuNative.wgpuBufferRelease(buffer);
            return false;
        }

        m_buffers.Add((nint)buffer);
        m_bindGroups.Add((nint)created);
        m_dirty = false;

        group = m_group;
        bindGroup = created;
        return true;
    }

    /// On pass End, and AFTER the pass encoder's own End: frees everything this pass made.
    public void Release()
    {
        foreach (nint group in m_bindGroups)
        {
            WgpuNative.wgpuBindGroupRelease((WGPUBindGroup*)group);
        }

        foreach (nint buffer in m_buffers)
        {
            WgpuNative.wgpuBufferRelease((WGPUBuffer*)buffer);
        }

        m_bindGroups.Clear();
        m_buffers.Clear();
        m_group = -1;
        m_layout = null;
        m_dirty = false;
    }
}
