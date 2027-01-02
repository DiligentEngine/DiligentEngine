namespace Diligent.Content.Tests;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Xml.Serialization.XmlFormat;
using Path = Diligent.Core.IO.Path;

/// The content database end to end: both backends, the files it writes, the tree's invariants,
/// and what a rescan and a refresh make of what is on disk.
///
/// One collection, since the fixtures count payload reads on their types and each case owns a
/// scratch directory of its own.
[Collection("Content")]
public class ContentDatabaseTests
{
    private const string AssetType = "Diligent.Content.Tests.TestAsset";

    [Fact]
    public void BinaryRoundTrip() => RoundTrip("scratch_content_bin", false);

    [Fact]
    public void XmlRoundTrip() => RoundTrip("scratch_content_xml", true);

    /// Both formats have to produce the SAME object, or the choice of backend would be a choice
    /// about the data.
    [Fact]
    public void BothBackendsAgree()
    {
        TestSerializables.RegisterAll();

        List<TestAsset> readBack = [];
        foreach (bool useXml in new[] { false, true })
        {
            using ContentFixture fixture = new ContentFixture(
                useXml ? "scratch_agree_xml" : "scratch_agree_bin", useXml);

            ContentDatabase database = fixture.Open();
            Instance instance = database.RootGroup.CreateInstance("a", AssetType)!;

            TestAsset asset = new TestAsset();
            Fill(asset);
            Assert.True(instance.WriteObject(asset).IsOk);

            TestAsset? loaded = instance.ReadObject() as TestAsset;
            Assert.NotNull(loaded);
            readBack.Add(loaded);
        }

        Assert.Equal(2, readBack.Count);
        Assert.Equal(readBack[0].Width, readBack[1].Width);
        Assert.Equal(readBack[0].Scale, readBack[1].Scale);
        Assert.Equal(readBack[0].Tint, readBack[1].Tint);
    }

    [Fact]
    public void AnAssetSavedUnderAMovedTypesFormerNameReadsAsThatType()
    {
        TestSerializables.RegisterAll();
        const string Former = "Diligent.Content.Tests.Moved.TestAsset";
        SerializableRenames.Register(Former, AssetType);

        using ContentFixture fixture = new ContentFixture("scratch_content_moved", true);
        ContentDatabase first = fixture.Open();
        Instance saved = first.RootGroup.CreateInstance("a", AssetType)!;
        TestAsset asset = new TestAsset();
        Fill(asset);
        Assert.True(saved.WriteObject(asset).IsOk);

        // What the file held before the move: the former name, and the payload's id its hash.
        string now = EnvelopeText(fixture, "a.asset");
        string before = now
            .Replace(AssetType, Former, StringComparison.Ordinal)
            .Replace(TypeId.Of(AssetType).ToString(CultureInfo.InvariantCulture),
                TypeId.Of(Former).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.NotEqual(now, before);
        Assert.True(fixture.Mount.Save("a.asset", Encoding.UTF8.GetBytes(before)).IsOk);

        // Found again by a scan as the type it is now, and read.
        ContentDatabase second = fixture.Open();
        Instance? found = second.GetInstanceByPath("a");
        Assert.NotNull(found);
        Assert.Equal(AssetType, found.TypeName);
        TestAsset? loaded = found.ReadObject() as TestAsset;
        Assert.NotNull(loaded);
        Assert.Equal(asset.Width, loaded.Width);
        Assert.Equal(asset.Tint, loaded.Tint);
    }

    [Fact]
    public void DataStreamsRoundTrip()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_streams", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("mesh", AssetType)!;
        Assert.True(instance.WriteObject(new TestAsset()).IsOk);

        byte[] payload = [1, 2, 3, 4];
        Assert.True(instance.WriteData("vertices", payload).IsOk);

        IStream? stream = instance.ReadData("vertices");
        Assert.NotNull(stream);

        Span<byte> readBack = stackalloc byte[4];
        Assert.Equal(4, stream.Read(readBack));
        Assert.True(readBack.SequenceEqual(payload));
        (stream as IDisposable)?.Dispose();

        Assert.Null(instance.ReadData("absent"));
    }

    /// A stream exists under ONE suffix at a time, and rewriting it the other way moves it rather
    /// than leaving both to be found in whatever order.
    [Fact]
    public void AStreamNeverExistsUnderBothSuffixes()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_suffix", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("a", AssetType)!;

        byte[] payload = [7, 7];
        Assert.True(instance.WriteData("s", payload, StreamEncoding.Binary).IsOk);
        Assert.True(fixture.Mount.Exists("a.s.bin"));
        Assert.False(fixture.Mount.Exists("a.s.data"));

        // Rewritten as text: the binary sibling goes.
        Assert.True(instance.WriteData("s", payload, StreamEncoding.Text).IsOk);
        Assert.True(fixture.Mount.Exists("a.s.data"));
        Assert.False(fixture.Mount.Exists("a.s.bin")); // the other suffix was removed

