using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// What an inline buffer shows code that has only a BOXED value to work from: its capacity, its
/// elements copied out and elements copied in.
///
/// It exists for the editor's property source, which reaches a value type's fixed-size array part
/// by reflection. A plain `T[]` field it reads and writes directly, but an inline buffer is laid
/// out in the value itself, where reflection sees one element; the buffer answers for the whole of
/// it instead. Nothing on a hot path calls through here: an interface call on a struct boxes.
public interface IInlineBuffer<T>
{
    /// How many elements the buffer holds.
    int Capacity { get; }

    /// Its elements, copied out.
    T[] ToArray();

    /// Copies `values` in from the start, as many as fit; the rest keep what they held. How many
    /// landed.
    int Fill(ReadOnlySpan<T> values);
}

/// The buffers' shared bodies: the span over an inline buffer, which each size's two members pass
/// its own capacity.
internal static class InlineBuffer
{
    internal static T[] ToArray<TBuffer, T>(ref TBuffer buffer, int capacity)
        where TBuffer : struct =>
        MemoryMarshal.CreateSpan(ref Unsafe.As<TBuffer, T>(ref buffer), capacity).ToArray();

    internal static int Fill<TBuffer, T>(ref TBuffer buffer, int capacity, ReadOnlySpan<T> values)
        where TBuffer : struct
    {
        int kept = System.Math.Min(values.Length, capacity);
        values[..kept].CopyTo(MemoryMarshal.CreateSpan(ref Unsafe.As<TBuffer, T>(ref buffer),
            capacity));
        return kept;
    }
}

/// Inline storage for a fixed number of elements, the buffer a <see cref="FixedList{T, TBuffer}"/>
/// keeps its elements in.
///
/// These exist because C# has no const generic parameter. The Beef wrote
/// `FixedList&lt;ColorAttachment, const 8&gt;`, where the capacity is a compile time integer that
/// sizes an inline array. The nearest C# has is InlineArray, whose length must be a literal, so
/// the capacity arrives as a type instead and the list reads its length back from
/// `sizeof(TBuffer) / sizeof(T)`. Add a size here when one is wanted; both call sites in the
/// engine name the list through an alias, so the longer type argument is written once.
[InlineArray(2)]
public struct Buffer2<T> : IInlineBuffer<T>
{
    private T m_element0;

    public readonly int Capacity => 2;

    public T[] ToArray() => InlineBuffer.ToArray<Buffer2<T>, T>(ref this, 2);

    public int Fill(ReadOnlySpan<T> values) =>
        InlineBuffer.Fill<Buffer2<T>, T>(ref this, 2, values);
}

/// <inheritdoc cref="Buffer2{T}"/>
[InlineArray(4)]
public struct Buffer4<T> : IInlineBuffer<T>
{
    private T m_element0;

    public readonly int Capacity => 4;

    public T[] ToArray() => InlineBuffer.ToArray<Buffer4<T>, T>(ref this, 4);

    public int Fill(ReadOnlySpan<T> values) =>
        InlineBuffer.Fill<Buffer4<T>, T>(ref this, 4, values);
}

/// <inheritdoc cref="Buffer2{T}"/>
[InlineArray(8)]
public struct Buffer8<T> : IInlineBuffer<T>
{
    private T m_element0;

    public readonly int Capacity => 8;

    public T[] ToArray() => InlineBuffer.ToArray<Buffer8<T>, T>(ref this, 8);

    public int Fill(ReadOnlySpan<T> values) =>
        InlineBuffer.Fill<Buffer8<T>, T>(ref this, 8, values);
}

/// <inheritdoc cref="Buffer2{T}"/>
[InlineArray(16)]
public struct Buffer16<T> : IInlineBuffer<T>
{
    private T m_element0;

    public readonly int Capacity => 16;

    public T[] ToArray() => InlineBuffer.ToArray<Buffer16<T>, T>(ref this, 16);

    public int Fill(ReadOnlySpan<T> values) =>
        InlineBuffer.Fill<Buffer16<T>, T>(ref this, 16, values);
}

/// <inheritdoc cref="Buffer2{T}"/>
[InlineArray(32)]
public struct Buffer32<T> : IInlineBuffer<T>
{
    private T m_element0;

    public readonly int Capacity => 32;

    public T[] ToArray() => InlineBuffer.ToArray<Buffer32<T>, T>(ref this, 32);

    public int Fill(ReadOnlySpan<T> values) =>
        InlineBuffer.Fill<Buffer32<T>, T>(ref this, 32, values);
}

