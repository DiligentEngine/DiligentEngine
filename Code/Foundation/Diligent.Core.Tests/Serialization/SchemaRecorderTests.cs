using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// SchemaRecorder: what a Serialize body writes, recorded in order with kinds, defaults, nesting,
/// text, guids, blobs and the versioned payload's chain: the wire format taken from the writer.
public class SchemaRecorderTests
{
    [Fact]
    public void ABodysKeysKindsDefaultsAndNestingAreRecordedInWriteOrder()
    {
        SchemaRecorder ar = new SchemaRecorder();
        Assert.Equal(SerializeMode.Write, ar.Mode);
        Probe probe = new Probe();
        probe.Serialize(ar);
        Assert.True(ar.IsOk);

        SchemaNode root = ar.Root;
        Assert.Equal(SchemaNodeKind.Object, root.Kind);
        Assert.Equal(11, root.Children.Count);

        // Order is the writer's order, and the enum is what the writer wrote: a byte with value 2.
        Assert.Equal("motion", root.At(0)!.Key);
        Assert.Equal(SchemaNodeKind.Scalar, root.At(0)!.Kind);
        Assert.Equal(ScalarKind.UInt8, root.At(0)!.Scalar);
        Assert.Equal("2", root.At(0)!.Value);
        Assert.Equal("speed", root.At(1)!.Key);
        Assert.Equal(ScalarKind.Float32, root.At(1)!.Scalar);
        Assert.Equal("1.5", root.At(1)!.Value);
        Assert.Equal(ScalarKind.Bool, root.Find("on")!.Scalar);
        Assert.Equal("true", root.Find("on")!.Value);
        Assert.Equal(ScalarKind.Int64, root.Find("big")!.Scalar);
        Assert.Equal("-7", root.Find("big")!.Value);
        Assert.Equal(ScalarKind.UInt16, root.Find("small")!.Scalar);
        Assert.Equal("65535", root.Find("small")!.Value);

        // Text and guid are first class.
        Assert.Equal(SchemaNodeKind.Text, root.Find("name")!.Kind);
        Assert.Equal("lamp", root.Find("name")!.Value);
        Assert.Equal(SchemaNodeKind.Guid, root.Find("id")!.Kind);
        Assert.Equal("855ffed4-4da7-4fa0-9756-a95c6c842890", root.Find("id")!.Value);

        // A nested object carries its own fields.
        SchemaNode? inner = root.Find("inner");
        Assert.NotNull(inner);
        Assert.Equal(SchemaNodeKind.Object, inner.Kind);
        Assert.Equal(2, inner.Children.Count);
        Assert.Equal("depth", inner.At(0)!.Key);
        Assert.Equal("3", inner.At(0)!.Value);
        Assert.Equal("lit", inner.At(1)!.Key);
        Assert.Equal("false", inner.At(1)!.Value);

        // An array records its count and every element written, unkeyed.
        SchemaNode? weights = root.Find("weights");
        Assert.NotNull(weights);
        Assert.Equal(SchemaNodeKind.Array, weights.Kind);
        Assert.Equal(2u, weights.Count);
        Assert.Equal(2, weights.Children.Count);
        Assert.Equal(string.Empty, weights.At(0)!.Key);
        Assert.Equal(ScalarKind.Float32, weights.At(0)!.Scalar);
        Assert.Equal("0.75", weights.At(1)!.Value);

        SchemaNode? items = root.Find("items");
        Assert.NotNull(items);
        Assert.Equal(2u, items.Count);
        Assert.Equal(2, items.Children.Count);
        Assert.Equal(SchemaNodeKind.Object, items.At(1)!.Kind);
        Assert.Equal("3", items.At(1)!.Find("depth")!.Value);

        // A blob records its size only.
        Assert.Equal(SchemaNodeKind.Blob, root.Find("bytes")!.Kind);
        Assert.Equal(5, root.Find("bytes")!.BlobSize);
        Assert.Null(root.Find("nobody"));
        Assert.Null(root.At(11));

        // Nothing was versioned.
        Assert.True(ar.VersionChain.IsEmpty);
    }

