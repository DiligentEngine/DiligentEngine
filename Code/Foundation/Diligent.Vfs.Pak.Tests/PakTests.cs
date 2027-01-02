namespace Diligent.VFS.Pak.Tests;

using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Xunit;
using static Diligent.Core.IO.FileSystem;

/// Building, reading, enumerating and refusing a .pak archive.
public class PakTests
{
    private const string Scratch = "scratch_pak";
    private const int Entries = 3000;

    [Fact]
    public void BuildOpenReadEnumerate()
    {
        FreshScratch();
        string path = PakPath();

        {
            using PakBuilder builder = new PakBuilder();
            Add(builder, "root.txt", "at the root");
            Add(builder, "Assets/a.txt", "asset a");
            Add(builder, "Assets/b.txt", "asset b");
            Add(builder, "Assets/Deep/c.txt", "asset c");
            Assert.Equal(4, builder.Count);
            Assert.True(builder.Write(path).IsOk);
        }

        Assert.True(FileExists(path));

        PakFileSystem pak = new PakFileSystem(path);
        Assert.True(pak.IsValid);
        Assert.Equal(4, pak.EntryCount);

        Assert.True(pak.Exists("Assets/a.txt"));
        Assert.False(pak.Exists("Assets/missing.txt"));

        Assert.Equal("asset a", ReadEntry(pak, "Assets/a.txt"));
        Assert.Equal("asset c", ReadEntry(pak, "Assets/Deep/c.txt"));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// An archive stores a flat list of locators and has no directory entries, so the directories
    /// a caller sees are synthesised from the paths.
    [Fact]
    public void EnumerationSynthesisesDirectories()
    {
        FreshScratch();
        string path = PakPath();
        {
            using PakBuilder builder = new PakBuilder();
            Add(builder, "root.txt", "x");
            Add(builder, "Assets/a.txt", "x");
            Add(builder, "Assets/b.txt", "x");
            Add(builder, "Assets/Deep/c.txt", "x");

            // A sibling whose name STARTS WITH "Assets". Without it, being under a folder and
            // merely starting with its name cannot be told apart, and a prefix match passes every
            // assertion below.
            Add(builder, "AssetsExtra/d.txt", "x");
            Assert.True(builder.Write(path).IsOk);
        }

        PakFileSystem pak = new PakFileSystem(path);

        List<DirEntry> atRoot = [];
        Assert.True(pak.Enumerate(string.Empty, atRoot).IsOk);
        Assert.True(atRoot.Count == 3, $"saw {atRoot.Count}");

        bool sawFile = false;
        bool sawDirectory = false;
        foreach (DirEntry entry in atRoot)
        {
            if ((entry.Name == "root.txt") && !entry.IsDirectory)
            {
                sawFile = true;
            }

            // One directory entry, not one per file inside it.
            if ((entry.Name == "Assets") && entry.IsDirectory)
            {
                sawDirectory = true;
            }
        }

        Assert.True(sawFile && sawDirectory);

        List<DirEntry> inAssets = [];
        Assert.True(pak.Enumerate("Assets", inAssets).IsOk);
        Assert.True(inAssets.Count == 3,
            "two files and the Deep directory, and nothing from AssetsExtra");
        foreach (DirEntry entry in inAssets)
        {
            Assert.True(entry.Name != "d.txt",
                "a sibling that merely shares the prefix is not under it");
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Immutable at runtime, and honestly so: the capabilities it does not have are simply not
    /// implemented, rather than implemented to fail.
    [Fact]
    public void AnArchiveAdvertisesOnlyWhatItCanDo()
    {
        FreshScratch();
        string path = PakPath();
        {
            using PakBuilder builder = new PakBuilder();
            Add(builder, "a.txt", "x");
            Assert.True(builder.Write(path).IsOk);
        }

        PakFileSystem pak = new PakFileSystem(path);
        IFileSystem asFileSystem = pak;

        Assert.True(asFileSystem is IEnumerableFileSystem);
        Assert.False(asFileSystem is IWritableFileSystem);
        Assert.False(asFileSystem is IWatchableFileSystem);

        // Content that cannot change has no modification time worth asking for, so a consumer that
        // needs an identity for it hashes the bytes instead.
        Assert.False(asFileSystem is IStatFileSystem);

        // And opening for write is refused rather than silently opening for read.
        Assert.Null(pak.Open("a.txt", FileMode.Write));
        Assert.Null(pak.Open("a.txt", FileMode.ReadWrite));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void EmptyArchivesAndEmptyEntries()
    {
        FreshScratch();

        string emptyPak = System.IO.Path.Combine(Scratch, "empty.pak");
        {
            using PakBuilder builder = new PakBuilder();
            Assert.True(builder.Write(emptyPak).IsOk);
        }

        PakFileSystem empty = new PakFileSystem(emptyPak);
        Assert.True(empty.IsValid, "an archive with no entries is still an archive");
        Assert.Equal(0, empty.EntryCount);
        Assert.False(empty.Exists("anything"));

        List<DirEntry> entries = [];
        Assert.True(empty.Enumerate(string.Empty, entries).IsOk);
        Assert.Empty(entries);

        // A zero byte entry is a file, not an absence.
        string withEmpty = System.IO.Path.Combine(Scratch, "withempty.pak");
        {
            using PakBuilder builder = new PakBuilder();
            builder.Add("zero.bin", default);
            Add(builder, "one.txt", "x");
            Assert.True(builder.Write(withEmpty).IsOk);
        }

        PakFileSystem pak = new PakFileSystem(withEmpty);
        Assert.True(pak.IsValid);
        Assert.True(pak.Exists("zero.bin"));
        using (FileRegionStream? stream = (FileRegionStream?) pak.Open("zero.bin", FileMode.Read))
        {
            Assert.NotNull(stream);
            Assert.Equal(0, stream.Size());
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    [Fact]
    public void ANonPakFileIsRejected()
    {
        FreshScratch();

        string notAPak = System.IO.Path.Combine(Scratch, "notapak.bin");
        Assert.True(WriteFile(notAPak, Encoding.UTF8.GetBytes(
            "this is definitely not an archive, but it is long enough to be one")).IsOk);

        PakFileSystem pak = new PakFileSystem(notAPak);
        Assert.False(pak.IsValid);
        Assert.Equal(0, pak.EntryCount);
        Assert.False(pak.Exists("anything"));
        Assert.Null(pak.Open("anything", FileMode.Read));
        Assert.True(pak.Enumerate(string.Empty, []).IsError);

        // A file that does not exist at all behaves the same way.
        PakFileSystem missing = new PakFileSystem(System.IO.Path.Combine(Scratch, "no.pak"));
        Assert.False(missing.IsValid);

        // And so does one too short to hold a header.
        string stub = System.IO.Path.Combine(Scratch, "stub.pak");
        Assert.True(WriteFile(stub, new byte[4]).IsOk);
        Assert.False(new PakFileSystem(stub).IsValid);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A pak mounts behind the same interfaces as a directory, which is the whole point: shipping
    /// swaps the backend and nothing above the mount changes.
    [Fact]
    public void AnArchiveMountsLikeADirectory()
    {
        FreshScratch();
        string path = PakPath();
        {
            using PakBuilder builder = new PakBuilder();
            Add(builder, "Assets/shipped.txt", "from the archive");
            Assert.True(builder.Write(path).IsOk);
        }

        PakFileSystem pak = new PakFileSystem(path);
        VirtualFileSystem vfs = new VirtualFileSystem();
        vfs.Mount("data", pak);

        Assert.True(vfs.Exists("data://Assets/shipped.txt"));
        using (FileRegionStream? stream = (FileRegionStream?) vfs.Open("data://Assets/shipped.txt", FileMode.Read))
        {
            Assert.NotNull(stream);
            Assert.Equal("from the archive", ReadAll(stream));
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A pak stored inside a larger file (a game's Content.pak in an Android APK) reads where it
    /// lies: a pak over a region of that file, its offsets its own.
    [Fact]
    public void APakInsideALargerFileReadsInPlaceFromItsRegion()
    {
        FreshScratch();
        string pakPath = PakPath();
        {
            using PakBuilder builder = new PakBuilder();
            Add(builder, "hello.txt", "hello world");
            Add(builder, "data/leaf.txt", "leaf");
            Assert.True(builder.Write(pakPath).IsOk);
        }

        List<byte> pak = [];
        Assert.True(ReadFile(pakPath, pak).IsOk);
        List<byte> outer = [];

        // What lies before it in the file, and after.
        for (int i = 0; i < 37; i++)
        {
            outer.Add(0xAB);
        }

        outer.AddRange(pak);
        for (int i = 0; i < 11; i++)
        {
            outer.Add(0xCD);
        }

        string outerPath = System.IO.Path.Combine(Scratch, "outer.bin");
        Assert.True(WriteFile(outerPath, outer.ToArray()).IsOk);

        PakFileSystem fs = new PakFileSystem(outerPath, 37, (ulong)pak.Count);
        Assert.True(fs.IsValid);
        Assert.Equal(2, fs.EntryCount);
        Assert.Equal("hello world", ReadEntry(fs, "hello.txt"));
        Assert.True(fs.Exists("data/leaf.txt"));
        Assert.Equal("leaf", ReadEntry(fs, "data/leaf.txt"));

        // One byte off, then one that runs past the file.
        Assert.False(new PakFileSystem(outerPath, 36, (ulong)pak.Count).IsValid);
        Assert.False(new PakFileSystem(outerPath, 37, (ulong)outer.Count).IsValid);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// An entry's bytes live in the data heap between the header and the table: one that reaches
    /// into either would serve the header's or the table's bytes as its content, so the whole pak
    /// is refused, as it is for a compression that does not exist.
    [Fact]
    public void AnEntryOutsideTheDataHeapIsRefused()
    {
        FreshScratch();
        string path = CraftedPath();

        // The sound entry loads, so the guards are not refusing everything.
        WriteOneEntryPak(path, (ulong)PakFormat.PakHeaderSize, 4, PakFormat.CompressionNone);
        Assert.True(new PakFileSystem(path).IsValid);

        WriteOneEntryPak(path, 0, 4, PakFormat.CompressionNone);
        Assert.False(new PakFileSystem(path).IsValid, "an entry inside the header");
        WriteOneEntryPak(path, (ulong)PakFormat.PakHeaderSize, 10, PakFormat.CompressionNone);
        Assert.False(new PakFileSystem(path).IsValid, "an entry running into the table");
        WriteOneEntryPak(path, (ulong)PakFormat.PakHeaderSize + 4, 1, PakFormat.CompressionNone);
        Assert.False(new PakFileSystem(path).IsValid, "an entry starting inside the table");
        WriteOneEntryPak(path, (ulong)PakFormat.PakHeaderSize, 4, 7);
        Assert.False(new PakFileSystem(path).IsValid, "a compression that does not exist");

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// The header is the least trustworthy part of a corrupt file, and everything below it is sized
    /// from it. Seeking to tocOffset and looping entryCount times without asking whether either
    /// could be real turns a damaged byte into a wild seek or an allocation of whatever the count
    /// happened to be.
    [Fact]
    public void AnImpossibleHeaderIsRejectedRatherThanFollowed()
    {
        FreshScratch();
        string path = CraftedPath();

        // A count far larger than the table could hold.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion, 0xFFFFFFFF, 32, 16, 16);
        Assert.False(new PakFileSystem(path).IsValid, "entry count cannot fit the table");

        // A table starting past the end of the file.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion, 1, 0xFFFFFFFF, 16, 16);
        Assert.False(new PakFileSystem(path).IsValid, "table offset is past the end");

        // A table claiming to run past the end of the file.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion, 1, 32, 0xFFFFFFFF, 16);
        Assert.False(new PakFileSystem(path).IsValid, "table runs past the end");

        // A table inside the header itself.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion, 1, 8, 16, 16);
        Assert.False(new PakFileSystem(path).IsValid, "table overlaps the header");

        // A wrong version is refused even with the right magic, so a future format does not get
        // read as this one.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion + 1, 0, 32, 0, 16);
        Assert.False(new PakFileSystem(path).IsValid);

        // And a plausible empty archive still loads, so the guards are not just refusing
        // everything.
        WriteHeader(path, PakFormat.PakMagic, PakFormat.PakVersion, 0, 32, 0, 0);
        Assert.True(new PakFileSystem(path).IsValid);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Open read the entry whole into a buffer and copied it again into a memory stream, so a scan
    /// that wants an envelope's header paid for the whole of it. An entry is now a view over its
    /// region, and every one of thousands is found.
    [Fact]
    public void AnEntryOpensAsAViewOverItsRegionAndEveryOneOfThousandsIsFound()
    {
        FreshScratch();
        string path = PakPath();
        {
            // Stored, as it is a stored entry that opens as a view.
            using PakBuilder builder = new PakBuilder { CompressionLevel = 0 };
            for (int i = 0; i < Entries; i++)
            {
                Add(builder, $"set/entry{i}.bin", $"payload-{i}-" + new string('x', 0)
                    + string.Concat(System.Linq.Enumerable.Repeat("0123456789", 20)));
            }

            Assert.True(builder.Write(path).IsOk);
        }

        PakFileSystem pak = new PakFileSystem(path);
        Assert.True(pak.IsValid);
        Assert.Equal(Entries, pak.EntryCount);
        int[] probes = [0, 1234, Entries - 1];
        foreach (int i in probes)
        {
            FileRegionStream? stream = (FileRegionStream?)pak.Open($"set/entry{i}.bin", FileMode.Read);
            Assert.NotNull(stream);

            // Read in place, never copied out first.
            _ = Assert.IsType<FileRegionStream>(stream);

            string head = $"payload-{i}-";
            Assert.Equal(head.Length + 200, stream.Size());
            byte[] buffer = new byte[head.Length];
            Assert.Equal(head.Length, stream.Read(buffer));
            Assert.Equal(head, Encoding.UTF8.GetString(buffer));

            // A seek within the region reads from it, not from the archive's start.
            Assert.True(stream.Seek(-10, System.IO.SeekOrigin.End) >= 0);
            byte[] tail = new byte[10];
            Assert.Equal(10, stream.Read(tail));
            Assert.Equal("0123456789", Encoding.UTF8.GetString(tail));
        }

        Assert.False(pak.Exists($"set/entry{Entries}.bin"));

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// An entry that compresses is stored as zstd blocks, and reads back whole, across a block's
    /// end after a seek, and at the short last block's tail.
    [Fact]
    public void AnEntryThatCompressesIsStoredAsBlocksAndReadsBackWholeAndBySeeking()
    {
        FreshScratch();
        string path = PakPath();
        byte[] big = Compressible((5 * PakFormat.BlockSize) + 1234);
        {
            using PakBuilder builder = new PakBuilder();
            builder.Add("big.bin", big);
            Assert.True(builder.Write(path).IsOk);
        }

        byte[] file = System.IO.File.ReadAllBytes(path);
        Assert.True(file.Length < big.Length / 4, "it shrank");
        Assert.Equal(PakFormat.CompressionZstdBlocks, EntryCompression(file, 0));

        PakFileSystem pak = new PakFileSystem(path);
        Assert.True(pak.IsValid);
        using (PakBlockStream stream = Open(pak, "big.bin"))
        {
            Assert.Equal(big.Length, stream.Size());
            byte[] whole = new byte[big.Length + 16];
            Assert.Equal(big.Length, stream.Read(whole));
            Assert.Equal(big, whole[..big.Length]);

            long at = (3 * PakFormat.BlockSize) - 100;
            Assert.Equal(at, stream.Seek(at, System.IO.SeekOrigin.Begin));
            byte[] span = new byte[300];
            Assert.Equal(300, stream.Read(span));
            Assert.Equal(big.AsSpan((int)at, 300).ToArray(), span);
            Assert.Equal(at + 300, stream.Tell());

            Assert.True(stream.Seek(-10, System.IO.SeekOrigin.End) >= 0);
            byte[] tail = new byte[10];
            Assert.Equal(10, stream.Read(tail));
            Assert.Equal(big.AsSpan(big.Length - 10).ToArray(), tail);
            Assert.Equal(-1, stream.Seek(1, System.IO.SeekOrigin.End));
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Bytes that do not shrink, and every entry added at level 0, are stored as they are.
    [Fact]
    public void AnEntryThatDoesNotShrinkAndEveryEntryAtLevelZeroIsStored()
    {
        FreshScratch();
        string path = PakPath();
        byte[] noise = new byte[3 * PakFormat.BlockSize];
        new System.Random(7).NextBytes(noise);
        byte[] text = Compressible(2 * PakFormat.BlockSize);
        {
            using PakBuilder builder = new PakBuilder();
            builder.Add("noise.bin", noise);
            builder.CompressionLevel = 0;
            builder.Add("text.bin", text);
            Assert.True(builder.Write(path).IsOk);
        }

        byte[] file = System.IO.File.ReadAllBytes(path);
        Assert.Equal(PakFormat.CompressionNone, EntryCompression(file, 0));
        Assert.Equal(PakFormat.CompressionNone, EntryCompression(file, 1));

        PakFileSystem pak = new PakFileSystem(path);
        using (FileRegionStream stream = Assert.IsType<FileRegionStream>(pak.Open("noise.bin", FileMode.Read)))
        {
            byte[] back = new byte[noise.Length];
            Assert.Equal(noise.Length, stream.Read(back));
            Assert.Equal(noise, back);
        }

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// A version 1 pak still opens, and, as version 1 knew no compression, one of its entries that
    /// claims one is refused.
    [Fact]
    public void AVersionOnePakStillOpens()
    {
        FreshScratch();
        string path = PakPath();
        {
            using PakBuilder builder = new PakBuilder { CompressionLevel = 0 };
            Add(builder, "a.txt", "alpha");
            Assert.True(builder.Write(path).IsOk);
        }

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        bytes[4] = 1;
        System.IO.File.WriteAllBytes(path, bytes);
        PakFileSystem pak = new PakFileSystem(path);
        Assert.True(pak.IsValid);
        Assert.Equal("alpha", ReadEntry(pak, "a.txt"));

        bytes[EntryFields(bytes, 0) + 24] = (byte)PakFormat.CompressionZstdBlocks;
        System.IO.File.WriteAllBytes(path, bytes);
        Assert.False(new PakFileSystem(path).IsValid);

        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// The block table comes from the file, and everything is sized from it: a broken table or
    /// frame is refused when its entry opens or reads, never followed.
    [Theory]
    [InlineData("count")]
    [InlineData("size")]
    [InlineData("block")]
    [InlineData("frame")]
    [InlineData("none")]
    public void ACorruptBlockTableOrBlockIsRefused(string damage)
    {
        FreshScratch();
        string path = PakPath();
        byte[] big = Compressible(3 * PakFormat.BlockSize);
        {
            using PakBuilder builder = new PakBuilder();
            builder.Add("big.bin", big);
            Assert.True(builder.Write(path).IsOk);
        }

        byte[] bytes = System.IO.File.ReadAllBytes(path);
        Assert.Equal(PakFormat.CompressionZstdBlocks, EntryCompression(bytes, 0));
        int entry = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(
            bytes.AsSpan(EntryFields(bytes, 0)));
        switch (damage)
        {
            case "count":
                bytes[entry + 4] = 0xFF;
                bytes[entry + 7] = 0x7F;
                break;
            case "size":
                bytes[entry] = 0x01;
                break;
            case "block":
                bytes[entry + 8 + 3] = 0x40;
                break;
            case "frame":
                bytes[entry + 8 + (4 * 3)] ^= 0xFF;
                break;
            default:
                break;
        }

        System.IO.File.WriteAllBytes(path, bytes);
        PakFileSystem pak = new PakFileSystem(path);
        Assert.True(pak.IsValid, "the table of contents is sound; the entry is what is broken");
        bool readsBack = false;
        if (pak.Open("big.bin", FileMode.Read) is PakBlockStream stream)
        {
            using (stream)
            {
                byte[] whole = new byte[big.Length];
                readsBack = (stream.Read(whole) == big.Length) && whole.AsSpan().SequenceEqual(big);
            }
        }

        Assert.Equal(damage == "none", readsBack);
        Assert.True(RemoveDirectoryRecursive(Scratch));
    }

    /// Bytes that compress: runs of text with a counter in them, so no two blocks are alike.
    private static byte[] Compressible(int size)
    {
        const string Text = "the quick brown fox ";
        byte[] bytes = new byte[size];
        for (int i = 0; i < size; i++)
        {
            bytes[i] = (byte)(Text[i % 20] + ((i / 4096) % 7));
        }

        return bytes;
    }

    /// Where entry index's fixed fields start in the table of contents (its offset).
    private static int EntryFields(byte[] bytes, int index)
    {
        int at = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(16));
        for (int i = 0; ; i++)
        {
            int length = bytes[at] | (bytes[at + 1] << 8);
            if (i == index)
            {
                return at + 2 + length;
            }

            at += 2 + length + 8 + 8 + 8 + 2;
        }
    }

    private static ushort EntryCompression(byte[] bytes, int index) =>
        System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(EntryFields(bytes, index) + 24));

    private static PakBlockStream Open(PakFileSystem pak, string locator) =>
        Assert.IsType<PakBlockStream>(pak.Open(locator, FileMode.Read));

    private static void FreshScratch()
    {
        _ = RemoveDirectoryRecursive(Scratch);
        Assert.True(CreateDirectory(Scratch));
    }

    private static string PakPath() => System.IO.Path.Combine(Scratch, "test.pak");

    private static string CraftedPath() => System.IO.Path.Combine(Scratch, "crafted.pak");

    private static void Add(PakBuilder builder, string locator, string text) =>
        builder.Add(locator, Encoding.UTF8.GetBytes(text));

    private static string ReadAll(IStream stream)
    {
        int size = (int)stream.Size();
        if (size == 0)
        {
            return string.Empty;
        }

        byte[] buffer = new byte[size];
        int read = stream.Read(buffer);
        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    private static string ReadEntry(IFileSystem fs, string locator)
    {
        IStream? stream = fs.Open(locator, FileMode.Read);
        Assert.NotNull(stream);
        return ReadAll(stream);
    }

    /// Writes a header by hand, so a corrupt one can be built on purpose.
    private static void WriteHeader(string path, uint magic, uint version, ulong entryCount,
        ulong tocOffset, ulong tocSize, int trailingBytes)
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        _ = writer.Write(magic);
        _ = writer.Write(version);
        _ = writer.Write(entryCount);
        _ = writer.Write(tocOffset);
        _ = writer.Write(tocSize);
        for (int i = 0; i < trailingBytes; i++)
        {
            _ = writer.Write((byte)0);
        }

        Assert.True(WriteFile(path, stream.Bytes).IsOk);
    }

    /// A pak of one four byte entry "a" after the header, its table after the data, the entry's
    /// offset, stored size and compression as given.
    private static void WriteOneEntryPak(string path, ulong offset, ulong storedSize,
        ushort compression)
    {
        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        BinaryWriter writer = new BinaryWriter(stream);
        ulong tocOffset = (ulong)PakFormat.PakHeaderSize + 4;
        ulong tocSize = 2 + 1 + 8 + 8 + 8 + 2;
        _ = writer.Write(PakFormat.PakMagic);
        _ = writer.Write(PakFormat.PakVersion);
        _ = writer.Write((ulong)1);
        _ = writer.Write(tocOffset);
        _ = writer.Write(tocSize);
        for (int i = 0; i < 4; i++)
        {
            _ = writer.Write((byte)(i + 1));
        }

        _ = writer.Write((ushort)1);
        _ = writer.Write((byte)'a');
        _ = writer.Write(offset);
        _ = writer.Write(storedSize);
        _ = writer.Write(storedSize);
        _ = writer.Write(compression);
        Assert.True(WriteFile(path, stream.Bytes).IsOk);
    }
}