        // And it still reads, since a reader accepts either.
        IStream? stream = instance.ReadData("s");
        Assert.NotNull(stream);
        (stream as IDisposable)?.Dispose();
    }

    /// Idempotent, because a re-cook that no longer produces a stream has to be able to clear a
    /// stale one without knowing whether it is there.
    [Fact]
    public void DeleteDataRemovesOneStreamIdempotently()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_deletedata", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("a", AssetType)!;

        byte[] payload = [1];
        Assert.True(instance.WriteData("keep", payload).IsOk);
        Assert.True(instance.WriteData("drop", payload).IsOk);

        Assert.True(instance.DeleteData("drop").IsOk);
        Assert.Null(instance.ReadData("drop"));

        IStream? kept = instance.ReadData("keep");
        Assert.NotNull(kept); // the other stream is untouched
        (kept as IDisposable)?.Dispose();

        Assert.True(instance.DeleteData("drop").IsOk); // an absent stream is not an error
        Assert.True(instance.DeleteData("never-existed").IsOk);
    }

    /// The cook keeps what it learnt from an envelope and a stream while their size and last write
    /// hold, so an instance states them without reading either; a mount that cannot stat says
    /// nothing.
    [Fact]
    public void AnInstanceStatesItsEnvelopeAndAStreamsSidecarWithoutReadingThem()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_stat", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("thing", AssetType)!;
        Assert.True(instance.WriteObject(new TestAsset()).IsOk);

        byte[] bytes = [7, 8, 9];
        Assert.True(instance.WriteData("alpha", bytes).IsOk);
        Assert.True(instance.WriteData("beta", bytes.AsSpan(0, 2), StreamEncoding.Text).IsOk);

        Assert.True(instance.StatEnvelope(out VFS.FileStatInfo envelope));
        Assert.True(fixture.Mount.Stat("thing.asset", out VFS.FileStatInfo direct));
        Assert.Equal(direct.Size, envelope.Size);
        Assert.Equal(direct.ModifiedTicks, envelope.ModifiedTicks);

        Assert.True(instance.StatData("alpha", out VFS.FileStatInfo alpha));
        Assert.Equal(3, alpha.Size);

        // A text sidecar, as ReadData finds it.
        Assert.True(instance.StatData("beta", out VFS.FileStatInfo beta));
        Assert.Equal(2, beta.Size);

        Assert.False(instance.StatData("never-written", out _));

        // A mount that cannot stat says nothing.
        CountingMount counting = new CountingMount(fixture.Mount);
        ContentDatabase unstated = new ContentDatabase(counting, fixture.Factory, "asset");
        Instance? same = unstated.GetInstance(instance.Id);
        Assert.NotNull(same);
        Assert.False(same.StatEnvelope(out _));
        Assert.False(same.StatData("alpha", out _));
    }

    [Fact]
    public void DeleteInstanceRemovesEverything()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_delete", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("doomed", AssetType)!;
        Guid id = instance.Id;

        Assert.True(instance.WriteObject(new TestAsset()).IsOk);
        Assert.True(instance.WriteData("s", [1]).IsOk);
        Assert.True(fixture.Mount.Exists("doomed.asset"));
        Assert.True(fixture.Mount.Exists("doomed.s.bin"));

        Assert.True(database.DeleteInstance(id).IsOk);
        Assert.False(fixture.Mount.Exists("doomed.asset")); // the envelope is gone
        Assert.False(fixture.Mount.Exists("doomed.s.bin")); // and so is the sidecar
        Assert.Null(database.GetInstance(id)); // and the registration
        Assert.Null(database.RootGroup.GetInstance("doomed"));
        Assert.Equal(ErrorCode.NotFound, database.DeleteInstance(id).Error);
    }

    [Fact]
    public void RenameInstanceMovesItsFiles()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_rename", false);

        ContentDatabase database = fixture.Open();
        Instance instance = database.RootGroup.CreateInstance("before", AssetType)!;
        Guid id = instance.Id;

        TestAsset asset = new TestAsset();
        Fill(asset);
        Assert.True(instance.WriteObject(asset).IsOk);
        Assert.True(instance.WriteData("s", [5, 6]).IsOk);

        Assert.True(database.RenameInstance(id, "after").IsOk);
        Assert.False(fixture.Mount.Exists("before.asset"));
        Assert.True(fixture.Mount.Exists("after.asset"));
        Assert.False(fixture.Mount.Exists("before.s.bin"));
        Assert.True(fixture.Mount.Exists("after.s.bin")); // the sidecar moved too

        // Identity is untouched, which is the point: a reference by guid still resolves.
        Assert.Same(instance, database.GetInstance(id));
        Assert.Equal("after", instance.Name);
        CheckFilled((TestAsset)database.ReadObject(id)!);

        // A taken name is refused rather than clobbering.
        _ = database.RootGroup.CreateInstance("taken", AssetType);
        Assert.Equal(ErrorCode.AlreadyExists, database.RenameInstance(id, "taken").Error);
        Assert.Equal("after", instance.Name); // and the node was left alone
    }

    [Fact]
    public void RenameGroupMovesTheDirectory()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_renamegroup", false);

        ContentDatabase database = fixture.Open();
        Group group = database.RootGroup.CreateGroup("before");
        Instance instance = group.CreateInstance("a", AssetType)!;
        Guid id = instance.Id;

        Assert.True(instance.WriteObject(new TestAsset()).IsOk);
        Assert.True(fixture.Mount.Exists("before/a.asset"));

        Assert.True(database.RenameGroup(group, "after").IsOk);
        Assert.True(fixture.Mount.Exists("after/a.asset"));

        // Descendant paths are derived, so nothing beneath needed fixing.
        Assert.Equal("after/a", instance.GetPath());
        Assert.Same(instance, database.GetInstance(id));
        Assert.Equal(ErrorCode.NotSupported, database.RenameGroup(database.RootGroup, "x").Error);
    }

    [Fact]
    public void DeleteGroupRemovesTheSubtree()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_deletegroup", false);

        ContentDatabase database = fixture.Open();
        Group outer = database.RootGroup.CreateGroup("outer");
        Group inner = outer.CreateGroup("inner");
        Instance a = outer.CreateInstance("a", AssetType)!;
        Instance b = inner.CreateInstance("b", AssetType)!;
        Guid idA = a.Id;
        Guid idB = b.Id;

        TestAsset asset = new TestAsset();
        Assert.True(a.WriteObject(asset).IsOk);
        Assert.True(b.WriteObject(asset).IsOk);

        Assert.True(database.DeleteGroup(outer).IsOk);
        Assert.False(fixture.Mount.Exists("outer/a.asset"));
        Assert.False(fixture.Mount.Exists("outer/inner/b.asset"));

        // The directories went too, so a rescan finds no ghost.
        Assert.False(fixture.Mount.Exists("outer"));
        Assert.Null(database.GetInstance(idA));
        Assert.Null(database.GetInstance(idB));
        Assert.Null(database.RootGroup.GetGroup("outer"));
    }

    [Fact]
    public void CloneInstanceDeepCopies()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_clone", false);

        ContentDatabase database = fixture.Open();
        Instance source = database.RootGroup.CreateInstance("original", AssetType)!;

        TestAsset asset = new TestAsset();
        Fill(asset);
        Assert.True(source.WriteObject(asset).IsOk);
        Assert.True(source.WriteData("s", [9, 8, 7]).IsOk);

        Instance? copy = database.CloneInstance(source.Id, "duplicate");
        Assert.NotNull(copy);

        // A fresh identity, or the two would be the same asset.
        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal("duplicate", copy.Name);
        CheckFilled((TestAsset)copy.ReadObject()!);

        IStream? stream = copy.ReadData("s");
        Assert.NotNull(stream); // the sidecar came with it

        Span<byte> readBack = stackalloc byte[3];
        Assert.Equal(3, stream.Read(readBack));
        Assert.Equal(9, readBack[0]);
        (stream as IDisposable)?.Dispose();

        Assert.Null(database.CloneInstance(source.Id, "duplicate")); // the name is taken
    }

    /// Identity has to survive the process, or a reference stored in one session would resolve to
    /// something else in the next.
    [Fact]
    public void IdentitiesAreStableAndUnique()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_ids", false);

        List<Guid> ids = [];
        {
            ContentDatabase database = fixture.Open();
            TestAsset asset = new TestAsset();
            for (int i = 0; i < 5; i++)
            {
                Instance instance = database.RootGroup.CreateInstance(
                    string.Create(CultureInfo.InvariantCulture, $"a{i}"), AssetType)!;
                Assert.True(instance.WriteObject(asset).IsOk);
                ids.Add(instance.Id);
            }
        }

        // Distinct within the session.
        Assert.Equal(ids.Count, new HashSet<Guid>(ids).Count);

        // And the same after a rescan.
        ContentDatabase reopened = fixture.Open();
        foreach (Guid id in ids)
        {
            Assert.NotNull(reopened.GetInstance(id));
        }
    }

    /// A taken name returns the EXISTING instance, which is what makes a reimport idempotent, and
    /// is exactly why a creator of new assets must ask for a free name.
    [Fact]
    public void CreateIsIdempotentAndUniqueNamesAreAvailable()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_unique", false);

        ContentDatabase database = fixture.Open();
        Group root = database.RootGroup;

        Instance? first = root.CreateInstance("thing", AssetType);
        Instance? again = root.CreateInstance("thing", AssetType);
        Assert.Same(first, again); // the same instance, not a second one

        Assert.Equal("thing.2", root.UniqueInstanceName("thing"));
        _ = root.CreateInstance("thing.2", AssetType);
        Assert.Equal("thing.3", root.UniqueInstanceName("thing"));
        Assert.Equal("fresh", root.UniqueInstanceName("fresh"));

        _ = root.CreateGroup("folder");
        Assert.Equal("folder.2", root.UniqueGroupName("folder"));
        Assert.Same(root.GetGroup("folder"), root.CreateGroup("folder")); // idempotent too
    }

    /// The scan hands entries back in whatever order the filesystem chose, and imports append, so
    /// without an invariant every session showed a different order.
    [Fact]
    public void ChildrenStayNameSorted()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_sorted", false);

        ContentDatabase database = fixture.Open();
        Group root = database.RootGroup;
        TestAsset asset = new TestAsset();

        foreach (string name in new[] { "delta", "Alpha", "charlie", "Bravo" })
        {
            Instance instance = root.CreateInstance(name, AssetType)!;
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        Assert.Equal("Alpha Bravo charlie delta", Order(root));

        // A rename re-establishes it rather than leaving the node where it was.
        Assert.True(database.RenameInstance(root.GetInstance("Alpha")!.Id, "zulu").IsOk);
        Assert.Equal("Bravo charlie delta zulu", Order(root));
    }

    /// A group is a directory and an instance is a file, so the layout on disk is browsable with
    /// any file manager rather than being an opaque store.
    [Fact]
    public void TheLayoutIsOrdinaryFilesAndDirectories()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_layout", false);

        ContentDatabase database = fixture.Open();
        Group group = database.RootGroup.CreateGroup("materials").CreateGroup("metal");
        Instance instance = group.CreateInstance("steel", AssetType)!;
        Assert.True(instance.WriteObject(new TestAsset()).IsOk);

        Assert.True(fixture.Mount.Exists("materials/metal/steel.asset"));
        Assert.Equal("materials/metal/steel", instance.GetPath());
        Assert.Equal("materials/metal", group.GetPath());

        // The root is the mount itself.
        Assert.Equal(string.Empty, database.RootGroup.GetPath());
    }

    [Fact]
    public void TheScanReportsWhatItCost()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_scan", false);

        {
            ContentDatabase database = fixture.Open();
            TestAsset asset = new TestAsset();
            for (int i = 0; i < 3; i++)
            {
                Instance instance = database.RootGroup.CreateInstance(
                    string.Create(CultureInfo.InvariantCulture, $"a{i}"), AssetType)!;
                Assert.True(instance.WriteObject(asset).IsOk);
            }
        }

        ScanStats stats = fixture.Open().LastScanStats;
        Assert.Equal(3, stats.Envelopes);

        // And it says how much it had to read to do it.
        Assert.True(stats.BytesOpened > 0);
    }

    /// A type this build does not have reads as null rather than failing the database: the
    /// instance is still listed, so a browser can show it and a tool can move it.
    [Fact]
    public void AnUnknownTypeStillScans()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_unknown", false);

        Guid id;
        {
            ContentDatabase database = fixture.Open();
            Instance instance = database.RootGroup.CreateInstance("mystery",
                "Some.Other.Build.OnlyType")!;
            id = instance.Id;
            Assert.True(instance.WriteObject(new TestAsset()).IsOk);
        }

        ContentDatabase reopened = fixture.Open();
        Instance? instance2 = reopened.GetInstance(id);
        Assert.NotNull(instance2); // it is still in the tree
        Assert.Equal("Some.Other.Build.OnlyType", instance2.TypeName);
        Assert.Null(instance2.ReadObject()); // but it cannot be constructed here
    }

    /// A payload its version chain refuses is not read as this build's layout: in binary that
    /// walks the stored bytes as the wrong fields, garbage counts included.
    [Fact]
    public void ARefusedPayloadIsLeftUnread()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_refused", false);

        ContentDatabase database = fixture.Open();
        const string TypeName = "Diligent.Content.Tests.CountedRecord";
        Instance instance = database.RootGroup.CreateInstance("old", TypeName)!;

        CountedRecord record = new CountedRecord { Value = 5 };
        Assert.True(instance.WriteObject(record).IsOk);

        CountedRecord.Reads = 0;
        Assert.NotNull(instance.ReadObject()); // an untouched envelope reads
        Assert.Equal(1, CountedRecord.Reads);

        // Point the envelope's version chain at another type: the binary envelope is the guid, the
        // type name (length then bytes), the chain's count, then its first type id.
        byte[] bytes;
        {
            IStream stream = instance.OpenEnvelope()!;
            bytes = new byte[stream.Size()];
            Assert.Equal(bytes.Length, stream.Read(bytes));
            (stream as IDisposable)?.Dispose();
        }

        int at = 16 + 4 + TypeName.Length + 4;

        // The chain is where the layout says.
        Assert.Equal(TypeId.Of(TypeName), MemoryMarshal.Read<ulong>(bytes.AsSpan(at)));
        MemoryMarshal.Write(bytes.AsSpan(at), TypeId.Of("Some.Other.Type"));
        Assert.True(fixture.Mount.Save(instance.EnvelopePath(), bytes).IsOk);

        CountedRecord.Reads = 0;
        Assert.Null(instance.ReadObject());
        Assert.Equal(0, CountedRecord.Reads); // the refused payload was not read
    }

    /// A binary envelope reads field by field; straight off a mount's stream each field would be a
    /// read of its own.
    [Fact]
    public void AnObjectReadsFromItsFileInAFewLargeReads()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_buffered", false);

        Guid id;
        {
            ContentDatabase database = fixture.Open();
            Instance instance = database.RootGroup.CreateInstance("words",
                "Diligent.Content.Tests.WordsRecord")!;
            id = instance.Id;

            WordsRecord record = new WordsRecord();
            for (int i = 0; i < 500; i++)
            {
                record.Words.Add(string.Create(CultureInfo.InvariantCulture, $"word{i}"));
            }

            Assert.True(instance.WriteObject(record).IsOk);
        }

        CountingMount counting = new CountingMount(fixture.Mount);
        ContentDatabase database2 = new ContentDatabase(counting, fixture.Factory, "asset");
        Instance? instance2 = database2.GetInstance(id);
        Assert.NotNull(instance2);

        counting.Reads = 0;
        WordsRecord? read = instance2.ReadObject() as WordsRecord;
        Assert.NotNull(read);
        Assert.Equal(500, read.Words.Count);
        Assert.Equal("word499", read.Words[499]);

        // One read per count, length and string would be over a thousand.
        Assert.True(counting.Reads < 8, $"{counting.Reads} reads");
    }

    /// A view of the tree builds again when the revision moves, so it has to move with every
    /// change to the shape, and not with an instance's content being written.
    [Fact]
    public void TheRevisionMovesWithTheShapeAndNotWithContent()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_revision", false);

        ContentDatabase database = fixture.Open();
        ulong seen = database.Revision;

        bool Moved()
        {
            bool changed = database.Revision != seen;
            seen = database.Revision;
            return changed;
        }

        Group materials = database.RootGroup.CreateGroup("materials");
        Assert.True(Moved(), "a group added");

        Instance? steel = materials.CreateInstance("steel", AssetType);
        Assert.NotNull(steel);
        Assert.True(Moved(), "an instance added");

        Assert.True(steel.WriteObject(new TestAsset()).IsOk);
        Assert.False(Moved(), "its content: not the shape");

        Assert.True(database.RenameInstance(steel.Id, "bronze").IsOk);
        Assert.True(Moved(), "an instance renamed");

        Assert.True(database.RenameGroup(materials, "metals").IsOk);
        Assert.True(Moved(), "a group renamed");

        Assert.True(database.DeleteInstance(steel.Id).IsOk);
        Assert.True(Moved(), "an instance removed");

        Assert.True(database.DeleteGroup(materials).IsOk);
        Assert.True(Moved(), "a group removed");
    }

    [Fact]
    public void MoveInstanceMovesItsFilesToAnotherGroup()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_move", false);

        ContentDatabase database = fixture.Open();
        Group materials = database.RootGroup.CreateGroup("materials");

        // No folder yet: the move makes it.
        Group metals = database.RootGroup.CreateGroup("metals");

        Instance? steel = materials.CreateInstance("steel", AssetType);
        Assert.NotNull(steel);
        Guid id = steel.Id;

        TestAsset asset = new TestAsset();
        Fill(asset);
        Assert.True(steel.WriteObject(asset).IsOk);
        Assert.True(steel.WriteData("extra", [1, 2]).IsOk);

        ulong before = database.Revision;
        Assert.True(database.MoveInstance(id, metals).IsOk);
        Assert.NotEqual(before, database.Revision);

        Assert.Same(metals, steel.OwningGroup);
        Assert.Null(materials.GetInstance("steel"));
        Assert.Same(steel, metals.GetInstance("steel"));
        Assert.Same(steel, database.GetInstance(id)); // its identity kept
        Assert.Equal("metals/steel", steel.GetPath());
        Assert.False(fixture.Mount.Exists("materials/steel.asset"));
        Assert.True(fixture.Mount.Exists("metals/steel.asset"));
        Assert.False(fixture.Mount.Exists("materials/steel.extra.bin"));
        Assert.True(fixture.Mount.Exists("metals/steel.extra.bin")); // the sidecar moved too
        CheckFilled((TestAsset)steel.ReadObject()!);

        // Already there, and a name taken there: refused, nothing moved.
        Assert.Equal(ErrorCode.InvalidArgument, database.MoveInstance(id, metals).Error);

        Instance? other = materials.CreateInstance("steel", AssetType);
        Assert.NotNull(other);
        Assert.Equal(ErrorCode.AlreadyExists, database.MoveInstance(other.Id, metals).Error);
        Assert.Same(materials, other.OwningGroup);
    }

    /// Each read rewrote the instance's cached source name: two at once wrote one string together.
    /// A read that finds it known writes nothing.
    [Fact]
    public void OneInstanceReadByEightThreadsAtOnceAsACooksBuildersDo()
    {
        TestSerializables.RegisterAll();
        const string TypeName = "Diligent.Content.Tests.SourcedRecord";
        using ContentFixture fixture = new ContentFixture("scratch_content_parallel", true);

        {
            ContentDatabase database = fixture.Open();
            SourcedRecord record = new SourcedRecord { File = "Art/shared.png" };
            Instance art = database.RootGroup.CreateInstance("skeleton", TypeName)!;
            Assert.True(art.WriteObject(record).IsOk);
        }

        ContentDatabase reopened = fixture.Open();
        Instance? art2 = reopened.GetInstanceByPath("skeleton");
        Assert.NotNull(art2);

        int failed = 0;
        List<Thread> threads = [];
        for (int t = 0; t < 8; t++)
        {
            Thread thread = new Thread(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    if (art2.ReadObject() is null)
                    {
                        _ = Interlocked.Increment(ref failed);
                    }
                }
            });

            thread.Start();
            threads.Add(thread);
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.Equal(0, failed);
        Assert.Equal("Art/shared.png", art2.SourceName);
    }

    /// A record knows the file its object was made from: a self-describing envelope's header
    /// carries it, so the scan learns it with the type and asking reads no payload; an envelope
    /// written before the header carried it is read once on asking; a binary envelope keeps its
    /// layout and reads on asking.
    [Fact]
    public void ARecordsSourceFileComesFromItsHeaderWithoutReadingThePayload()
    {
        TestSerializables.RegisterAll();
        const string TypeName = "Diligent.Content.Tests.SourcedRecord";
        SourcedRecord record = new SourcedRecord { File = "Art/stone.png" };

        // XML: written, then a fresh database's scan.
        {
            using ContentFixture fixture = new ContentFixture("scratch_content_source_xml", true);
            {
                ContentDatabase database = fixture.Open();
                Instance art = database.RootGroup.CreateGroup("records")
                    .CreateInstance("art", TypeName)!;
                Assert.True(art.WriteObject(record).IsOk);

                SourcedRecord.Reads = 0;
                Assert.Equal("Art/stone.png", art.SourceName); // the write keeps it
                Assert.Equal(0, SourcedRecord.Reads);
            }

            const string EnvelopePath = "records/art.asset";
            string text = EnvelopeText(fixture, EnvelopePath);
            const string Header = "<string name=\"source\">Art/stone.png</string>";
            Assert.Contains(Header, text, StringComparison.Ordinal);

            {
                SourcedRecord.Reads = 0;
                ContentDatabase database = fixture.Open();
                Instance? art = database.GetInstanceByPath("records/art");
                Assert.NotNull(art);
                Assert.Equal("Art/stone.png", art.SourceName);
                Assert.Equal(0, SourcedRecord.Reads); // the scan knew it

                SourcedRecord? read = art.ReadObject() as SourcedRecord;
                Assert.NotNull(read); // the header's field does not upset the payload
                Assert.Equal("Art/stone.png", read.File);
                Assert.Equal(1, SourcedRecord.Reads);
            }

            // An envelope from before the header named its source: read once on asking, then kept.
            string old = text.Replace(Header, string.Empty, StringComparison.Ordinal);
            Assert.NotEqual(text, old);
            Assert.True(fixture.Mount.Save(EnvelopePath, Encoding.UTF8.GetBytes(old)).IsOk);

            {
                SourcedRecord.Reads = 0;
                ContentDatabase database = fixture.Open();
                Instance? art = database.GetInstanceByPath("records/art");
                Assert.NotNull(art);
                Assert.Equal("Art/stone.png", art.SourceName);
                Assert.Equal(1, SourcedRecord.Reads);
                Assert.Equal("Art/stone.png", art.SourceName);
                Assert.Equal(1, SourcedRecord.Reads); // kept
            }
        }

        // Binary: no header field (its layout is positional); asking reads the payload once.
        {
            using ContentFixture fixture = new ContentFixture("scratch_content_source_bin", false);
            {
                ContentDatabase database = fixture.Open();
                Instance art = database.RootGroup.CreateGroup("records")
                    .CreateInstance("art", TypeName)!;
                Assert.True(art.WriteObject(record).IsOk);
            }

            SourcedRecord.Reads = 0;
            ContentDatabase reopened = fixture.Open();
            Instance? art2 = reopened.GetInstanceByPath("records/art");
            Assert.NotNull(art2);
            Assert.Equal("Art/stone.png", art2.SourceName);
            Assert.Equal(1, SourcedRecord.Reads);
            Assert.Equal("Art/stone.png", art2.SourceName);
            Assert.Equal(1, SourcedRecord.Reads); // kept
        }
    }

    /// A database brings its index in line with files changed on disk after its scan, as a watcher
    /// reports them. A second database over the same folder stands for the outside writer (a git
    /// pull, another tool).
    [Fact]
    public void ARefreshTakesInWhatChangedOnDisk()
    {
        TestSerializables.RegisterAll();
        const string TypeName = "Diligent.Content.Tests.SourcedRecord";
        using ContentFixture fixture = new ContentFixture("scratch_content_refresh", true);

        SourcedRecord record = new SourcedRecord { File = "Art/stone.png" };

        ContentDatabase outside = fixture.Open();
        Instance first = outside.RootGroup.CreateGroup("records").CreateInstance("art", TypeName)!;
        Assert.True(first.WriteObject(record).IsOk);
        Guid artId = first.Id;

        ContentDatabase editor = fixture.Open();
        Instance? art = editor.GetInstance(artId);
        Assert.NotNull(art); // the scan found it

        ContentChanges changes = new ContentChanges();

        // Added, under a folder the index has never seen.
        Instance added = outside.RootGroup.CreateGroup("more").CreateGroup("deep")
            .CreateInstance("rock", TypeName)!;
        Assert.True(added.WriteObject(record).IsOk);
        Assert.Null(editor.GetInstance(added.Id)); // not seen before a refresh

        editor.Refresh(["more/deep/rock.asset"], changes);
        Assert.Equal([added.Id], changes.Added);

        Instance? rock = editor.GetInstanceByPath("more/deep/rock");
        Assert.NotNull(rock);
        Assert.Equal(added.Id, rock.Id);
        Assert.Equal(TypeName, rock.TypeName);
        Assert.Equal("Art/stone.png", rock.SourceName); // its header's source

        // Changed: the same record, kept, its source refreshed.
        changes.Clear();
        record.File = "Art/marble.png";
        Assert.True(first.WriteObject(record).IsOk);
        editor.Refresh(["records/art.asset"], changes);
        Assert.Equal([artId], changes.Changed);
        Assert.Empty(changes.Added);
        Assert.Same(art, editor.GetInstance(artId)); // the record held stays the live one
        Assert.Equal("Art/marble.png", art.SourceName);

        // A data stream changed: its record reported, the index unchanged.
        changes.Clear();
        Assert.True(first.WriteData("scene", "hello"u8, StreamEncoding.Text).IsOk);
        editor.Refresh(["records/art.scene.data"], changes);
        Assert.Equal([artId], changes.Changed);

        // Cut off inside its header (being written, or broken): unreadable, the old record kept,
        // the path reported for a later try.
        changes.Clear();
        string whole = EnvelopeText(fixture, "records/art.asset");
        int typeAt = whole.IndexOf("typeName", StringComparison.Ordinal);
        Assert.True(typeAt > 0, whole);
        Assert.True(fixture.Mount.Save("records/art.asset",
            Encoding.UTF8.GetBytes(whole[..typeAt])).IsOk);

        editor.Refresh(["records/art.asset"], changes);
        Assert.Equal(["records/art.asset"], changes.Unreadable);
        Assert.Empty(changes.Changed);
        Assert.Empty(changes.Removed);
        Assert.Same(art, editor.GetInstance(artId)); // kept as it was

        // Written whole again: read.
        changes.Clear();
        Assert.True(fixture.Mount.Save("records/art.asset", Encoding.UTF8.GetBytes(whole)).IsOk);
        editor.Refresh(["records/art.asset"], changes);
        Assert.Empty(changes.Unreadable);
        Assert.Single(changes.Changed);

        // Another identity under the same path: the old record goes, a new one comes.
        changes.Clear();
        Guid otherId = Guid.NewGuid();
        string swapped = whole.Replace(artId.ToString(), otherId.ToString(),
            StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(whole, swapped); // the guid is in the envelope's text
        Assert.True(fixture.Mount.Save("records/art.asset",
            Encoding.UTF8.GetBytes(swapped)).IsOk);

        editor.Refresh(["records/art.asset"], changes);
        Assert.Equal([artId], changes.Removed);
        Assert.Equal([otherId], changes.Added);
        Assert.Null(editor.GetInstance(artId));
        Assert.Equal(otherId, editor.GetInstanceByPath("records/art")!.Id);

        // Removed: out of the index, nothing else touched.
        changes.Clear();
        Guid rockId = added.Id;
        Assert.True(outside.DeleteInstance(rockId).IsOk);
        editor.Refresh(["more/deep/rock.asset"], changes);
        Assert.Equal([rockId], changes.Removed);
        Assert.Null(editor.GetInstance(rockId));
        Assert.Null(editor.GetInstanceByPath("more/deep/rock"));

        // A path naming nothing it knows changes nothing.
        changes.Clear();
        editor.Refresh(["nowhere/ghost.asset", "nowhere/ghost.scene.data", "notes.txt"], changes);
        Assert.True(changes.IsEmpty);
    }

    [Fact]
    public void DeletingRockLeavesRock2sFiles()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_sidecar_delete", false);

        ContentDatabase database = fixture.Open();
        MakeRockPair(database.RootGroup.CreateGroup("models"), out Instance rock,
            out Instance rock2);

        Assert.True(database.DeleteInstance(rock.Id).IsOk);
        Assert.False(fixture.Mount.Exists("models/Rock.geometry.bin"));

        // Rock.2's stream is its own, and so is its envelope.
        Assert.True(fixture.Mount.Exists("models/Rock.2.geometry.bin"));
        Assert.True(fixture.Mount.Exists("models/Rock.2.asset"));
        Assert.Equal(2, GeometryByte(rock2));
    }

    [Fact]
    public void RenamingRockLeavesRock2sFiles()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_sidecar_rename", false);

        ContentDatabase database = fixture.Open();
        MakeRockPair(database.RootGroup.CreateGroup("models"), out Instance rock,
            out Instance rock2);

        Assert.True(database.RenameInstance(rock.Id, "Stone").IsOk);
        Assert.True(fixture.Mount.Exists("models/Stone.geometry.bin"));
        Assert.False(fixture.Mount.Exists("models/Stone.2.geometry.bin"));
        Assert.False(fixture.Mount.Exists("models/Stone.2.asset"));
        Assert.Equal(1, GeometryByte(rock));
        Assert.Equal(2, GeometryByte(rock2));
    }

    [Fact]
    public void MovingRockLeavesRock2sFiles()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_sidecar_move", false);

        ContentDatabase database = fixture.Open();
        MakeRockPair(database.RootGroup.CreateGroup("models"), out Instance rock,
            out Instance rock2);

        Group props = database.RootGroup.CreateGroup("props");
        Assert.True(database.MoveInstance(rock.Id, props).IsOk);
        Assert.True(fixture.Mount.Exists("props/Rock.geometry.bin"));
        Assert.False(fixture.Mount.Exists("props/Rock.2.geometry.bin"));
        Assert.False(fixture.Mount.Exists("props/Rock.2.asset"));
        Assert.Equal(2, GeometryByte(rock2));
    }

    [Fact]
    public void CloningRockCopiesOnlyItsOwnStreams()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_sidecar_clone", false);

        ContentDatabase database = fixture.Open();
        MakeRockPair(database.RootGroup.CreateGroup("models"), out Instance rock, out _);

        Instance? copy = database.CloneInstance(rock.Id, "Boulder");
        Assert.NotNull(copy);
        Assert.Equal(1, GeometryByte(copy));

        // Only the clone's own stream: no "2.geometry" stream taken from Rock.2.
        Assert.False(fixture.Mount.Exists("models/Boulder.2.geometry.bin"));
        Assert.False(fixture.Mount.Exists("models/Boulder.2.asset"));
    }

    /// A stream name with a dot or a separator names a file another instance could own.
    [Fact]
    public void AStreamNameWithADotOrASeparatorIsRefused()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_stream_name", false);

        ContentDatabase database = fixture.Open();
        Instance rock = database.RootGroup.CreateInstance("Rock", AssetType)!;

        byte[] one = [1];
        foreach (string bad in new[] { "2.geometry", "", "a/b", "a\\b" })
        {
            Assert.Equal(ErrorCode.InvalidArgument, rock.WriteData(bad, one).Error);
            Assert.Equal(ErrorCode.InvalidArgument, rock.DeleteData(bad).Error);
            Assert.Null(rock.ReadData(bad));
        }

        Assert.False(fixture.Mount.Exists("Rock.2.geometry.bin"));
    }

    [Fact]
    public void AFilesOwnerIsItsEnvelopesOrItsSidecarsExactInstance()
    {
        Assert.Equal("models/Rock",
            Sidecars.OwnerPathOf("models/Rock.rasset", "rasset").ToString());
        Assert.Equal("models/Rock.2",
            Sidecars.OwnerPathOf("models/Rock.2.rasset", "rasset").ToString());
        Assert.Equal("models/Rock",
            Sidecars.OwnerPathOf("models/Rock.geometry.bin", "rasset").ToString());
        Assert.Equal("models/Rock.2",
            Sidecars.OwnerPathOf("models/Rock.2.geometry.bin", "rasset").ToString());
        Assert.Equal("models/Rock.2",
            Sidecars.OwnerPathOf("models/Rock.2.scene.data", "rasset").ToString());
        Assert.Equal("Rock", Sidecars.OwnerPathOf("Rock.geometry.bin", "rasset").ToString());

        // Neither an envelope nor a sidecar, or no owner name before the stream.
        Assert.True(Sidecars.OwnerPathOf("models/Rock.txt", "rasset").IsEmpty);
        Assert.True(Sidecars.OwnerPathOf("models/geometry.bin", "rasset").IsEmpty);
        Assert.True(Sidecars.OwnerPathOf("models/.geometry.bin", "rasset").IsEmpty);
        Assert.True(Sidecars.OwnerPathOf("models/.rasset", "rasset").IsEmpty);

        Assert.True(Sidecars.MatchSidecar("Rock", "Rock.geometry.bin",
            out ReadOnlySpan<char> stream, out StreamEncoding encoding));
        Assert.Equal("geometry", stream.ToString());
        Assert.Equal(StreamEncoding.Binary, encoding);

        Assert.True(Sidecars.MatchSidecar("Rock.2", "Rock.2.scene.data", out stream,
            out encoding));
        Assert.Equal(StreamEncoding.Text, encoding);

        Assert.False(Sidecars.MatchSidecar("Rock", "Rock.2.geometry.bin", out stream,
            out encoding));
        Assert.False(Sidecars.MatchSidecar("Rock", "Rock.asset", out stream, out encoding));
        Assert.False(Sidecars.MatchSidecar("Rock", "RockBig.geometry.bin", out stream,
            out encoding));
    }

    /// A copied envelope (a file duplicated outside the editor) kept its guid; the scan kept the
    /// first and said nothing, so references silently reached one of the two.
    [Fact]
    public void TwoEnvelopesWithOneGuidAreReportedBothNamed()
    {
        TestSerializables.RegisterAll();
        const string Root = "scratch_content_duplicate";
        using ContentFixture fixture = new ContentFixture(Root, false);

        {
            ContentDatabase database = fixture.Open();
            Instance instance = database.RootGroup.CreateInstance("original", AssetType)!;
            Assert.True(instance.WriteObject(new TestAsset()).IsOk);
            Assert.Empty(database.DuplicateIds);
        }

        List<byte> bytes = [];
        Assert.True(ReadFile(Path.Join(Root, "original.asset"), bytes).IsOk);
        Assert.True(fixture.Mount.Save("copy.asset", bytes.ToArray()).IsOk);

        ContentDatabase reopened = fixture.Open();
        Assert.Single(reopened.DuplicateIds);

        ContentDatabase.DuplicateId duplicate = reopened.DuplicateIds[0];
        bool both = (duplicate.Answering == "original" && duplicate.Other == "copy")
            || (duplicate.Answering == "copy" && duplicate.Other == "original");
        Assert.True(both, $"answering '{duplicate.Answering}', other '{duplicate.Other}'");
    }

    /// A project's own record and a plugin's with one guid: the project's answers whichever the
    /// scan reads first, as the scan option says.
    [Fact]
    public void AScansKeepsIdentityDecidesWhichOfTwoRecordsWithOneGuidAnswers()
    {
        TestSerializables.RegisterAll();
        const string Root = "scratch_content_keeps_identity";
        using ContentFixture fixture = new ContentFixture(Root, false);
        Guid id;
        {
            ContentDatabase database = fixture.Open();
            Group plugins = database.RootGroup.CreateGroup("Plugins");
            Instance theirs = plugins.CreateInstance("shade", AssetType)!;
            Assert.True(theirs.WriteObject(new TestAsset()).IsOk);
            id = theirs.Id;
        }

        List<byte> bytes = [];
        Assert.True(ReadFile(Path.Join(Root, "Plugins/shade.asset"), bytes).IsOk);

        // The same envelope, under a group the scan reads after Plugins and one it reads before.
        foreach (string group in new[] { "Zinc", "Alder" })
        {
            string copy = $"{group}/shade.asset";
            Assert.True(fixture.Mount.Save(copy, bytes.ToArray()).IsOk);
            ContentScanOptions options = new ContentScanOptions
            {
                KeepsIdentity = (held, claiming) =>
                    !held.StartsWith("Plugins/", StringComparison.Ordinal)
                    && claiming.StartsWith("Plugins/", StringComparison.Ordinal),
            };
            ContentDatabase database =
                new ContentDatabase(fixture.Mount, fixture.Factory, "asset", options);
            Instance? answering = database.GetInstance(id);
            Assert.NotNull(answering);
            string expected = $"{group}/shade";
            Assert.Equal(expected, answering.GetPath());
            Assert.Single(database.DuplicateIds);
            Assert.Equal(expected, database.DuplicateIds[0].Answering);
            Assert.Equal("Plugins/shade", database.DuplicateIds[0].Other);
            Assert.True(fixture.Mount.Delete(copy).IsOk);
        }
    }

    /// A plugin's content linked read-only (an official plugin's in a distribution): its records
    /// read, and every change to them is refused with the mount's ReadOnly, nothing on disk
    /// touched.
    [Fact]
    public void ARecordUnderAReadOnlyLinkReadsAndAWriteRenameMoveOrDeleteIsRefused()
    {
        TestSerializables.RegisterAll();
        const string Root = "scratch_content_readonly_link";
        _ = RemoveDirectoryRecursive(Root);
        SerializerFactory factory = (stream, mode) => new BinarySerializerContext(stream, mode);
        string torch = Path.Join(Root, "Torch");
        Guid id;
        {
            NativeFileSystem package = new NativeFileSystem(torch);
            ContentDatabase database = new ContentDatabase(package, factory, "asset");
            Instance record = database.RootGroup.CreateInstance("flame", AssetType)!;
            Assert.True(record.WriteObject(new TestAsset()).IsOk);
            id = record.Id;
        }

        Assert.True(CreateDirectory(Path.Join(Root, "Content/Mine")));
        NativeFileSystem mount = new NativeFileSystem(Path.Join(Root, "Content"));
        mount.Link("Plugins/torch", torch, true);
        {
            ContentDatabase database = new ContentDatabase(mount, factory, "asset");
            Instance? record = database.GetInstance(id);
            Assert.NotNull(record);
            Assert.NotNull(record.ReadObject());

            Assert.Equal(ErrorCode.ReadOnly, record.WriteObject(new TestAsset()).Error);
            Assert.Equal(ErrorCode.ReadOnly, database.RenameInstance(id, "ember").Error);
            Group? mine = database.RootGroup.GetGroup("Mine");
            Assert.NotNull(mine);
            Assert.Equal(ErrorCode.ReadOnly, database.MoveInstance(id, mine).Error);
            Assert.Equal(ErrorCode.ReadOnly, database.DeleteInstance(id).Error);
            Assert.NotNull(database.GetInstance(id));
            Assert.True(FileExists(Path.Join(torch, "flame.asset")));

            // What the editor asks of a group: the link's is linked, fixed and read-only; the one
            // above it is fixed only; the project's own is none of them.
            Group torchGroup = record.OwningGroup;
            Group above = torchGroup.Parent!;
            Assert.Same(database, torchGroup.Database);
            Assert.True(database.IsLinked(torchGroup) && database.IsFixed(torchGroup)
                && database.IsReadOnly(torchGroup));
            Assert.True(!database.IsLinked(above) && database.IsFixed(above)
                && !database.IsReadOnly(above));
            Assert.True(!database.IsLinked(mine) && !database.IsFixed(mine)
                && !database.IsReadOnly(mine));

            // The link's group, and the one above it, keep their place.
            Group? plugins = database.RootGroup.GetGroup("Plugins");
            Assert.NotNull(plugins);
            Assert.Equal(ErrorCode.NotSupported, database.RenameGroup(plugins, "Extras").Error);
            Assert.Equal(ErrorCode.NotSupported,
                database.DeleteGroup(plugins.GetGroup("torch")!).Error);
        }

        Assert.True(RemoveDirectoryRecursive(Root));
    }

    /// "Rock" and "rock" were two assets in one group, one file on Windows and macOS: whichever
    /// wrote last replaced the other.
    [Fact]
    public void ANameIsClaimedIgnoringCaseAsACaseInsensitiveFileSystemSeesIt()
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture("scratch_content_case", false);

        ContentDatabase database = fixture.Open();
        Group group = database.RootGroup.CreateGroup("Materials");
        Assert.NotNull(group);
        Assert.Same(group, database.RootGroup.CreateGroup("materials")); // one directory

        Instance? rock = group.CreateInstance("Rock", AssetType);
        Assert.NotNull(rock);
        Assert.Same(rock, group.CreateInstance("Rock", AssetType));
        Assert.Null(group.CreateInstance("rock", AssetType));
        Assert.Equal("ROCK.2", group.UniqueInstanceName("ROCK"));

        TestAsset asset = new TestAsset();
        Assert.True(rock.WriteObject(asset).IsOk);

        Instance? stone = group.CreateInstance("Stone", AssetType);
        Assert.NotNull(stone);
        Assert.True(stone.WriteObject(asset).IsOk);

        Assert.Equal(ErrorCode.AlreadyExists, database.RenameInstance(stone.Id, "rOCK").Error);

        // Its own name in another case.
        Assert.True(database.RenameInstance(rock.Id, "ROCK").IsOk);
    }

    private static void Fill(TestAsset asset)
    {
        asset.Width = 1920;
        asset.Height = 1080;
        asset.Scale = 1.5f;
        asset.Tint = new Float3(0.25f, 0.5f, 0.75f);
    }

    private static void CheckFilled(TestAsset asset)
    {
        Assert.Equal(1920, asset.Width);
        Assert.Equal(1080, asset.Height);
        Assert.Equal(1.5f, asset.Scale);
        Assert.Equal(new Float3(0.25f, 0.5f, 0.75f), asset.Tint);
    }

    /// The same store through both backends. The database never names a format, so which one is on
    /// disk should change nothing above the mount.
    private static void RoundTrip(string scratch, bool useXml)
    {
        TestSerializables.RegisterAll();
        using ContentFixture fixture = new ContentFixture(scratch, useXml);

        Guid id;
        {
            ContentDatabase database = fixture.Open();
            Group group = database.RootGroup.CreateGroup("textures");
            Instance instance = group.CreateInstance("ground", AssetType)!;
            id = instance.Id;

            TestAsset asset = new TestAsset();
            Fill(asset);
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        // A FRESH database over the same directory: everything has to come back from the files
        // alone.
        {
            ContentDatabase database = fixture.Open();
            Instance? instance = database.GetInstance(id);
            Assert.NotNull(instance); // found again by identity after a rescan
            Assert.Equal("ground", instance.Name);
            Assert.Equal(AssetType, instance.TypeName);
            Assert.Equal("textures/ground", instance.GetPath());
            Assert.Same(instance, database.GetInstanceByPath("textures/ground"));
            Assert.Null(database.GetInstanceByPath("textures/missing"));

            ISerializable? loaded = database.ReadObject(id);
            Assert.NotNull(loaded);
            CheckFilled((TestAsset)loaded);
        }
    }

    private static string Order(Group group)
    {
        List<string> names = [];
        foreach (Instance instance in group.Instances)
        {
            names.Add(instance.Name);
        }

        return string.Join(' ', names);
    }

    /// A leading header factory reads the envelopes' headers without parsing their payloads: each
    /// payload is cut off after the header, which a whole parse refuses and a header read never
    /// reaches; the scan tells its count as it reads.
    [Fact]
    public void ALeadingHeaderFactoryReadsTheHeadersWithoutParsingThePayloads()
    {
        TestSerializables.RegisterAll();
        const string TypeName = "Diligent.Content.Tests.SourcedRecord";
        using ContentFixture fixture = new ContentFixture("scratch_content_leading_header", true);
        List<Guid> ids = [];
        {
            ContentDatabase database = fixture.Open();
            Group records = database.RootGroup.CreateGroup("records");
            for (int i = 0; i < 3; i++)
            {
                Instance? record = records.CreateInstance($"r{i}", TypeName);
                Assert.NotNull(record);
                SourcedRecord value = new SourcedRecord { File = $"Art/r{i}.png" };
                Assert.True(record.WriteObject(value).IsOk);
                ids.Add(record.Id);
            }
        }

        for (int i = 0; i < 3; i++)
        {
            string path = $"records/r{i}.asset";
            string text = EnvelopeText(fixture, path);
            int payload = text.IndexOf("<array name=\"dataVersions\"", StringComparison.Ordinal);
            Assert.True(payload > 0, text);
            string cut = text[..payload] + "<array name=\"dataVersions\" count=\"1\"><broken";
            Assert.True(fixture.Mount.Save(path, Encoding.UTF8.GetBytes(cut)).IsOk);
        }

        {
            ContentDatabase whole = fixture.Open();
            Assert.True(whole.GetInstance(ids[0]) == null, "a whole parse refuses the cut file");
        }

        List<int> told = [];
        ContentScanOptions options = new ContentScanOptions
        {
            HeaderFactory = XmlLeadingSerializerFactory(ContentDatabase.HeaderKeyCount),
            OnScanned = told.Add,
        };
        ContentDatabase headers = new ContentDatabase(fixture.Mount, fixture.Factory, "asset",
            options);
        for (int i = 0; i < 3; i++)
        {
            Instance? record = headers.GetInstance(ids[i]);
            Assert.NotNull(record);
            Assert.Equal($"r{i}", record.Name);
            Assert.Equal(TypeName, record.TypeName);
            Assert.Equal($"Art/r{i}.png", record.SourceName);
        }

        Assert.Equal([1, 2, 3], told);
    }

    /// A leading header factory reads a header past its first piece, and one from before the header
    /// named its source (its third key the payload's), whose source is learnt from the payload on
    /// asking.
    [Fact]
    public void ALeadingHeaderFactoryReadsALongHeaderAndOneWithoutASource()
    {
        TestSerializables.RegisterAll();
        const string TypeName = "Diligent.Content.Tests.SourcedRecord";
        using ContentFixture fixture = new ContentFixture("scratch_content_leading_long", true);
        Guid longId;
        Guid oldId;
        {
            ContentDatabase database = fixture.Open();

            // A source name longer than the first piece the reader takes.
            StringBuilder file = new StringBuilder();
            for (int i = 0; i < 600; i++)
            {
                _ = file.Append("Folder/");
            }

            _ = file.Append("art.png");
            SourcedRecord value = new SourcedRecord { File = file.ToString() };
            Instance? longRecord = database.RootGroup.CreateInstance("long", TypeName);
            Assert.NotNull(longRecord);
            Assert.True(longRecord.WriteObject(value).IsOk);
            longId = longRecord.Id;
            value.File = "Art/old.png";
            Instance? oldRecord = database.RootGroup.CreateInstance("old", TypeName);
            Assert.NotNull(oldRecord);
            Assert.True(oldRecord.WriteObject(value).IsOk);
            oldId = oldRecord.Id;
        }

        string text = EnvelopeText(fixture, "old.asset");
        string old = text.Replace("<string name=\"source\">Art/old.png</string>", string.Empty,
            StringComparison.Ordinal);
        Assert.NotEqual(text, old);
        Assert.True(fixture.Mount.Save("old.asset", Encoding.UTF8.GetBytes(old)).IsOk);

        ContentScanOptions options = new ContentScanOptions
        {
            HeaderFactory = XmlLeadingSerializerFactory(ContentDatabase.HeaderKeyCount),
        };
        ContentDatabase leading = new ContentDatabase(fixture.Mount, fixture.Factory, "asset",
            options);
        Instance? longRead = leading.GetInstance(longId);
        Assert.NotNull(longRead);
        Assert.True((longRead.SourceName.Length > 4096)
            && longRead.SourceName.EndsWith("/art.png", StringComparison.Ordinal));
        SourcedRecord.Reads = 0;
        Instance? oldRead = leading.GetInstance(oldId);
        Assert.NotNull(oldRead);
        Assert.True(oldRead.SourceName == "Art/old.png", "learnt from the payload, on asking");
        Assert.Equal(1, SourcedRecord.Reads);
    }

    /// The text of an envelope as it stands on the mount.
    private static string EnvelopeText(ContentFixture fixture, string path)
    {
        IStream? stream = fixture.Mount.Open(path, FileMode.Read);
        Assert.NotNull(stream);

        byte[] bytes = new byte[stream.Size()];
        Assert.Equal(bytes.Length, stream.Read(bytes));
        (stream as IDisposable)?.Dispose();

        return Encoding.UTF8.GetString(bytes);
    }

    /// "Rock" and its duplicate "Rock.2" in one group, each with a "geometry" stream holding its
    /// own byte: the layout the engine's own naming makes (a second "Rock" is "Rock.2").
    private static void MakeRockPair(Group models, out Instance rock, out Instance rock2)
    {
        rock = models.CreateInstance("Rock", AssetType)!;

        string second = models.UniqueInstanceName("Rock");
        Assert.Equal("Rock.2", second);
        rock2 = models.CreateInstance(second, AssetType)!;

        TestAsset asset = new TestAsset();
        Assert.True(rock.WriteObject(asset).IsOk);
        Assert.True(rock2.WriteObject(asset).IsOk);

        Assert.True(rock.WriteData("geometry", [1]).IsOk);
        Assert.True(rock2.WriteData("geometry", [2]).IsOk);
    }

    /// The single byte an instance's "geometry" stream holds, or -1 when it has none.
    private static int GeometryByte(Instance instance)
    {
        IStream? data = instance.ReadData("geometry");
        if (data is null)
        {
            return -1;
        }

        try
        {
            Span<byte> value = stackalloc byte[1];
            return data.Read(value) == 1 ? value[0] : -1;
        }
        finally
        {
            (data as IDisposable)?.Dispose();
        }
    }
}
