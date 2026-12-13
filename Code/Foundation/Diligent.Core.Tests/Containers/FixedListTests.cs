using System;
using System.Collections.Generic;
using Xunit;
using Small = Diligent.Core.FixedList<int, Diligent.Core.Buffer4<int>>;

namespace Diligent.Core.Tests;

/// The inline fixed capacity list.
public class FixedListTests
{
    /// `Small` above is the alias the Beef wrote as `FixedList&lt;int, const 4&gt;`. Both real uses in
    /// the engine are behind an alias like it, which is why the longer type argument costs nothing
    /// at a call site.
    private const int SmallCapacity = 4;

    [Fact]
    public void ItStartsEmptyAndFillsToCapacity()
    {
        Small list = new Small();
        Assert.True(list.IsEmpty);
        Assert.Equal(0, list.Count);
        Assert.Equal(SmallCapacity, Small.Capacity);

        for (int i = 0; i < SmallCapacity; i++)
        {
            list.Add(i + 1);
        }

        Assert.False(list.IsEmpty);
        Assert.Equal(4, list.Count);
        Assert.Equal(1, list[0]);
        Assert.Equal(4, list[3]);
        Assert.Equal(4, list.Back);
    }

    /// PopBack returns the LAST element and shortens by one.
    ///
    /// Worth its own case: the obvious way to write it reads one past the end before
    /// decrementing, which returns whatever the next slot happens to hold and looks right on a
    /// zeroed array.
    [Fact]
    public void PopBackReturnsTheLastElement()
    {
        Small list = new Small();
        list.Add(10);
        list.Add(20);
        list.Add(30);

        Assert.True(list.PopBack() == 30, "the last element, not the slot after it");
        Assert.Equal(2, list.Count);
        Assert.Equal(20, list.Back);

        Assert.Equal(20, list.PopBack());
        Assert.Equal(10, list.PopBack());
        Assert.True(list.IsEmpty);
    }

    [Fact]
    public void ConstructingFromOneItemAndFromASpan()
    {
        Small single = new Small(7);
        Assert.Equal(1, single.Count);
        Assert.Equal(7, single[0]);

        Small fromSpan = new Small(new[] { 1, 2, 3 });
        Assert.Equal(3, fromSpan.Count);
        Assert.Equal(3, fromSpan[2]);
    }

    [Fact]
    public void AddRangeAppendsAndSetRangeReplaces()
    {
        Small list = new Small();

        list.AddRange(new[] { 1, 2 });
        list.AddRange(new[] { 3, 4 });
        Assert.Equal(4, list.Count);
        Assert.Equal(4, list[3]);

        list.SetRange(new[] { 3, 4 });
        Assert.True(list.Count == 2, "SetRange replaces rather than appending");
        Assert.Equal(3, list[0]);
    }

    /// Clearing zeroes the storage as well as the count, so a cleared list holds no stale
    /// reference to something the caller then freed.
    [Fact]
    public void ClearForgetsTheContents()
    {
        Small list = new Small();
        list.Add(1);
        list.Add(2);
        list.Clear();

        Assert.True(list.IsEmpty);
        Assert.Equal(0, list.Count);

        list.Count = 2; // reach past the live range at the storage
        Assert.True(list[0] == 0, "and the storage was zeroed");
        Assert.Equal(0, list[1]);
    }

    [Fact]
    public void IndexingWritesThrough()
    {
        Small list = new Small();
        list.Add(1);
        list.Add(2);

        list[0] = 99;
        Assert.Equal(99, list[0]);

        list[1]++; // through the ref accessor
        Assert.Equal(3, list[1]);
    }

    [Fact]
    public void EnumeratingWalksOnlyTheLiveRange()
    {
        Small list = new Small();
        list.Add(5);
        list.Add(6);
        list.Add(7);

        List<int> seen = new List<int>();
        foreach (int value in list)
        {
            seen.Add(value);
        }

        Assert.True(seen.Count == 3, $"walked {seen.Count} of a 4 capacity list holding 3");
        Assert.Equal(5, seen[0]);
        Assert.Equal(7, seen[2]);

        // And an empty list yields nothing rather than its zeroed capacity.
        Small empty = new Small();
        int count = 0;
        foreach (int value in empty)
        {
            count++;
        }

        Assert.Equal(0, count);
    }

