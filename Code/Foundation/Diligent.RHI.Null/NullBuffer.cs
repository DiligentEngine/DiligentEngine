using System;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A buffer backed by REAL CPU memory.
///
/// Actually allocating is what makes the null backend useful: a headless test can map a buffer,
/// write to it and read it back, which is most of what a copy or upload path needs to be exercised
/// without a GPU.
public sealed unsafe class NullBuffer : IBuffer, IDisposable
{
    /// Pinned, because Map hands out a pointer the caller holds across other work and the GC must
    /// not move the bytes under it. The Beef's List was already at a fixed address.
    private byte[] m_data = [];
    private System.Runtime.InteropServices.GCHandle m_pin;

    public BufferDesc Desc { get; private set; }

    public void Initialize(BufferDesc desc)
    {
        Desc = desc;

        // Zeroed, as a new array is.
        m_data = new byte[(int)desc.Size];
        if (m_data.Length > 0)
        {
            m_pin = System.Runtime.InteropServices.GCHandle.Alloc(m_data,
                System.Runtime.InteropServices.GCHandleType.Pinned);
        }
    }

    /// Always mappable, whatever the memory location says: there is no device memory here to be
    /// unreachable from the CPU.
    public void* Map() =>
        (m_data.Length == 0) ? null : (void*)m_pin.AddrOfPinnedObject();

    public void Unmap()
    {
    }

    /// Releases the pin. The device's free function for a buffer calls it.
    public void Dispose()
    {
        if (m_pin.IsAllocated)
        {
            m_pin.Free();
        }

        m_data = [];
    }
}