    [Fact]
    public void AVersionedPayloadsChainIsRecordedAsPushedAndTheFieldsFollowTheDataVersionsArray()
    {
        SchemaRecorder ar = new SchemaRecorder();
        VersionedPayload.Begin(ar, 0xABCDUL, 4);
        int depth = 9;
        SerializeValue(ar, "depth", ref depth);
        VersionedPayload.End(ar);
        Assert.True(ar.IsOk);

        // The chain: the concrete type's id and its data version.
        Assert.Equal(1, ar.VersionChain.Length);
        Assert.Equal(0xABCDUL, ar.VersionChain[0].TypeId);
        Assert.Equal(4u, ar.VersionChain[0].Version);

        // And the recording shows what the wire carries first: the dataVersions array of type and
        // version pairs, written flat per entry, then the body's fields.
        SchemaNode root = ar.Root;
        Assert.Equal(2, root.Children.Count);
        Assert.Equal("dataVersions", root.At(0)!.Key);
        Assert.Equal(SchemaNodeKind.Array, root.At(0)!.Kind);
        Assert.Equal(1u, root.At(0)!.Count);
        Assert.Equal(2, root.At(0)!.Children.Count);
        Assert.Equal("type", root.At(0)!.At(0)!.Key);
        Assert.Equal(ScalarKind.UInt64, root.At(0)!.At(0)!.Scalar);
        Assert.Equal(
            0xABCDUL.ToString(CultureInfo.InvariantCulture), root.At(0)!.At(0)!.Value);
        Assert.Equal("version", root.At(0)!.At(1)!.Key);
        Assert.Equal("depth", root.At(1)!.Key);
        Assert.Equal("9", root.At(1)!.Value);

        // A second, inner versioned payload does not replace the outermost chain.
        SchemaRecorder nested = new SchemaRecorder();
        ReadOnlySpan<SerializedDataVersion> outer =
        [
            new SerializedDataVersion(111, 3),
            new SerializedDataVersion(222, 5),
        ];
        nested.PushVersionScope(outer);
        ReadOnlySpan<SerializedDataVersion> innerChain = [new SerializedDataVersion(333, 1)];
        nested.PushVersionScope(innerChain);
        nested.PopVersionScope();
        nested.PopVersionScope();
        Assert.Equal(2, nested.VersionChain.Length);
        Assert.Equal(222UL, nested.VersionChain[1].TypeId);
    }

    [Fact]
    public void ScalarTextSpellsEveryKindTheWayADefaultReads()
    {
        Assert.Equal("true", Text(true, ScalarKind.Bool));
        Assert.Equal("-3", Text((sbyte)-3, ScalarKind.Int8));
        Assert.Equal("200", Text((byte)200, ScalarKind.UInt8));
        Assert.Equal("-300", Text((short)-300, ScalarKind.Int16));
        Assert.Equal("60000", Text((ushort)60000, ScalarKind.UInt16));
        Assert.Equal("-70000", Text(-70000, ScalarKind.Int32));
        Assert.Equal("4000000000", Text(4000000000u, ScalarKind.UInt32));
        Assert.Equal("-5000000000", Text(-5000000000L, ScalarKind.Int64));
        Assert.Equal("18000000000000000000", Text(18000000000000000000UL, ScalarKind.UInt64));
        Assert.Equal("0.5", Text(0.5f, ScalarKind.Float32));
        Assert.Equal("-2.25", Text(-2.25, ScalarKind.Float64));

        // A float that has no short decimal still reads as the float it is, not its double
        // widening.
        Assert.Equal("0.1", Text(0.1f, ScalarKind.Float32));
    }

    /// The Beef took a `void*`; this takes the value's own bytes, which is what the interface
    /// moves everywhere else.
    private static string Text<T>(T value, ScalarKind kind)
        where T : unmanaged =>
        SchemaRecorder.ScalarText(MemoryMarshal.AsBytes(new Span<T>(ref value)), kind);

    private enum Motion : byte
    {
        Static = 0,
        Kinematic = 1,
        Dynamic = 2,
    }

    internal struct Inner : ISerializable
    {
        public int Depth = 3;
        public bool Lit;

        public Inner()
        {
        }

        public void Serialize(ISerializer ar)
        {
            ar.BeginObject();
            SerializeValue(ar, "depth", ref Depth);
            SerializeValue(ar, "lit", ref Lit);
            ar.EndObject();
        }
    }

    private sealed class Probe
    {
        public Motion Motion { get; set; } = Motion.Dynamic;

        public float Speed = 1.5f;

        public bool On = true;

        public long Big = -7;

        public ushort Small = 65535;

        public string Name { get; set; } = "lamp";

        public Guid Id { get; set; } = Guid.Parse("855ffed4-4da7-4fa0-9756-a95c6c842890");

        public Inner Inner = new Inner();

        public List<float> Weights { get; } = [0.25f, 0.75f];

        public List<Inner> Items { get; } = [new Inner(), new Inner()];

        public byte[] Bytes { get; } = new byte[5];

        /// The body writes an enum as a raw byte, the way real components do.
        public void Serialize(ISerializer ar)
        {
            byte motion = (byte)Motion;
            SerializeValue(ar, "motion", ref motion);
            Motion = (Motion)motion;
            SerializeValue(ar, "speed", ref Speed);
            SerializeValue(ar, "on", ref On);
            SerializeValue(ar, "big", ref Big);
            SerializeValue(ar, "small", ref Small);

            ar.Key("name");
            string name = Name;
            ar.Text(ref name);
            Name = name;

            Guid id = Id;
            SerializeValue(ar, "id", ref id);
            Id = id;

            ar.Key("inner");
            Inner.Serialize(ar);

            ar.Key("weights");
            SerializeList(ar, Weights);

            ar.Key("items");
            uint count = (uint)Items.Count;
            ar.BeginArray(ref count);

            // Through a span, because a C# List indexer hands back a copy and the Beef's handed
            // back a reference. Writing would be the same either way; reading would not.
            Span<Inner> items = CollectionsMarshal.AsSpan(Items);
            for (int i = 0; i < items.Length; i++)
            {
                items[i].Serialize(ar);
            }

            ar.EndArray();

            ar.Key("bytes");
            ar.Blob(Bytes);
        }
    }
}
