using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Core.Tests;

/// The registry, and the polymorphic load it exists for.
///
/// Most cases here use an INSTANCE registry and a hand written serializable, so nothing touches
/// the process-wide one. The three at the end are the generated registry's, and they do touch it:
/// nothing else in the suite installs anything there, and the cases of one class run one at a
/// time.
public class SerializableRegistryTests
{
    private const ulong SampleId = 0x5A;
    private const ulong OtherId = 0x5B;

    /// A held id keeps its constructor: registered again, even with another constructor (another
    /// library's copy), it changes nothing, and the registration observer hears only the first.
    [Fact]
    public void AHeldTypeIdKeepsItsConstructor()
    {
        SerializableRegistry registry = new SerializableRegistry();
        int heard = 0;
        registry.SetRegistrationObserver(id => heard++);

        registry.Register(SampleId, () => new HandWrittenSample());
        registry.Register(SampleId, () => new HandWrittenSample());

        // Another type under the held id.
        registry.Register(SampleId, () => new StaleVersionSample());

        Assert.Equal(1, heard);
        Assert.Equal(1, registry.Count);

        ISerializable? made = registry.Create(SampleId);
        Assert.NotNull(made);
        Assert.IsType<HandWrittenSample>(made);

        registry.SetRegistrationObserver(null);
        registry.Register(OtherId, () => new StaleVersionSample());
        Assert.Equal(1, heard);
        Assert.Equal(2, registry.Count);
    }

    /// A payload written by a build that had a type this one does not is the ordinary case, not an
    /// error. It answers null so the caller can skip the framed region.
    [Fact]
    public void AnUnknownIdCreatesNothing()
    {
        SerializableRegistry registry = new SerializableRegistry();
        registry.Register(SampleId, () => new HandWrittenSample());

        Assert.Null(registry.Create(0));
        Assert.False(registry.IsRegistered(0));
        Assert.True(registry.IsRegistered(SampleId));
    }

    /// What a host needs in order to reverse what a module added: the ids, and the ability to
    /// take one back or forget them all.
    [Fact]
    public void TheIdsCanBeListedTakenBackAndForgotten()
    {
        SerializableRegistry registry = new SerializableRegistry();
        registry.Register(SampleId, () => new HandWrittenSample());
        registry.Register(OtherId, () => new StaleVersionSample());

        List<ulong> ids = [];
        registry.CopyIds(ids);
        Assert.Equal(2, ids.Count);
        Assert.Contains(SampleId, ids);
        Assert.Contains(OtherId, ids);

        Assert.True(registry.Unregister(SampleId));
        Assert.False(registry.Unregister(SampleId), "it is already gone");
        Assert.Null(registry.Create(SampleId));
        Assert.Equal(1, registry.Count);

        registry.Clear();
        Assert.Equal(0, registry.Count);
        Assert.Null(registry.Create(OtherId));
    }

    /// The process-wide registry is one table, and it is the same one every time it is asked for.
    [Fact]
    public void TheGlobalRegistryIsOneTable()
    {
        Assert.Same(GlobalSerializableRegistry.Current, GlobalSerializableRegistry.Current);
    }

    /// The whole point: a stream records which type wrote it, and the reader reconstructs that
    /// type without naming it.
    [Fact]
    public void APayloadRoundTripsWithoutTheReaderNamingTheType()
    {
        SerializableRegistry registry = new SerializableRegistry();
        registry.Register(SampleId, () => new HandWrittenSample());

        MemoryStream stream = new MemoryStream();
        {
            HandWrittenSample source = new HandWrittenSample { Celsius = 21.5f };

            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ulong typeId = SampleId;
            Serialize(writer, ref typeId);
            writer.BeginFramedRegion();
            Serialize(writer, source);
            writer.EndFramedRegion();
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ulong typeId = 0;
            Serialize(reader, ref typeId);

            ISerializable? loaded = registry.Create(typeId);
            Assert.NotNull(loaded);

            reader.BeginFramedRegion();
            Serialize(reader, loaded);
            reader.EndFramedRegion();
            Assert.True(reader.IsOk);

            // Only now does the test name the type, to check the answer.
            HandWrittenSample sample = Assert.IsType<HandWrittenSample>(loaded);
            Assert.Equal(21.5f, sample.Celsius);
        }
    }

    /// The generated RegisterAll finds every serialized type the project declares, with nothing
    /// listed anywhere by hand. That is the whole reason the registry is generated: a
    /// hand-maintained list is a second place to update and a silent failure when someone
    /// forgets, because the type simply never loads.
    [Fact]
    public void RegisterAllFindsEveryDeclaredType()
    {
        GlobalSerializableRegistry.Current.Clear();
        Assert.Equal(0, GlobalSerializableRegistry.Current.Count);

        TestSerializables.RegisterAll();

        Assert.True(
            GlobalSerializableRegistry.Current.IsRegistered(SerializableSample.StableTypeId));
        Assert.True(GlobalSerializableRegistry.Current.IsRegistered(VersionedSample.StableTypeId));

        // Every serialized type in the project, not only the two this case names.
        Assert.True(GlobalSerializableRegistry.Current.Count >= 2);
    }

    [Fact]
    public void CreatesByTypeId()
    {
        TestSerializables.RegisterAll();

        ISerializable? created =
            GlobalSerializableRegistry.Current.Create(SerializableSample.StableTypeId);
        Assert.IsType<SerializableSample>(created);

        ISerializable? versioned =
            GlobalSerializableRegistry.Current.Create(VersionedSample.StableTypeId);
        Assert.IsType<VersionedSample>(versioned);
    }

    /// Only what carries the attribute is registered. A hand-written ISerializable is
    /// serializable but not constructible by id, because nothing recorded an id for it.
    [Fact]
    public void OnlyAttributedTypesAreRegistered()
    {
        TestSerializables.RegisterAll();
        Assert.Null(GlobalSerializableRegistry.Current.Create(
            TypeId.Of("Diligent.Core.Tests.HandWrittenSample")));
    }

    /// A type this build does not have is skipped whole rather than desyncing the stream, which
    /// is what the framed region buys.
    [Fact]
    public void AnUnknownPayloadIsSkippedAndTheStreamContinues()
    {
        SerializableRegistry registry = new SerializableRegistry();

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);

            // Pretend a future build wrote a type this one has never heard of.
            ulong typeId = 0xABCDEF;
            Serialize(writer, ref typeId);
            writer.BeginFramedRegion();
            for (int i = 0; i < 12; i++)
            {
                int junk = i;
                Serialize(writer, ref junk);
            }

            writer.EndFramedRegion();

            int trailer = 555;
            Serialize(writer, ref trailer);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ulong typeId = 0;
            Serialize(reader, ref typeId);
            Assert.Null(registry.Create(typeId));

            reader.BeginFramedRegion();
            reader.EndFramedRegion();

            int trailer = 0;
            Serialize(reader, ref trailer);
            Assert.True(reader.IsOk);
            Assert.Equal(555, trailer);
        }
    }
}
