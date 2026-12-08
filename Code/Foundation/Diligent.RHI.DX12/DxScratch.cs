using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.RHI.DX12;

/// A bump allocator in unmanaged memory, for one call's worth of descriptions.
///
/// WHY IT EXISTS. D3D12 takes several of its descriptions as trees of pointers: a state object
/// is a list of subobjects each pointing at its own description, which point in turn at export
/// names and bytecode, and every one of them has to be alive and at a FIXED address until the
/// create call returns.
///
/// The Beef satisfied that with `scope` lists, whose `.Ptr` is stable because the list lives to
/// the end of the method. C# has no counterpart: a C# list has no stable address at all, a
/// managed array moves under the collector, and `fixed` pins for the length of a block, which
/// cannot be nested an unbounded number of times, once per export name. So the whole tree is
/// built HERE, in memory that does not move, and freed when the arena is disposed.
///
/// It is a bump allocator and frees nothing individually, which is the point: its lifetime is
/// the call, exactly as `scope`'s was.
internal sealed unsafe class DxScratch : IDisposable
{
    private byte* m_block;

    private nuint m_capacity;

    private nuint m_used;

    public DxScratch(nuint bytes)
    {
        m_capacity = bytes;
        m_block = (byte*)NativeMemory.AllocZeroed(bytes);
    }

    /// Room for `count` of T, zeroed and aligned for T, or null when the arena is too small.
    ///
    /// A null answer is a programming error rather than a runtime condition: every caller
    /// sizes the arena from the counts it is about to write.
    public T* Alloc<T>(int count)
        where T : unmanaged
    {
        if (count <= 0)
        {
            return null;
        }

        nuint align = (nuint)AlignOf<T>();
        nuint start = (m_used + align - 1) & ~(align - 1);
        nuint size = (nuint)count * (nuint)sizeof(T);

        if ((m_block == null) || (start + size > m_capacity))
        {
            return null;
        }

        m_used = start + size;
        return (T*)(m_block + start);
    }

    /// One T, zeroed.
    public T* Alloc<T>()
        where T : unmanaged => Alloc<T>(1);

    /// `text` as null terminated UTF-16, which is how D3D12 takes an export name.
    ///
    /// The Beef widened each character by hand into a list of 16 bit characters; a C# string IS UTF-16
    /// already, so this is a copy and a terminator rather than a conversion.
    public char* AllocWide(string text)
    {
        char* dst = Alloc<char>(text.Length + 1);
        if (dst == null)
        {
            return null;
        }

        text.AsSpan().CopyTo(new Span<char>(dst, text.Length));
        dst[text.Length] = '\0';
        return dst;
    }

    /// A copy of `bytes` in the arena, so a pointer to it survives the pin that read it.
    public byte* AllocBytes(ReadOnlySpan<byte> bytes)
    {
        byte* dst = Alloc<byte>(bytes.Length);
        if (dst == null)
        {
            return null;
        }

        bytes.CopyTo(new Span<byte>(dst, bytes.Length));
        return dst;
    }

    public void Dispose()
    {
        if (m_block != null)
        {
            NativeMemory.Free(m_block);
            m_block = null;
        }

        m_capacity = 0;
        m_used = 0;
    }

    /// T's alignment, which C# has no operator for.
    ///
    /// A struct of a byte followed by T is laid out at T's alignment, so its size less T's own
    /// is the padding the compiler inserted, which IS the alignment. `AlignOfTests` pins this
    /// against the values the subobject stream depends on.
    public static int AlignOf<T>()
        where T : unmanaged => sizeof(AlignOfHelper<T>) - sizeof(T);

    // The two fields below are MEASURED, never read: the whole point is the padding the
    // compiler puts between them, so "never used" is correct and not a mistake.
#pragma warning disable CS0169, IDE0044
    private struct AlignOfHelper<T>
        where T : unmanaged
    {
        private byte m_pad;

        private T m_value;
    }
#pragma warning restore CS0169, IDE0044
}
