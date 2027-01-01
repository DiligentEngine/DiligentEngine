using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.VFS.Pak;

/// The .pak archive format.
///
/// Little-endian as stored, everywhere:
///
///     [Header, 32 bytes]
///       uint32 magic
///       uint32 version
///       uint64 entryCount
///       uint64 tocOffset   bytes from the start of the file
///       uint64 tocSize     bytes
///     [Data heap]          entry bytes back to back, in stored form
///     [TOC at tocOffset]   per entry:
///       uint16 locatorLength, then that many UTF-8 bytes
///       uint64 offset, uint64 storedSize, uint64 originalSize, uint16 compression
///
/// Compression 0 stores an entry as it is. Compression 1 (zstd blocks) stores it as independent
/// blocks, so a read or a seek unpacks only the blocks it touches:
///
///     uint32 blockSize, uint32 blockCount, uint32 storedBlockSize[blockCount], the blocks
///
/// Every block holds blockSize bytes of the entry but the last, which holds the rest. A block whose
/// stored size equals its size did not shrink and is stored as it is; every other block is one
/// zstd frame. An entry whose blocks would not shrink it is stored with compression 0. Version 1
/// is read too: it is version 2 with every entry stored.
///
/// The archive lives in its own project so a compression codec never pulls into the core VFS,
/// which every consumer links.
///
/// The Beef declared these at namespace scope in a `static {}` block; C# has no such block, so
/// they are a static class, as the rest of the port does it.
public static class PakFormat
{
    /// 'RPAK', little-endian.
    public const uint PakMagic = 0x4B415052;

    public const uint PakVersion = 2;

    public const ushort CompressionNone = 0;

    public const ushort CompressionZstdBlocks = 1;

    /// The bytes of an entry one compressed block holds.
    public const int BlockSize = 64 * 1024;

    /// zstd's level: building is slower as it rises and reading is not, and a pak is built once.
    public const int DefaultCompressionLevel = 9;

    /// Header size, which is also the smallest a valid archive can be.
    public const long PakHeaderSize = 32;
}

/// Read and enumerate over a .pak archive: the shipping counterpart to the disk backend.
///
/// Immutable at runtime, so it implements neither IWritableFileSystem nor IWatchableFileSystem. It
/// does not implement IStatFileSystem either, and that is deliberate rather than an omission:
/// content that cannot change has no modification time worth asking for, and a consumer that needs
/// an identity for it hashes the bytes.
public sealed class PakFileSystem : IFileSystem, IEnumerableFileSystem
{
    private readonly List<Entry> m_entries = [];

    /// Locator to index. Scanning the entry list for every lookup is fine for a handful of files
    /// and quadratic for an archive that ships a whole game.
    private readonly Dictionary<string, int> m_byLocator = [];

    private readonly string m_path;

    /// Where the pak starts in its file (0: the file is the pak), and its bytes.
    private readonly ulong m_base;
    private readonly ulong m_length;

    public PakFileSystem(string pakPath)
    {
        m_path = pakPath;
        using (FileStream file = new FileStream(m_path, FileMode.Read))
        {
            long size = file.IsValid ? file.Size() : 0;
            m_length = (size > 0) ? (ulong)size : 0;
        }

        Load();
    }

    /// A pak inside another file: length bytes from offset of the file at path (a pak stored in an
    /// Android APK, read in place). Its offsets are the pak's own, from its start.
    public PakFileSystem(string path, ulong offset, ulong length)
    {
        m_path = path;
        m_base = offset;
        m_length = length;
        Load();
    }

    /// True once the archive has opened and parsed. A false here is the whole error report:
    /// everything else answers as an empty archive would.
    public bool IsValid { get; private set; }

    public int EntryCount => m_entries.Count;

    // ---- IFileSystem ----

    /// A stream over the entry's region of the archive, which THE CALLER DISPOSES, read as the
    /// caller reads: a scan that wants an envelope's header pays for the header, not the envelope.
    ///
    /// Each one opens the archive on a handle of its own, so two readers never contend for one
    /// seek position.
    public IStream? Open(string path, FileMode mode)
    {
        if (!IsValid || (mode != FileMode.Read))
        {
            return null;
        }

        if (!m_byLocator.TryGetValue(path, out int index))
        {
            return null;
        }

        Entry entry = m_entries[index];
        if (entry.Compression == PakFormat.CompressionZstdBlocks)
        {
            PakBlockStream blocks = new PakBlockStream(m_path, m_base + entry.Offset, entry.StoredSize,
                entry.OriginalSize);
            if (!blocks.IsValid)
            {
                blocks.Dispose();
                return null;
            }

            return blocks;
        }

        FileRegionStream stream = new FileRegionStream(m_path, m_base + entry.Offset,
            entry.StoredSize);
        if (!stream.IsValid)
        {
            stream.Dispose();
            return null;
        }

        return stream;
    }

