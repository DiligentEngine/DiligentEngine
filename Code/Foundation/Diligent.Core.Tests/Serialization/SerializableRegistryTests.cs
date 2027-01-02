namespace Diligent.Core.Tests;

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Diligent.Core.Serialization;
using Xunit;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;
using Math = Diligent.Core.Math;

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

    /// TWO MODULES' RegisterAll AT ONCE, which is how the global table is really used: a module
    /// registers wherever it is first needed, so a loader thread and the main thread, or two test
    /// classes a runner started in parallel, insert at the same moment. A plain dictionary
    /// corrupted its buckets when they did, and the throw landed in whichever suite's case
    /// happened to be paired with the other.
    ///
    /// Written to actually CONTEND, since a gentler version of it passed on the broken registry:
    /// each writer is a thread of its own, they are let go together, and each inserts ids NO
    /// OTHER writer has, so every call is a real insert and the table resizes under all of them
    /// at once, which is the step that tore. A shared block after it contends the other path, the
    /// one where a held id keeps the constructor it has. The table must end with one entry per id,
    /// the observer must have heard each exactly once (it is called under the registry's gate,
    /// which is why its list here needs no lock of its own), and a reader on the lock-free path a
    /// deserialization takes must never see it broken. On the broken table this case does not
    /// come back AT ALL rather than failing: the reader spins in a bucket chain that now points
    /// at itself. A hang here is the table, not the test.
    [Fact]
    public async Task ManyThreadsRegisteringAtOnceLeaveOneEntryPerId()
    {
        const int Shared = 200;
        const int PerWriter = 4000;
        const int Rounds = 4;

        int writerCount = Math.Max(4, Environment.ProcessorCount);
        for (int round = 0; round < Rounds; round++)
        {
            SerializableRegistry registry = new SerializableRegistry();
            List<ulong> heard = [];
            registry.SetRegistrationObserver(heard.Add);

            bool registering = true;
            Task reader = Task.Run(
                () =>
                {
                    while (Volatile.Read(ref registering))
                    {
                        for (int i = 1; i <= Shared; i++)
                        {
                            _ = registry.IsRegistered((ulong)i);
                            _ = registry.Create((ulong)i);
                        }
                    }
                },
                TestContext.Current.CancellationToken);

            // Threads, not a Parallel.For: the barrier needs every writer to be running at once,
            // and a pool decides for itself how many of its iterations are.
            using Barrier together = new Barrier(writerCount);
            Thread[] writers = new Thread[writerCount];
            for (int w = 0; w < writerCount; w++)
            {
                int mine = w;
                writers[w] = new Thread(() =>
                {
                    ulong first = (ulong)(Shared + (mine * PerWriter) + 1);
                    together.SignalAndWait();
                    for (int i = 0; i < PerWriter; i++)
                    {
                        registry.Register(first + (ulong)i, () => new HandWrittenSample());
                    }

                    // And the contended path: ids every writer has.
                    for (int i = 1; i <= Shared; i++)
                    {
                        registry.Register((ulong)i, () => new HandWrittenSample());
                    }
                })
                { IsBackground = true };
            }

            foreach (Thread writer in writers)
            {
                writer.Start();
            }

            foreach (Thread writer in writers)
            {
                writer.Join();
            }

            Volatile.Write(ref registering, false);
            await reader;

            int expected = Shared + (writerCount * PerWriter);
            Assert.Equal(expected, registry.Count);
            Assert.Equal(expected, heard.Count);
            Assert.Equal(expected, new HashSet<ulong>(heard).Count);

            List<ulong> ids = [];
            registry.CopyIds(ids);
            Assert.Equal(expected, ids.Count);
            Assert.IsType<HandWrittenSample>(registry.Create(1));
            Assert.IsType<HandWrittenSample>(registry.Create((ulong)expected));
        }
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
