namespace Diligent.Core.Tests;

using System;
using System.Threading;
using System.Threading.Tasks;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using BinaryReader = Diligent.Core.IO.BinaryReader;
using BinaryWriter = Diligent.Core.IO.BinaryWriter;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SeekOrigin = System.IO.SeekOrigin;
using static Diligent.Core.Serialization.Serializing;
using Math = Diligent.Core.Math;

/// Version envelopes: the stamp that says which layout a payload was written under.
///
/// ONE supported layout per type. The stamp exists to REFUSE anything else, not to migrate it: a
/// reader that guessed at an older layout would decode the wrong fields and hand back a value
/// that looks perfectly plausible.
///
/// The cases that drive a GENERATED body are at the end: the envelope [Serialized] emits, and
/// the [Appended], [Retired] and [Renamed] fields a legacy reader decodes. Those rules live in
/// the generator; the ones before them are VersionedPayload's own, driven through hand written
/// envelopes, which is also the shape the generator has to emit.
public class VersionedPayloadTests
{
    [Fact]
    public void CurrentDataReadsBothFields()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            StaleVersionSample sample = new StaleVersionSample { Width = 7, Height = 11 };
            Serialize(writer, sample);
        }

        Assert.Equal(4 + (8 + 4) + 4 + 4, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        StaleVersionSample target = new StaleVersionSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, target);
        }

        Assert.Equal(7, target.Width);
        Assert.Equal(11, target.Height);
    }

    /// A payload written under an older version is REFUSED, not migrated.
    ///
    /// This is the whole bargain: bumping a data version means re-saving what was written under
    /// the old one. The alternative is a reader that quietly decodes the wrong fields, which fails
    /// much later and much less obviously.
    [Fact]
    public void StaleDataIsRefusedRatherThanMigrated()
    {
        MemoryStream old = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(old, SerializeMode.Write);
            StaleVersionSample sample = new StaleVersionSample
            {
                WriteVersion = 1,
                Width = 42,
                Height = 999,
            };
            Serialize(writer, sample);
        }

        Assert.Equal(0, old.Seek(0, SeekOrigin.Begin));
        StaleVersionSample target = new StaleVersionSample();
        BinarySerializer reader = new BinarySerializer(old, SerializeMode.Read);
        Serialize(reader, target);

        Assert.False(reader.IsOk, "the version one payload was refused");
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotSupported, error);
    }

    /// A chain carrying MORE entries than the type declares is refused too: it describes a type
    /// hierarchy this build does not have, so the fields after it are not ours to read.
    [Fact]
    public void AChainWithExtraEntriesIsRefused()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ReadOnlySpan<SerializedDataVersion> chain =
            [
                new SerializedDataVersion(
                    StaleVersionSample.StableTypeId, StaleVersionSample.CurrentVersion),
                new SerializedDataVersion(0xBA5E, 1),
            ];
            VersionedPayload.Begin(writer, chain);
            VersionedPayload.End(writer);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        VersionedPayload.Begin(
            reader, StaleVersionSample.StableTypeId, StaleVersionSample.CurrentVersion);
        Assert.False(reader.IsOk);
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotSupported, error);
        VersionedPayload.End(reader);
    }

    /// And a chain naming a DIFFERENT type: the right version of the wrong thing is still the
    /// wrong thing.
    [Fact]
    public void AChainNamingAnotherTypeIsRefused()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, 0xF00D, StaleVersionSample.CurrentVersion);
            VersionedPayload.End(writer);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        VersionedPayload.Begin(
            reader, StaleVersionSample.StableTypeId, StaleVersionSample.CurrentVersion);
        Assert.False(reader.IsOk);
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotSupported, error);
        VersionedPayload.End(reader);
    }

    /// A type stored under a FORMER name is the same type: a rename makes its old id an identity
    /// of the current one, so a payload saved before the move still reads.
    [Fact]
    public void AFormerIdentityIsAcceptedOnceTheRenameIsRegistered()
    {
        const string Former = "Diligent.Core.Tests.MovedSample";
        const string Current = "Diligent.Content.MovedSample";

        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedPayload.Begin(writer, TypeId.Of(Former), 2);
            VersionedPayload.End(writer);
        }

        // Without the rename, the stored id names a type this build does not have.
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            VersionedPayload.Begin(reader, TypeId.Of(Current), 2);
            Assert.False(reader.IsOk);
            VersionedPayload.End(reader);
        }

        SerializableRenames.Register(Former, Current);
        try
        {
            Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            VersionedPayload.Begin(reader, TypeId.Of(Current), 2);
            Assert.True(reader.IsOk, "the former identity is the same type");
            VersionedPayload.End(reader);

            Assert.True(SerializableRenames.TryCurrentName(Former, out string? current));
            Assert.Equal(Current, current);
            Assert.False(SerializableRenames.TryCurrentName(Current, out string? _));
        }
        finally
        {
            SerializableRenames.Clear();
        }
    }

    /// The renames go in FROM SEVERAL THREADS AT ONCE, which the table has to take for the same
    /// reason the registry does: what declares a rename is a module, and a module's startup runs
    /// wherever it is first needed. Each writer registers names no other writer has, so every
    /// call is a real insert into both tables and they resize under all of them; a reader asks
    /// for a name throughout, on the lock-free path a load takes. Every rename must read back
    /// from BOTH tables afterwards, by name and by id: a torn table loses one half or does not
    /// come back at all.
    ///
    /// In this class rather than one of its own because the table is process wide and this class
    /// clears it: the cases of one class run one at a time, so neither can clear what the other
    /// is asserting on.
    [Fact]
    public async Task RenamesRegisteredFromManyThreadsAllReadBack()
    {
        const int PerWriter = 2000;

        int writerCount = Math.Max(4, Environment.ProcessorCount);
        try
        {
            bool registering = true;
            Task reader = Task.Run(
                () =>
                {
                    while (Volatile.Read(ref registering))
                    {
                        _ = SerializableRenames.TryCurrentName(FormerOf(0, 0), out string? _);
                        _ = SerializableRenames.IsFormerId(
                            TypeId.Of(FormerOf(0, 0)), TypeId.Of(CurrentOf(0, 0)));
                    }
                },
                TestContext.Current.CancellationToken);

            using Barrier together = new Barrier(writerCount);
            Thread[] writers = new Thread[writerCount];
            for (int w = 0; w < writerCount; w++)
            {
                int mine = w;
                writers[w] = new Thread(() =>
                {
                    together.SignalAndWait();
                    for (int i = 0; i < PerWriter; i++)
                    {
                        SerializableRenames.Register(FormerOf(mine, i), CurrentOf(mine, i));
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

            for (int w = 0; w < writerCount; w++)
            {
                for (int i = 0; i < PerWriter; i++)
                {
                    string former = FormerOf(w, i);
                    string current = CurrentOf(w, i);
                    Assert.True(SerializableRenames.TryCurrentName(former, out string? found));
                    Assert.Equal(current, found);
                    Assert.True(
                        SerializableRenames.IsFormerId(TypeId.Of(former), TypeId.Of(current)));
                }
            }
        }
        finally
        {
            SerializableRenames.Clear();
        }
    }

    /// Outside any payload there is no version, and asking for one that is not in the chain
    /// answers zero rather than the concrete type's.
    [Fact]
    public void VersionIsZeroOutsideAScopeAndForAbsentTypes()
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        Assert.Equal(0u, ar.Version);
        Assert.Equal(0u, ar.VersionOf(12345));

        ReadOnlySpan<SerializedDataVersion> chain = [new SerializedDataVersion(777, 4)];
        ar.PushVersionScope(chain);
        Assert.Equal(4u, ar.Version);
        Assert.Equal(4u, ar.VersionOf(777));
        Assert.Equal(0u, ar.VersionOf(778));

        ar.PopVersionScope();
        Assert.Equal(0u, ar.Version);
    }

    /// Scopes nest, and leaving one restores the one outside it.
    [Fact]
    public void ScopesNestAndRestore()
    {
        MemoryStream stream = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);

        ReadOnlySpan<SerializedDataVersion> outer = [new SerializedDataVersion(1, 10)];
        ReadOnlySpan<SerializedDataVersion> inner = [new SerializedDataVersion(2, 20)];

        ar.PushVersionScope(outer);
        Assert.Equal(10u, ar.Version);

        ar.PushVersionScope(inner);
        Assert.Equal(20u, ar.Version);
        Assert.Equal(0u, ar.VersionOf(1));

        ar.PopVersionScope();
        Assert.Equal(10u, ar.Version);

        ar.PopVersionScope();
        Assert.Equal(0u, ar.Version);
    }

    /// A chain length that could not be real is a corrupt stream. Reading it out would desync
    /// everything after, so it fails instead.
    [Fact]
    public void AnImplausibleChainLengthFailsThePayload()
    {
        // Past the chain limit, though few enough that the reader takes the count unasked.
        MemoryStream stream = new MemoryStream();
        Assert.True(stream.WriteValue(100u));
        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));

        BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
        VersionedPayload.Begin(reader, 1, 1);
        Assert.False(reader.IsOk);
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.OutOfRange, error);
        Assert.Equal(0u, reader.Version);
        VersionedPayload.End(reader);

        // A count the bytes left cannot hold fails sooner, as the array's count.
        MemoryStream huge = new MemoryStream();
        Assert.True(huge.WriteValue(100000u));
        Assert.Equal(0, huge.Seek(0, SeekOrigin.Begin));

        BinarySerializer hugeReader = new BinarySerializer(huge, SerializeMode.Read);
        VersionedPayload.Begin(hugeReader, 1, 1);
        Assert.True(hugeReader.Status.TryGetError(out ErrorCode hugeError));
        Assert.Equal(ErrorCode.Internal, hugeError);
        Assert.Equal(0u, hugeReader.Version);
        VersionedPayload.End(hugeReader);
    }

    /// A LEGACY READER moves the floor: a stored version at or above it is accepted and the scope
    /// reports what the DATA said, so the body can branch; below the floor, and above the current
    /// version, are still refused.
    [Fact]
    public void ALegacyReaderAcceptsDownToItsFloorAndNoFurther()
    {
        const ulong Type = 0xFEED;
        const uint Current = 3;
        const uint Floor = 2;

        // At the floor: accepted, and the STORED version is what the body sees.
        MemoryStream atFloor = new MemoryStream();
        Write(atFloor, Floor);
        (bool floorOk, uint floorVersion) = Read(atFloor, Floor);
        Assert.True(floorOk, "a payload at the floor is accepted");
        Assert.Equal(Floor, floorVersion);

        // The current version still reads as itself.
        MemoryStream current = new MemoryStream();
        Write(current, Current);
        (bool currentOk, uint currentVersion) = Read(current, Floor);
        Assert.True(currentOk);
        Assert.Equal(Current, currentVersion);

        // BELOW the floor: refused, the reader having declared it cannot decode that layout.
        MemoryStream older = new MemoryStream();
        Write(older, Floor - 1);
        Assert.False(Read(older, Floor).Ok, "below the floor is still refused");

        // ABOVE the current version: refused whatever the floor says, since data from a later
        // build describes fields this one does not have.
        MemoryStream newer = new MemoryStream();
        Write(newer, Current + 1);
        Assert.False(Read(newer, Floor).Ok, "a future version is refused, floor or no floor");

        // And with NO floor the old rule holds exactly.
        MemoryStream strict = new MemoryStream();
        Write(strict, Floor);
        Assert.False(Read(strict, 0).Ok, "no floor means the current version alone");

        // A payload carrying exactly `stored` in its chain.
        static void Write(MemoryStream into, uint stored)
        {
            BinarySerializer writer = new BinarySerializer(into, SerializeMode.Write);
            ReadOnlySpan<SerializedDataVersion> chain =
                [new SerializedDataVersion(Type, stored)];
            VersionedPayload.Begin(writer, chain);
            VersionedPayload.End(writer);
        }

        // Reads it back under the floor, answering what the scope reported.
        static (bool Ok, uint Version) Read(MemoryStream from, uint floor)
        {
            Assert.Equal(0, from.Seek(0, SeekOrigin.Begin));
            BinarySerializer reader = new BinarySerializer(from, SerializeMode.Read);
            VersionedPayload.Begin(reader, Type, Current, floor);
            (bool, uint) answer = (reader.IsOk, reader.Version);
            VersionedPayload.End(reader);
            return answer;
        }
    }

    /// A type that keeps a legacy reader from version 0 reads its version 0 data: an envelope
    /// stamped 0, and on a keyed backend a payload with no envelope at all (stored before the type
    /// was versioned), the scope saying 0; without the reader both are refused.
    [Fact]
    public void ALegacyReaderFromVersionZeroReadsNeverVersionedData()
    {
        const ulong Type = 0xBEEF;

        // An envelope stamped 0, read by a type now at version 1.
        MemoryStream stamped = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stamped, SerializeMode.Write);
            VersionedPayload.Begin(writer, Type, 0);
            VersionedPayload.End(writer);
        }

        foreach (bool keeps in new[] { true, false })
        {
            Assert.Equal(0, stamped.Seek(0, SeekOrigin.Begin));
            BinarySerializer reader = new BinarySerializer(stamped, SerializeMode.Read);
            VersionedPayload.Begin(reader, Type, 1, 0, keeps);
            Assert.Equal(keeps, reader.IsOk);
            if (keeps)
            {
                Assert.Equal(0u, reader.Version);
            }

            VersionedPayload.End(reader);
        }

        // No envelope: the payload's own field alone, as the type wrote it before it had one.
        MemoryStream bare = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(bare, SerializeMode.Write);
            int value = 77;
            writer.Key("value");
            Serialize(writer, ref value);
        }

        Assert.Equal(0, bare.Seek(0, SeekOrigin.Begin));
        {
            EnvelopeKeySerializer reader = new EnvelopeKeySerializer(bare, SerializeMode.Read)
            {
                HasEnvelope = false,
            };
            VersionedPayload.Begin(reader, Type, 1, 0, true);
            Assert.True(reader.IsOk);
            Assert.Equal(0u, reader.Version);

            int value = 0;
            reader.Key("value");
            Serialize(reader, ref value);
            Assert.Equal(77, value);
            VersionedPayload.End(reader);
        }

        Assert.Equal(0, bare.Seek(0, SeekOrigin.Begin));
        {
            EnvelopeKeySerializer reader = new EnvelopeKeySerializer(bare, SerializeMode.Read)
            {
                HasEnvelope = false,
            };
            VersionedPayload.Begin(reader, Type, 1);
            Assert.False(reader.IsOk, "without the reader, data with no envelope is refused");
            VersionedPayload.End(reader);
        }
    }

    /// Declaring a version is how you opt in. It costs bytes in every payload, so a type that
    /// never needs to migrate should not be paying for one.
    [Fact]
    public void AnUnversionedTypeWritesNoEnvelope()
    {
        MemoryStream plain = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(plain, SerializeMode.Write);
            SerializableSample sample = new SerializableSample();
            Serialize(writer, (ISerializable)sample);
        }

        // Id, weight, enabled, kind, three floats, a guid, and an empty prefixed string.
        Assert.Equal(4 + 4 + 1 + 2 + 12 + 16 + 4, plain.Size());
    }

    [Fact]
    public void AVersionedTypeWritesItsChainFirst()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedSample sample = new VersionedSample { Value = 9 };
            Serialize(writer, (ISerializable)sample);
        }

        // A uint count, then one (ulong id, uint version) pair, then the field.
        Assert.Equal(4 + (8 + 4) + 4, stream.Size());

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        BinaryReader reader = new BinaryReader(stream);
        Assert.True(reader.Read(out uint count));
        Assert.True(reader.Read(out ulong typeId));
        Assert.True(reader.Read(out uint version));
        Assert.True(reader.Read(out int value));

        Assert.Equal(1u, count);
        Assert.Equal(VersionedSample.StableTypeId, typeId);
        Assert.Equal(3u, version);
        Assert.Equal(9, value);
    }

    [Fact]
    public void AVersionedTypeRoundTrips()
    {
        MemoryStream stream = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            VersionedSample sample = new VersionedSample { Value = -321 };
            Serialize(writer, (ISerializable)sample);
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
        VersionedSample target = new VersionedSample();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
        }

        Assert.Equal(-321, target.Value);
    }

    /// A generated body refused its version reads none of its fields: the payload is in another
    /// layout, and reading it as this one overwrote them with what the failed read handed back.
    [Fact]
    public void AGeneratedBodyLeavesARefusedPayloadUnread()
    {
        MemoryStream old = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(old, SerializeMode.Write);

            // The type is at 3.
            VersionedPayload.Begin(writer, VersionedSample.StableTypeId, 1);
            writer.BeginObject();
            int value = 77;
            writer.Key("value");
            Serialize(writer, ref value);
            writer.EndObject();
            VersionedPayload.End(writer);
        }

        Assert.Equal(0, old.Seek(0, SeekOrigin.Begin));
        VersionedSample target = new VersionedSample { Value = 5 };
        BinarySerializer reader = new BinarySerializer(old, SerializeMode.Read);
        Serialize(reader, (ISerializable)target);
        Assert.True(reader.Status.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotSupported, error);
        Assert.Equal(5, target.Value);
        Assert.Equal(0u, reader.Version);
    }

    /// A legacy reader (minReadVersion) takes data stored before a field was [Appended(version)],
    /// positional binary included: the field keeps its default and the read stays in step. Data
    /// older than the legacy reader still refuses.
    [Fact]
    public void ALegacyReaderReadsAPayloadFromBeforeAnAppendedField()
    {
        {
            MemoryStream stream = new MemoryStream();
            WriteGrownV1(stream, 1, 41);
            GrownVersionedSample target = new GrownVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
            Assert.Equal(41, target.Value);
            Assert.Equal(-2, target.Added);
        }

        // The current version round trips the appended field.
        {
            MemoryStream stream = new MemoryStream();
            {
                BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
                GrownVersionedSample sample = new GrownVersionedSample
                {
                    Value = 5,
                    Added = 6,
                };
                Serialize(writer, (ISerializable)sample);
            }

            Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
            GrownVersionedSample target = new GrownVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
            Assert.Equal(5, target.Value);
            Assert.Equal(6, target.Added);
        }

        // Below the legacy reader: refused.
        {
            MemoryStream stream = new MemoryStream();
            WriteGrownV1(stream, 0, 41);
            GrownVersionedSample target = new GrownVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.False(reader.IsOk);
        }
    }

    /// A field [Retired(version)] reads from data stored before the version that dropped it, in
    /// its old place, positional binary included, and is never written: a payload saved since,
    /// and a copy made through the serializer, holds none.
    [Fact]
    public void ARetiredFieldReadsFromOlderDataAloneAndIsNeverWritten()
    {
        // Version 1, by hand: the chain, then the three fields it had.
        {
            MemoryStream stream = new MemoryStream();
            WriteThreeFieldV1(stream, ShrunkVersionedSample.StableTypeId, 7, 4, 9);
            ShrunkVersionedSample target = new ShrunkVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
            Assert.Equal(7, target.Before);
            Assert.Equal(4, target.Carried);
            Assert.Equal(9, target.After);
        }

        // The current version writes the two fields alone, under their keys.
        {
            MemoryStream stream = new MemoryStream();
            {
                KeyRecordingSerializer writer =
                    new KeyRecordingSerializer(stream, SerializeMode.Write);
                ShrunkVersionedSample sample = new ShrunkVersionedSample
                {
                    Before = 1,
                    Carried = 5,
                    After = 2,
                };
                Serialize(writer, (ISerializable)sample);
                Assert.True(writer.IsOk);
                Assert.DoesNotContain("oldCount", writer.Keys);
                Assert.DoesNotContain("carried", writer.Keys);
            }

            Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
            ShrunkVersionedSample target = new ShrunkVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
            Assert.Equal(1, target.Before);
            Assert.Equal(0, target.Carried);
            Assert.Equal(2, target.After);
        }
    }

    /// A field [Renamed(version)] reads from data stored before the version in its old place,
    /// positional binary included, and is written under its own key alone.
    [Fact]
    public void ARenamedFieldReadsOlderDataInPlaceAndWritesItsNewKey()
    {
        // Version 1, by hand: the chain, then the three fields.
        {
            MemoryStream stream = new MemoryStream();
            WriteThreeFieldV1(stream, RenamedVersionedSample.StableTypeId, 7, 4, 9);
            RenamedVersionedSample target = new RenamedVersionedSample();
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            Serialize(reader, (ISerializable)target);
            Assert.True(reader.IsOk);
            Assert.Equal(7, target.Before);
            Assert.Equal(4, target.Moved);
            Assert.Equal(9, target.After);
        }

        // The current version writes the new key, never the former one.
        {
            MemoryStream stream = new MemoryStream();
            KeyRecordingSerializer writer =
                new KeyRecordingSerializer(stream, SerializeMode.Write);
            RenamedVersionedSample sample = new RenamedVersionedSample { Moved = 5 };
            Serialize(writer, (ISerializable)sample);
            Assert.True(writer.IsOk);
            Assert.DoesNotContain("oldName", writer.Keys);
            Assert.Contains("moved", writer.Keys);
        }
    }

    /// A version 1 payload, written by hand: the chain, then the one field it had.
    private static void WriteGrownV1(MemoryStream stream, uint version, int value)
    {
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.Write(1u));
            Assert.True(writer.Write(GrownVersionedSample.StableTypeId));
            Assert.True(writer.Write(version));
            Assert.True(writer.Write(value));
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
    }

    /// A version 1 payload of three ints, written by hand.
    private static void WriteThreeFieldV1(
        MemoryStream stream, ulong typeId, int first, int second, int third)
    {
        {
            BinaryWriter writer = new BinaryWriter(stream);
            Assert.True(writer.Write(1u));
            Assert.True(writer.Write(typeId));
            Assert.True(writer.Write(1u));
            Assert.True(writer.Write(first));
            Assert.True(writer.Write(second));
            Assert.True(writer.Write(third));
        }

        Assert.Equal(0, stream.Seek(0, SeekOrigin.Begin));
    }

    /// A keyed backend over binary that says whether the envelope's key is there, as the text
    /// format can: a payload stored before its type was versioned has none.
    private static string FormerOf(int writer, int index) =>
        string.Create(null, $"Diligent.Core.Tests.Renames.Former{writer}_{index}");

    private static string CurrentOf(int writer, int index) =>
        string.Create(null, $"Diligent.Core.Tests.Renames.Current{writer}_{index}");

    private sealed class EnvelopeKeySerializer : Serializer
    {
        private readonly BinarySerializer m_inner;

        public EnvelopeKeySerializer(IStream stream, SerializeMode mode)
            : base(mode)
        {
            m_inner = new BinarySerializer(stream, mode);
        }

        public bool HasEnvelope { get; set; } = true;

        public override bool HasKey(ReadOnlySpan<char> name) =>
            !name.SequenceEqual("dataVersions") || HasEnvelope;

        public override void Key(ReadOnlySpan<char> name) => m_inner.Key(name);

        public override void BeginObject() => m_inner.BeginObject();

        public override void EndObject() => m_inner.EndObject();

        public override void BeginArray(ref uint count) => m_inner.BeginArray(ref count);

        public override void EndArray() => m_inner.EndArray();

        public override void Scalar(Span<byte> value, ScalarKind kind) =>
            m_inner.Scalar(value, kind);

        public override void Text(ref string value) => m_inner.Text(ref value);

        public override void Blob(Span<byte> data) => m_inner.Blob(data);

        public override void GuidValue(ref Guid value) => m_inner.GuidValue(ref value);
    }
}
