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
/// Every case here uses an INSTANCE registry and a hand written serializable, so nothing touches
/// the process-wide one and nothing waits on a generated registration. The Beef's three cases
/// that do ([SerializableRegistry]'s generated RegisterAll finding every declared type, creating
/// those types by id, and only attributed types being registered) land with the generator.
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
