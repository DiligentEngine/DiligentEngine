using System;
using Diligent.Core.Serialization;
using Xunit;
using BinaryReader = Diligent.Core.IO.BinaryReader;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// The generated walker: the field list a type is serialized by is read off its declaration
/// rather than written out by hand.
public class GeneratedSerializeTests
{
    private static readonly Guid SampleGuid = Guid.Parse("2f1b8c74-9a3d-4e51-b6f0-1c2d3e4f5a6b");

    [Fact]
    public void AGeneratedBodyRoundTripsEveryField()
    {
        MemoryStream stream = new MemoryStream();
        SerializableSample source = Filled();

        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        SerializableSample target = new SerializableSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(-42, target.Id);
        Assert.Equal(1.5f, target.Weight);
        Assert.True(target.Enabled);
        Assert.Equal(SampleKind.Beta, target.Kind);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), target.Position);
        Assert.Equal(SampleGuid, target.Id2);
        Assert.Equal("generated", target.Name);
    }

    /// A type's AfterRead runs once a read has filled its fields, and never on a write: the hook a
    /// record brings data stored under an older rule in line with.
    [Fact]
    public void AfterReadRunsOnceTheFieldsAreRead()
    {
        MemoryStream stream = new MemoryStream();
        AfterReadSample source = new AfterReadSample { Value = 7 };
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, source.ReadCount);

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        AfterReadSample target = new AfterReadSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(1, target.ReadCount);
        Assert.Equal(7, target.ValueSeen);
        Assert.Equal(1u, target.VersionSeen);
    }

    /// Applying the attribute is what makes the type serializable: nothing in the type says so,
    /// and the interface is added by the same pass that emits the body.
    [Fact]
    public void TheAttributeAddsTheInterface()
    {
        // The assignment is the assertion: it compiles only because the attribute added the
        // interface, since nothing in SerializableSample declares it.
        ISerializable asInterface = new SerializableSample();
        Assert.NotNull(asInterface);
    }

    /// FIELD ORDER IS THE BINARY FORMAT. This reads the stream back by hand, in declaration
    /// order, so reordering the fields of SerializableSample fails here rather than silently
    /// changing what every stored file means.
    [Fact]
    public void FieldsAreWalkedInDeclarationOrder()
    {
        MemoryStream stream = new MemoryStream();
        SerializableSample source = Filled();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);

        Assert.True(reader.Read(out int id));
        Assert.True(reader.Read(out float weight));
        Assert.True(reader.Read(out bool enabled));
        Assert.True(reader.Read(out short kind));
        Assert.True(reader.Read(out float x));
        Assert.True(reader.Read(out float y));
        Assert.True(reader.Read(out float z));
        Assert.True(reader.Read(out Guid guid));
        Assert.True(reader.ReadString(out string name));

        Assert.Equal(-42, id);
        Assert.Equal(1.5f, weight);
        Assert.True(enabled);
        Assert.Equal(300, kind);
        Assert.Equal(1.0f, x);
        Assert.Equal(2.0f, y);
        Assert.Equal(3.0f, z);
        Assert.Equal(SampleGuid, guid);
        Assert.Equal("generated", name);
        Assert.True(reader.IsOk);
        Assert.Equal(stream.Size(), stream.Tell());
    }

    /// The type carries its own stable id and version, both emitted by the generator.
    ///
    /// The id assertions are the one check that the generator's FNV and Core's TypeId.Of are the
    /// same function: the generator cannot reference Core, so it carries its own copy of the
    /// hash, and a disagreement between them would not break a build, it would orphan every
    /// asset already written.
    [Fact]
    public void TheTypeCarriesItsIdAndVersion()
    {
        Assert.Equal(0u, SerializableSample.DataVersion);
        Assert.Equal(3u, VersionedSample.DataVersion);

        Assert.Equal(
            SerializableSample.StableTypeId,
            TypeId.Of("Diligent.Core.Tests.SerializableSample"));
        Assert.Equal(
            VersionedSample.StableTypeId, TypeId.Of("Diligent.Core.Tests.VersionedSample"));
        Assert.NotEqual(SerializableSample.StableTypeId, VersionedSample.StableTypeId);
        Assert.NotEqual(0UL, SerializableSample.StableTypeId);
    }

    /// A derived type declares its OWN identity and version, hiding the base's: a stored subclass
    /// is its own type, not its base saved under a different name.
    [Fact]
    public void ADerivedTypeCarriesItsOwnIdentity()
    {
        Assert.Equal(InheritedLeaf.StableTypeId, TypeId.Of("Diligent.Core.Tests.InheritedLeaf"));
        Assert.NotEqual(InheritedRoot.StableTypeId, InheritedLeaf.StableTypeId);
    }

    /// The opt-out. A derived quantity must not be stored, or a hand-edited file could contradict
    /// itself.
    [Fact]
    public void AHandWrittenBodyStillWins()
    {
        MemoryStream stream = new MemoryStream();
        HandWrittenSample source = new HandWrittenSample { Celsius = 100.0f };
        Assert.Equal(212.0f, source.Fahrenheit);

        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
        }

        Assert.Equal(4, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        HandWrittenSample target = new HandWrittenSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
        }

        Assert.Equal(100.0f, target.Celsius);
        Assert.Equal(212.0f, target.Fahrenheit);
    }

    /// A list of values round trips through the counted-array path, which is the branch a List
    /// field takes rather than the object one.
    [Fact]
    public void AListFieldRoundTripsItsElements()
    {
        MemoryStream stream = new MemoryStream();
        ListSample source = new ListSample { Head = 3, Tail = "end" };
        source.Blob.AddRange([1, 2, 3]);
        source.Counts.AddRange([10, 20]);
        source.Weights.Add(0.5f);
        source.Points.Add(new Float3(1.0f, 2.0f, 3.0f));

        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            Serialize(writer, (ISerializable)source);
            Assert.True(writer.IsOk);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        ListSample target = new ListSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(3, target.Head);
        Assert.Equal([1, 2, 3], target.Blob);
        Assert.Equal([10, 20], target.Counts);
        Assert.Equal(0.5f, Assert.Single(target.Weights));
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), Assert.Single(target.Points));
        Assert.Equal("end", target.Tail);
    }

    private static SerializableSample Filled() => new SerializableSample
    {
        Id = -42,
        Weight = 1.5f,
        Enabled = true,
        Kind = SampleKind.Beta,
        Position = new Float3(1.0f, 2.0f, 3.0f),
        Id2 = SampleGuid,
        Name = "generated",
    };
}
