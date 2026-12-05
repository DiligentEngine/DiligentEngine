using Diligent.Core.Serialization;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// A generated body covers the INHERITED fields as well as the declared ones.
///
/// It did not, and that failed silently: a derived type wrote only its own fields, and a binary
/// read is positional, so the base state was gone with nothing reporting a problem. The resource
/// types lean on this shape throughout, so it is worth pinning down rather than trusting.
public class InheritedSerializeTests
{
    [Fact]
    public void EveryLevelOfTheChainRoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        InheritedLeaf source = new InheritedLeaf
        {
            RootId = 7,
            RootName = "root",
            MiddleWeight = 2.5f,
            LeafPosition = new Float3(1.0f, 2.0f, 3.0f),
            LeafEnabled = true,
        };

        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        InheritedLeaf target = new InheritedLeaf();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        Serialize(reader, (ISerializable)target);
        Assert.True(reader.IsOk);

        Assert.Equal(7, target.RootId);
        Assert.Equal("root", target.RootName);
        Assert.Equal(2.5f, target.MiddleWeight);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), target.LeafPosition);
        Assert.True(target.LeafEnabled);
    }

    /// A list field round trips through the counted array path. It did not compile at all before:
    /// a List is a reference type, and the reference overload takes the object, so a generated
    /// body naming one failed to build.
    [Fact]
    public void ListFieldsRoundTrip()
    {
        MemoryStream stream = new MemoryStream();
        ListSample source = new ListSample { Head = 3, Tail = "after" };
        source.Blob.AddRange([1, 2, 255]);
        source.Counts.AddRange([-7, 70000]);
        source.Weights.AddRange([0.5f, 2.25f]);
        source.Points.AddRange([new Float3(1, 2, 3), new Float3(4, 5, 6)]);

        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        ListSample target = new ListSample();

        // Pre-populated, to prove a read CLEARS rather than appends.
        target.Blob.Add(99);
        target.Counts.Add(99);

        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        Serialize(reader, (ISerializable)target);
        Assert.True(reader.IsOk);

        Assert.Equal(3, target.Head);
        Assert.Equal([1, 2, 255], target.Blob);
        Assert.Equal([-7, 70000], target.Counts);
        Assert.Equal([0.5f, 2.25f], target.Weights);
        Assert.Equal(new Float3(4, 5, 6), target.Points[1]);
        Assert.Equal("after", target.Tail);
    }

    /// An empty list is still written, so the field after it stays aligned in a positional
    /// format.
    [Fact]
    public void AnEmptyListStillOccupiesItsPlace()
    {
        MemoryStream stream = new MemoryStream();
        {
            ListSample source = new ListSample { Head = 11, Tail = "tail" };
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        ListSample target = new ListSample();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        Serialize(reader, (ISerializable)target);

        Assert.True(reader.IsOk);
        Assert.Equal(11, target.Head);
        Assert.Empty(target.Blob);
        Assert.Equal("tail", target.Tail);
    }

    /// An inherited field is written ONCE, not once per level below it. Every type reports its
    /// inherited fields, so a walk without the declaring filter writes the root's fields three
    /// times over in this chain.
    [Fact]
    public void AnInheritedFieldIsWrittenExactlyOnce()
    {
        MemoryStream leaf = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(leaf, SerializeMode.Write);
            Serialize(writer, (ISerializable)new InheritedLeaf());
        }

        MemoryStream middle = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(middle, SerializeMode.Write);
            Serialize(writer, (ISerializable)new InheritedMiddle());
        }

        MemoryStream root = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(root, SerializeMode.Write);
            Serialize(writer, (ISerializable)new InheritedRoot());
        }

        // Each level adds exactly its own fields: middle adds one float over root, and leaf adds
        // a Float3 and a bool over middle.
        Assert.Equal(root.Size() + 4, middle.Size());
        Assert.Equal(middle.Size() + 12 + 1, leaf.Size());
    }

    /// The base's fields come FIRST. A positional format has no names to resynchronise on, so the
    /// order the chain is walked in is part of the format: reading a leaf's bytes as its own base
    /// must produce the base's values rather than garbage.
    [Fact]
    public void TheBaseIsWrittenBeforeTheDerivedFields()
    {
        MemoryStream stream = new MemoryStream();
        {
            InheritedLeaf source = new InheritedLeaf
            {
                RootId = 99,
                RootName = "prefix",
                MiddleWeight = 4.5f,
            };

            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
        }

        // Read the leaf's payload as the MIDDLE type. It is a prefix of the leaf's, so every
        // field the middle knows about lands correctly and the leaf's extra bytes are simply left
        // unread.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        InheritedMiddle target = new InheritedMiddle();
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        Serialize(reader, (ISerializable)target);

        Assert.True(reader.IsOk);
        Assert.Equal(99, target.RootId);
        Assert.Equal("prefix", target.RootName);
        Assert.Equal(4.5f, target.MiddleWeight);
    }
}
