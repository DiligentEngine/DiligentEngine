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
/// The archive lives in its own project so a compression codec never pulls into the core VFS,
/// which every consumer links.
///
/// The Beef declared these at namespace scope in a `static {}` block; C# has no such block, so
/// they are a static class, as the rest of the port does it.
public static class PakFormat
{
    /// 'RPAK', little-endian.
    public const uint PakMagic = 0x4B415052;

    public const uint PakVersion = 1;

    public const ushort CompressionNone = 0;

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
        if (entry.Compression != PakFormat.CompressionNone)
        {
            return null;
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
        if (!reader.IsOk || (magic != PakFormat.PakMagic) || (version != PakFormat.PakVersion))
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
            // outside it would hand a reader the header's or the table's bytes, or nothing. Only
            // the stored compression exists, so any other marks a corrupt table.
            if ((entry.Offset < (ulong)PakFormat.PakHeaderSize) || (entry.Offset > tocOffset)
                || (entry.StoredSize > tocOffset - entry.Offset)
                || (entry.Compression != PakFormat.CompressionNone))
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

/// The offline writer: add entries, then write the archive.
///
/// Nothing reads a .pak into existence at runtime, so this has no counterpart on the PakFileSystem
/// side. It is a build-time tool that happens to live beside the reader so the two cannot disagree
/// about the format.
public sealed class PakBuilder
{
    private readonly List<PendingEntry> m_entries = [];

    public int Count => m_entries.Count;

    /// Copies the data immediately, so the caller may reuse its buffer straight after.
    public void Add(string locator, ReadOnlySpan<byte> data) =>
        m_entries.Add(new PendingEntry(locator, data.ToArray()));

    /// The archive, written to `path` as it is laid out: an archive is a whole game's content,
    /// larger than one array holds.
    public Result Write(string path) =>
        FileSystem.WriteFileAtomic(path, file =>
        {
            using BufferedStream buffered = new BufferedStream(file, 1024 * 1024);
            return WriteTo(buffered) && buffered.Flush();
        });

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

            ulong size = (ulong)m_entries[i].Data.Length;
            _ = writer.Write(offsets[i]);

            // Stored, then original, since nothing is compressed yet.
            _ = writer.Write(size);
            _ = writer.Write(size);
            _ = writer.Write(PakFormat.CompressionNone);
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

    /// One pending entry. The Beef made this `IDisposable` to free the locator and the data it
    /// owned; both are collected here, so it is a plain record.
    private readonly struct PendingEntry
    {
        public PendingEntry(string locator, byte[] data)
        {
            Locator = locator;
            Data = data;
        }

        public string Locator { get; }

        public byte[] Data { get; }
    }
}