    public bool Exists(string path) => IsValid && m_byLocator.ContainsKey(path);

    // ---- IEnumerableFileSystem ----

    /// Synthesises directories from the locators, since an archive stores a flat list and has no
    /// directory entries of its own.
    public Result Enumerate(string folder, List<DirEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(outEntries);

        if (!IsValid)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        foreach (Entry entry in m_entries)
        {
            if (!RelativeUnder(entry.Locator, folder, out string relative))
            {
                continue;
            }

            // A separator in the remainder means this locator is under a subdirectory rather than
            // directly in the folder.
            int slash = relative.IndexOf('/', StringComparison.Ordinal);
            if (slash < 0)
            {
                outEntries.Add(new DirEntry(relative, false));
                continue;
            }

            string directory = relative[..slash];
            if (!ContainsDirectory(outEntries, directory))
            {
                outEntries.Add(new DirEntry(directory, true));
            }
        }

        return Result.Ok;
    }

    /// Is a locator under a folder? The remainder comes back in outRelative.
    private static bool RelativeUnder(string locator, string folder, out string outRelative)
    {
        outRelative = string.Empty;

        if (string.IsNullOrEmpty(folder))
        {
            outRelative = locator;
            return true;
        }

        if (locator.Length <= folder.Length + 1)
        {
            return false;
        }

        if (!locator.AsSpan(0, folder.Length).SequenceEqual(folder))
        {
            return false;
        }

        if (locator[folder.Length] != '/')
        {
            return false;
        }

        outRelative = locator[(folder.Length + 1)..];
        return true;
    }