    /// A copy is INDEPENDENT: the storage is inline, so mutating one must not touch the other.
    /// This is what makes it safe to hold one by value in a descriptor, and it is the property an
    /// InlineArray buffer has to preserve now that the capacity is a type rather than a constant.
    [Fact]
    public void ACopyDoesNotShareStorage()
    {
        Small original = new Small();
        original.Add(1);
        original.Add(2);

        Small copy = original;
        copy.Add(3);
        copy[0] = 99;

        Assert.True(original.Count == 2, "the original kept its own count");
        Assert.True(original[0] == 1, "and its own elements");
        Assert.Equal(3, copy.Count);
        Assert.Equal(99, copy[0]);
    }

    [Fact]
    public void EqualityComparesTheLiveRange()
    {
        Small a = new Small();
        a.Add(1);
        a.Add(2);
        Small b = new Small();
        b.Add(1);
        b.Add(2);
        Small c = new Small();
        c.Add(1);

        Assert.True(a == b);
        Assert.False(a == c, "a different count is not equal");

        c.Add(3);
        Assert.False(a == c, "same count, different contents");
    }

    /// The span sees the live range and writes through to the list's own storage.
    [Fact]
    public void AsSpanCoversTheLiveRange()
    {
        Small list = new Small();
        list.Add(1);
        list.Add(2);
        list.Add(3);

        Span<int> span = list.AsSpan();
        Assert.Equal(3, span.Length);
        span[0] = 42;
        Assert.True(list[0] == 42, "the span writes through");
    }

    /// The capacity is read back from the buffer's size, so a buffer of a different width has to
    /// give a different capacity for the same element type.
    [Fact]
    public void TheCapacityComesFromTheBuffer()
    {
        Assert.Equal(2, FixedList<int, Buffer2<int>>.Capacity);
        Assert.Equal(8, FixedList<int, Buffer8<int>>.Capacity);
        Assert.Equal(32, FixedList<int, Buffer32<int>>.Capacity);
        Assert.Equal(8, FixedList<double, Buffer8<double>>.Capacity);
    }

    [Fact]
    public void OverrunningTheCapacityThrows()
    {
        Small list = new Small();
        for (int i = 0; i < SmallCapacity; i++)
        {
            list.Add(i);
        }

        Assert.Throws<InvalidOperationException>(() => list.Add(5));
        Assert.Throws<InvalidOperationException>(() => new Small().AddRange(new[] { 1, 2, 3, 4, 5 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = new Small()[0]; });
        Assert.Throws<InvalidOperationException>(() => new Small().PopBack());
    }

    /// A buffer answers for the whole of its inline storage through IInlineBuffer, which is how
    /// code holding only a BOXED value (the editor's field source, reading a curve by reflection)
    /// reaches elements reflection cannot see: it finds one field, the first element.
    [Fact]
    public void ABufferReadsOutAndFillsThroughItsInterfaceWhileBoxed()
    {
        Buffer4<int> buffer = new Buffer4<int>();
        buffer[0] = 7;
        buffer[3] = 9;
        Assert.Equal([7, 0, 0, 9], buffer.ToArray());
        Assert.Equal(4, buffer.Capacity);
        Assert.Equal(8, new Buffer8<int>().Capacity);
        Assert.Equal(32, new Buffer32<int>().Capacity);

        // Boxed, as reflection hands one back: the call reaches the box's own storage, so the
        // caller puts the box back where it came from.
        IInlineBuffer<int> boxed = new Buffer4<int>();
        Assert.Equal(3, boxed.Fill(new[] { 1, 2, 3 }));
        Assert.Equal([1, 2, 3, 0], boxed.ToArray());

        // More than fits is kept to the capacity, and the box carries what landed.
        Assert.Equal(4, boxed.Fill(new[] { 5, 6, 7, 8, 9 }));
        Assert.Equal([5, 6, 7, 8], boxed.ToArray());
        Assert.Equal([5, 6, 7, 8], ((Buffer4<int>)boxed).ToArray());
    }
}