/// A fixed capacity list stored INLINE, with a live count.
///
/// For small collections with a known upper bound, render pass colour attachments being the case
/// it exists for. No heap allocation, and copyable as a value, which is what lets a descriptor
/// hold one and still be passed around freely.
///
/// The capacity comes from <typeparamref name="TBuffer"/>, so
/// `FixedList&lt;ColorAttachment, Buffer8&lt;ColorAttachment&gt;&gt;` is its own type and the
/// bound is known at compile time. Overrunning it THROWS rather than growing: the capacity is
/// chosen as a bound that cannot legitimately be exceeded, so exceeding it is a mistake to
/// surface rather than absorb.
[NoAlloc]
public struct FixedList<T, TBuffer>
    where TBuffer : struct
{
    private TBuffer m_buffer;
    private int m_count;

    public FixedList()
    {
        m_buffer = default;
        m_count = 0;
    }

    /// A list of exactly one, for the common case of a single colour attachment.
    public FixedList(T item)
    {
        m_buffer = default;
        m_count = 0;
        Add(item);
    }

    public FixedList(ReadOnlySpan<T> items)
    {
        m_buffer = default;
        m_count = 0;
        AddRange(items);
    }

    /// How many elements fit, read back from the buffer's size.
    ///
    /// The division is folded at JIT time, so this is a constant in practice despite being a
    /// property.
    public static int Capacity => Unsafe.SizeOf<TBuffer>() / Unsafe.SizeOf<T>();

    public int Count
    {
        get => m_count;

        set
        {
            if ((uint)value > (uint)Capacity)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            m_count = value;
        }
    }

    public bool IsEmpty => m_count == 0;

    /// The whole inline storage, live range and all. UnscopedRef because the span points into
    /// this list's own fields: it is valid only while the list is, and a COPY of the list has its
    /// own, so a span taken from one does not follow the other.
    [UnscopedRef]
    private Span<T> Storage =>
        MemoryMarshal.CreateSpan(ref Unsafe.As<TBuffer, T>(ref m_buffer), Capacity);

    /// The live elements, with the same lifetime caveat as the storage it points into.
    [UnscopedRef]
    public Span<T> AsSpan() => Storage[..m_count];

    /// Reads and writes an element, by reference, so `list[0]++` reaches the storage.
    [UnscopedRef]
    public ref T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)m_count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return ref Storage[index];
        }
    }

    [UnscopedRef]
    public ref T Back
    {
        get
        {
            if (m_count == 0)
            {
                throw new InvalidOperationException("The list is empty.");
            }

            return ref Storage[m_count - 1];
        }
    }

    public void Add(T item)
    {
        if (m_count == Capacity)
        {
            throw new InvalidOperationException($"A FixedList of {Capacity} is full.");
        }

        Storage[m_count] = item;
        m_count++;
    }

    public void AddRange(ReadOnlySpan<T> items)
    {
        if (m_count + items.Length > Capacity)
        {
            throw new InvalidOperationException($"A FixedList of {Capacity} cannot hold {m_count + items.Length}.");
        }

        items.CopyTo(Storage[m_count..]);
        m_count += items.Length;
    }

    /// Replaces the contents outright.
    public void SetRange(ReadOnlySpan<T> items)
    {
        Clear();
        AddRange(items);
    }

    /// Empties it AND zeroes the storage, so a cleared list holds no stale reference to something
    /// the caller went on to free.
    public void Clear()
    {
        Storage.Clear();
        m_count = 0;
    }

    /// Removes and returns the last element.
    public T PopBack()
    {
        if (m_count == 0)
        {
            throw new InvalidOperationException("The list is empty.");
        }

        m_count--;
        return Storage[m_count];
    }

    /// Walks the live range only, never the zeroed capacity behind it.
    [UnscopedRef]
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    /// Pairwise over the live range.
    ///
    /// The Beef had three of these, chosen by what T was: pairwise Equals for a value type,
    /// REFERENCE IDENTITY for a class, and a mixed hash for anything hashable. C# cannot select an
    /// implementation by constraint, and the identity one had no caller in either engine, since
    /// the only list of a reference type was in a test. So this is the pairwise one, through
    /// EqualityComparer, which for a class calls its Equals rather than comparing references.
    public bool Equals(FixedList<T, TBuffer> other)
    {
        if (m_count != other.m_count)
        {
            return false;
        }

        EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        for (int i = 0; i < m_count; i++)
        {
            if (!comparer.Equals(Storage[i], other.Storage[i]))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is FixedList<T, TBuffer> other && Equals(other);

    public override int GetHashCode()
    {
        HashCode hash = default;
        for (int i = 0; i < m_count; i++)
        {
            hash.Add(Storage[i]);
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(FixedList<T, TBuffer> a, FixedList<T, TBuffer> b) => a.Equals(b);

    public static bool operator !=(FixedList<T, TBuffer> a, FixedList<T, TBuffer> b) => !a.Equals(b);
}