    private static bool ContainsDirectory(List<DirEntry> entries, string name)
    {
        foreach (DirEntry entry in entries)
        {
            if (entry.IsDirectory && string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void Load()
    {
        using FileRegionStream file = new FileRegionStream(m_path, m_base, m_length);
        if (!file.IsValid)
        {
            return;
        }

        long fileSize = file.Size();
        if (fileSize < PakFormat.PakHeaderSize)
        {
            return;
        }

        BinaryReader reader = new BinaryReader(file);
        _ = reader.Read(out uint magic);
        _ = reader.Read(out uint version);
        _ = reader.Read(out ulong entryCount);
        _ = reader.Read(out ulong tocOffset);
        _ = reader.Read(out ulong tocSize);
        if (!reader.IsOk || (magic != PakFormat.PakMagic)
            || ((version != 1) && (version != PakFormat.PakVersion)))
        {
            return;
        }

        // The header is the least trustworthy part of a corrupt file, and everything below is
        // sized from it, so tocOffset and entryCount are checked before either is trusted.
        if ((tocOffset < (ulong)PakFormat.PakHeaderSize) || (tocOffset > (ulong)fileSize))
        {
            return;
        }

        if (tocSize > (ulong)fileSize - tocOffset)
        {
            return;
        }

        // The smallest an entry can be: a zero length locator and its fixed fields.
        const ulong MinEntrySize = 2 + 8 + 8 + 8 + 2;
        if (entryCount > (tocSize / MinEntrySize))
        {
            return;
        }

        if (file.Seek((long)tocOffset, System.IO.SeekOrigin.Begin) < 0)
        {
            return;
        }

        for (ulong i = 0; i < entryCount; i++)
        {
            if (!reader.Read(out ushort locatorLength))
            {
                return;
            }

            string locator = string.Empty;
            if (locatorLength > 0)
            {
                byte[] raw = new byte[locatorLength];
                if (!reader.ReadBytes(raw))
                {
                    return;
                }

                locator = System.Text.Encoding.UTF8.GetString(raw);
            }

            Entry entry = default;
            entry.Locator = locator;
            _ = reader.Read(out entry.Offset);
            _ = reader.Read(out entry.StoredSize);
            _ = reader.Read(out entry.OriginalSize);
            _ = reader.Read(out entry.Compression);
            if (!reader.IsOk)
            {
                return;
            }

            // An entry's bytes live in the data heap, between the header and the table: a range
            // outside it would hand a reader the header's or the table's bytes, or nothing. A
            // stored entry is its own size, and version 1 knows no other compression. A block
            // table is checked when its entry opens, so loading reads the table of contents alone.
            if ((entry.Offset < (ulong)PakFormat.PakHeaderSize) || (entry.Offset > tocOffset)
                || (entry.StoredSize > tocOffset - entry.Offset))
            {
                return;
            }

            bool stored = (entry.Compression == PakFormat.CompressionNone)
                && (entry.StoredSize == entry.OriginalSize);
            bool blocks = (entry.Compression == PakFormat.CompressionZstdBlocks) && (version >= 2);
            if (!stored && !blocks)
            {
                return;
            }

            m_byLocator[locator] = m_entries.Count;
            m_entries.Add(entry);
        }

        IsValid = true;
    }

    private struct Entry
    {
        public string Locator;
        public ulong Offset;
        public ulong StoredSize;
        public ulong OriginalSize;
        public ushort Compression;
    }
}

/// An entry stored as zstd blocks, read as the plain bytes it holds, which THE CALLER DISPOSES.
/// Seekable: a read decodes the blocks it touches, and keeps the last one.
public sealed unsafe class PakBlockStream : IStream, IDisposable
{
    private readonly FileRegionStream m_region;
    private readonly ulong m_originalSize;
    private ulong m_position;
    private uint m_blockSize;

    /// Where each block's stored bytes end, from the entry's start.
    private ulong[] m_blockEnds = [];

    /// The last block decoded, and which it was (-1: none).
    private byte[] m_decoded = [];
    private long m_decodedBlock = -1;

    /// A block's stored bytes, before decoding.
    private byte[] m_staged = [];

    private void* m_context;
    private bool m_valid;

    /// The entry's stored bytes are storedSize bytes from offset of the file at path.
    public PakBlockStream(string path, ulong offset, ulong storedSize, ulong originalSize)
    {
        m_region = new FileRegionStream(path, offset, storedSize);
        m_originalSize = originalSize;
        m_valid = m_region.IsValid && ReadTable(storedSize);
        if (m_valid)
        {
            m_context = Zstd.Zstd.ZSTD_createDCtx();
            m_valid = m_context != null;
        }
    }

    public bool IsValid => m_valid;

    public int Read(Span<byte> destination)
    {
        int done = 0;
        while (m_valid && (done < destination.Length) && (m_position < m_originalSize))
        {
            uint block = (uint)(m_position / m_blockSize);
            if (!Decode(block))
            {
                m_valid = false;
                break;
            }

            int within = (int)(m_position - ((ulong)block * m_blockSize));
            int wanted = System.Math.Min(m_decoded.Length - within, destination.Length - done);
            m_decoded.AsSpan(within, wanted).CopyTo(destination[done..]);
            done += wanted;
            m_position += (ulong)wanted;
        }

        return done;
    }

    /// Read only.
    public int Write(ReadOnlySpan<byte> source) => 0;

    public long Seek(long offset, System.IO.SeekOrigin origin)
    {
        long target = origin switch
        {
            System.IO.SeekOrigin.Current => (long)m_position + offset,
            System.IO.SeekOrigin.End => (long)m_originalSize + offset,
            _ => offset,
        };
        if (!m_valid || (target < 0) || ((ulong)target > m_originalSize))
        {
            return -1;
        }

        m_position = (ulong)target;
        return target;
    }

    public long Tell() => m_valid ? (long)m_position : -1;

    public long Size() => m_valid ? (long)m_originalSize : -1;

    public void Dispose()
    {
        m_region.Dispose();
        if (m_context != null)
        {
            _ = Zstd.Zstd.ZSTD_freeDCtx(m_context);
            m_context = null;
        }

        m_valid = false;
    }

    /// The block table comes from a file that may be corrupt or hostile, and everything is sized
    /// from it: every count and size is checked against the entry's stored bytes before anything is
    /// allocated from it.
    private bool ReadTable(ulong storedSize)
    {
        BinaryReader reader = new BinaryReader(m_region);
        _ = reader.Read(out uint blockSize);
        _ = reader.Read(out uint blockCount);
        if (!reader.IsOk || (blockSize < 4096) || (blockSize > 4 * 1024 * 1024)
            || ((blockSize & (blockSize - 1)) != 0))
        {
            return false;
        }

        ulong expectedBlocks = (m_originalSize + blockSize - 1) / blockSize;
        ulong tableBytes = 8 + (4 * (ulong)blockCount);
        if ((blockCount != expectedBlocks) || (tableBytes > storedSize))
        {
            return false;
        }

        m_blockSize = blockSize;
        m_blockEnds = new ulong[blockCount];
        ulong end = tableBytes;
        for (uint i = 0; i < blockCount; i++)
        {
            // A block stores no more than it holds, and holds at least a byte.
            if (!reader.Read(out uint stored) || (stored == 0) || (stored > BlockBytes(i))
                || (stored > storedSize - end))
            {
                return false;
            }

            end += stored;
            m_blockEnds[i] = end;
        }

        return end == storedSize;
    }

    /// The bytes a block holds: blockSize, or the rest for the last.
    private ulong BlockBytes(uint block) =>
        System.Math.Min(m_blockSize, m_originalSize - ((ulong)block * m_blockSize));

    private bool Decode(uint block)
    {
        if (m_decodedBlock == block)
        {
            return true;
        }

        ulong start = (block == 0) ? 8 + (4 * (ulong)m_blockEnds.Length) : m_blockEnds[block - 1];
        int stored = (int)(m_blockEnds[block] - start);
        int bytes = (int)BlockBytes(block);
        m_decodedBlock = -1;
        if (m_decoded.Length != bytes)
        {
            m_decoded = new byte[bytes];
        }

        if (m_region.Seek((long)start, System.IO.SeekOrigin.Begin) != (long)start)
        {
            return false;
        }

        // Did not shrink: stored as it is.
        if (stored == bytes)
        {
            if (m_region.Read(m_decoded) != bytes)
            {
                return false;
            }
        }
        else
        {
            if (m_staged.Length < stored)
            {
                m_staged = new byte[stored];
            }

            if (m_region.Read(m_staged.AsSpan(0, stored)) != stored)
            {
                return false;
            }

            // Exactly the block's bytes, or it is refused: a frame that decodes to more fails in
            // zstd, and one that decodes to fewer fails here.
            nuint got;
            fixed (byte* output = m_decoded)
            fixed (byte* input = m_staged)
            {
                got = Zstd.Zstd.ZSTD_decompressDCtx(m_context, output, (nuint)bytes, input, (nuint)stored);
            }

            if ((Zstd.Zstd.ZSTD_isError(got) != 0) || (got != (nuint)bytes))
            {
                return false;
            }
        }

        m_decodedBlock = block;
        return true;
    }
}

/// The offline writer: add entries, then write the archive.
///
/// Nothing reads a .pak into existence at runtime, so this has no counterpart on the PakFileSystem
/// side. It is a build-time tool that happens to live beside the reader so the two cannot disagree
/// about the format.
public sealed unsafe class PakBuilder : IDisposable
{
    private readonly List<PendingEntry> m_entries = [];
    private void* m_context;

    public int Count => m_entries.Count;

    /// zstd's level for the entries added after it is set; 0 stores every entry as it is.
    public int CompressionLevel { get; set; } = PakFormat.DefaultCompressionLevel;

    /// Copies the data immediately, compressed when that shrinks it, so the builder holds the stored
    /// form alone and the caller may reuse its buffer straight after.
    public void Add(string locator, ReadOnlySpan<byte> data)
    {
        if ((CompressionLevel > 0) && (data.Length > 0) && Compress(data) is byte[] blocks)
        {
            m_entries.Add(new PendingEntry(locator, blocks, (ulong)data.Length,
                PakFormat.CompressionZstdBlocks));
            return;
        }

        m_entries.Add(new PendingEntry(locator, data.ToArray(), (ulong)data.Length,
            PakFormat.CompressionNone));
    }

    public void Dispose()
    {
        if (m_context != null)
        {
            _ = Zstd.Zstd.ZSTD_freeCCtx(m_context);
            m_context = null;
        }
    }

    /// The archive, written to `path` as it is laid out: an archive is a whole game's content,
    /// larger than one array holds.
    public Result Write(string path) =>
        FileSystem.WriteFileAtomic(path, file =>
        {
            using BufferedStream buffered = new BufferedStream(file, 1024 * 1024);
            return WriteTo(buffered) && buffered.Flush();
        });

    /// data as zstd blocks, or null when that would not shrink it or zstd failed.
    private byte[]? Compress(ReadOnlySpan<byte> data)
    {
        if (m_context == null)
        {
            m_context = Zstd.Zstd.ZSTD_createCCtx();
            if (m_context == null)
            {
                return null;
            }
        }

        int blockCount = (data.Length + PakFormat.BlockSize - 1) / PakFormat.BlockSize;
        int tableBytes = 8 + (4 * blockCount);
        byte[] frame = new byte[(int)Zstd.Zstd.ZSTD_compressBound(PakFormat.BlockSize)];
        System.IO.MemoryStream output = new System.IO.MemoryStream();
        output.SetLength(tableBytes);
        output.Position = tableBytes;

        byte[] head = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(head, PakFormat.BlockSize);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(4), (uint)blockCount);
        byte[] sizes = new byte[4 * blockCount];

        for (int i = 0; i < blockCount; i++)
        {
            int start = i * PakFormat.BlockSize;
            ReadOnlySpan<byte> block = data.Slice(start, System.Math.Min(PakFormat.BlockSize, data.Length - start));
            nuint packed;
            fixed (byte* source = block)
            fixed (byte* destination = frame)
            {
                packed = Zstd.Zstd.ZSTD_compressCCtx(m_context, destination, (nuint)frame.Length, source,
                    (nuint)block.Length, CompressionLevel);
            }

            // A block that does not shrink is stored as it is, and read straight from the file.
            bool plain = (Zstd.Zstd.ZSTD_isError(packed) != 0) || (packed >= (nuint)block.Length);
            ReadOnlySpan<byte> stored = plain ? block : frame.AsSpan(0, (int)packed);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(sizes.AsSpan(4 * i), (uint)stored.Length);
            output.Write(stored);

            // The blocks do not shrink the entry: it is stored as it is.
            if (output.Length >= data.Length)
            {
                return null;
            }
        }

        byte[] result = output.ToArray();
        head.CopyTo(result, 0);
        sizes.CopyTo(result, 8);
        return result;
    }

    private bool WriteTo(BufferedStream output)
    {
        BinaryWriter writer = new BinaryWriter(output);

        // A placeholder, patched once the offsets are known.
        WriteHeader(writer, (ulong)m_entries.Count, 0, 0);

        List<ulong> offsets = [];
        foreach (PendingEntry entry in m_entries)
        {
            offsets.Add((ulong)output.Tell());
            if (entry.Data.Length > 0)
            {
                _ = writer.WriteBytes(entry.Data);
            }
        }

        ulong tocOffset = (ulong)output.Tell();
        for (int i = 0; i < m_entries.Count; i++)
        {
            byte[] locator = System.Text.Encoding.UTF8.GetBytes(m_entries[i].Locator);
            ushort locatorLength = (ushort)locator.Length;
            _ = writer.Write(locatorLength);
            if (locatorLength > 0)
            {
                _ = writer.WriteBytes(locator);
            }

            _ = writer.Write(offsets[i]);
            _ = writer.Write((ulong)m_entries[i].Data.Length);
            _ = writer.Write(m_entries[i].OriginalSize);
            _ = writer.Write(m_entries[i].Compression);
        }

        ulong tocSize = (ulong)output.Tell() - tocOffset;

        // Patch the header now that the table is placed.
        if (output.Seek(0, System.IO.SeekOrigin.Begin) != 0)
        {
            return false;
        }

        WriteHeader(writer, (ulong)m_entries.Count, tocOffset, tocSize);
        return writer.IsOk;
    }

    private static void WriteHeader(BinaryWriter writer, ulong entryCount, ulong tocOffset,
        ulong tocSize)
    {
        _ = writer.Write(PakFormat.PakMagic);
        _ = writer.Write(PakFormat.PakVersion);
        _ = writer.Write(entryCount);
        _ = writer.Write(tocOffset);
        _ = writer.Write(tocSize);
    }

    /// One pending entry, in the form it is stored.
    private readonly struct PendingEntry
    {
        public PendingEntry(string locator, byte[] data, ulong originalSize, ushort compression)
        {
            Locator = locator;
            Data = data;
            OriginalSize = originalSize;
            Compression = compression;
        }

        public string Locator { get; }

        public byte[] Data { get; }

        public ulong OriginalSize { get; }

        public ushort Compression { get; }
    }
}
