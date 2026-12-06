using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Zip;
using FileMode = Diligent.Core.IO.FileMode;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.VFS.Zip;

/// A read-only VFS backend over the files under one folder of a zip archive (an Android APK's
/// assets/Game/, say).
///
/// A stored entry is read in place, as a region of the archive file (FileRegionStream), so a large
/// stored file (a game's Content.pak) is never copied whole; a deflated one is inflated into
/// memory on Open. StoredRegion names where a stored entry lies, so another backend can read it in
/// place too (a PakFileSystem over the pak inside the APK). Separate from Diligent.VFS so the zip
/// reader, and its zlib, stay out of it.
///
/// IDisposable where the Beef had a destructor: it holds the archive's file open for its life.
public sealed class ZipFileSystem : IFileSystem, IEnumerableFileSystem, IDisposable
{
    private readonly ZipArchive m_archive = new ZipArchive();
    private readonly List<Entry> m_entries = [];

    /// Path to index. A scan per lookup is quadratic for an archive holding a whole game.
    private readonly Dictionary<string, int> m_byPath = [];

    /// The archive's reader is one stream, so one inflate at a time.
    private readonly Lock m_readLock = new Lock();

    /// The reader's stream (inflating), kept open for the archive's life.
    private FileStream? m_archiveFile;

    /// The files of the zip at zipPath under folder (a prefix such as "assets/Game"; empty for the
    /// whole archive), each named by its path below it.
    public ZipFileSystem(string zipPath, string folder)
    {
        ArchivePath = zipPath;
        Error = string.Empty;
        m_archiveFile = new FileStream(zipPath, FileMode.Read);
        Load(folder);
    }

    /// True when the archive opened and its directory read.
    public bool IsValid { get; private set; }

    /// Why it did not, said for a person.
    public string Error { get; private set; }

    public int EntryCount => m_entries.Count;

    public string ArchivePath { get; }

    /// Where a stored (uncompressed) file lies in the archive file, to read in place. False for a
    /// file it does not hold or one that is compressed.
    public bool StoredRegion(string path, out ulong offset, out ulong size)
    {
        offset = 0;
        size = 0;
        Entry? entry = Find(path);
        if ((entry == null) || (entry.Method != 0))
        {
            return false;
        }

        offset = entry.DataOffset;
        size = entry.Size;
        return true;
    }

    // ---- IFileSystem ----

    /// A stream over a file, which THE CALLER OWNS: a region of the archive for a stored file, its
    /// inflated bytes for a deflated one. Null for a file it does not hold, or any mode but Read.
    public IStream? Open(string path, FileMode mode)
    {
        Entry? entry = (IsValid && (mode == FileMode.Read)) ? Find(path) : null;
        if (entry == null)
        {
            return null;
        }

        if (entry.Method == 0)
        {
            // In place: its own handle on the archive, so readers on other threads never share a
            // position.
            FileRegionStream region =
                new FileRegionStream(ArchivePath, entry.DataOffset, entry.Size);
            if (!region.IsValid)
            {
                region.Dispose();
                return null;
            }

            return region;
        }

        List<byte> bytes = [];
        lock (m_readLock)
        {
            if (!m_archive.Read(entry.Source, bytes, out _))
            {
                return null;
            }
        }

        MemoryStream stream = new MemoryStream();
        if (bytes.Count > 0)
        {
            _ = stream.Write(CollectionsMarshal.AsSpan(bytes));
        }

        _ = stream.Seek(0, SeekOrigin.Begin);
        return stream;
    }

    /// A file it holds, or a folder with a file below it.
    public bool Exists(string path)
    {
        if (!IsValid)
        {
            return false;
        }

        if (Find(path) != null)
        {
            return true;
        }

        foreach (Entry entry in m_entries)
        {
            if (RelativeUnder(entry.Path, path, out _))
            {
                return true;
            }
        }

        return false;
    }

    // ---- IEnumerableFileSystem ----

    /// Synthesises folders from the paths, as a zip need not list its folders.
    public Result Enumerate(string folder, List<DirEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(outEntries);

        if (!IsValid)
        {
            return ErrorCode.NotFound;
        }

        foreach (Entry entry in m_entries)
        {
            if (!RelativeUnder(entry.Path, folder, out ReadOnlySpan<char> relative))
            {
                continue;
            }

            int slash = relative.IndexOf('/');
            if (slash < 0)
            {
                outEntries.Add(new DirEntry(new string(relative), false));
                continue;
            }

            ReadOnlySpan<char> directory = relative[..slash];
            if (!ContainsDirectory(outEntries, directory))
            {
                outEntries.Add(new DirEntry(new string(directory), true));
            }
        }

        return Result.Ok;
    }

    public void Dispose()
    {
        m_archiveFile?.Dispose();
        m_archiveFile = null;
    }

    // ---- internals ----

    /// Whether path lies below folder (empty: everything does), with the rest in relative.
    private static bool RelativeUnder(string path, string folder,
        out ReadOnlySpan<char> relative)
    {
        relative = default;
        ReadOnlySpan<char> under = folder;
        while (!under.IsEmpty && (under[^1] == '/'))
        {
            under = under[..^1];
        }

        if (under.IsEmpty)
        {
            relative = path;
            return path.Length != 0;
        }

        if ((path.Length <= under.Length + 1)
            || !path.AsSpan(0, under.Length).SequenceEqual(under)
            || (path[under.Length] != '/'))
        {
            return false;
        }

        relative = path.AsSpan(under.Length + 1);
        return true;
    }

    private static bool ContainsDirectory(List<DirEntry> entries, ReadOnlySpan<char> name)
    {
        foreach (DirEntry entry in entries)
        {
            if (entry.IsDirectory && name.SequenceEqual(entry.Name))
            {
                return true;
            }
        }

        return false;
    }

    private void Load(string folder)
    {
        if ((m_archiveFile == null) || !m_archiveFile.IsValid)
        {
            Error = string.Create(CultureInfo.InvariantCulture,
                $"cannot open {ArchivePath}");
            return;
        }

        if (!m_archive.Open(m_archiveFile, out string error))
        {
            Error = error;
            return;
        }

        foreach (ZipEntry zipEntry in m_archive.Entries)
        {
            if (zipEntry.Directory)
            {
                continue;
            }

            if (!RelativeUnder(zipEntry.Name, folder, out ReadOnlySpan<char> below))
            {
                continue;
            }

            if (!m_archive.DataOffset(zipEntry, out ulong dataOffset, out error))
            {
                Error = error;
                return;
            }

            Entry entry = new Entry(new string(below), dataOffset, zipEntry.Size,
                zipEntry.Method, zipEntry);
            m_byPath[entry.Path] = m_entries.Count;
            m_entries.Add(entry);
        }

        IsValid = true;
    }

    private Entry? Find(string path) =>
        m_byPath.TryGetValue(path, out int index) ? m_entries[index] : null;

    private sealed class Entry
    {
        public Entry(string path, ulong dataOffset, ulong size, ushort method, ZipEntry source)
        {
            Path = path;
            DataOffset = dataOffset;
            Size = size;
            Method = method;
            Source = source;
        }

        /// Its path below the folder.
        public string Path { get; }

        /// Where its data starts in the archive.
        public ulong DataOffset { get; }

        /// Its bytes once extracted.
        public ulong Size { get; }

        /// 0 stored, 8 deflate.
        public ushort Method { get; }

        /// BORROWED: the archive's entry, which lives as long as the archive.
        public ZipEntry Source { get; }
    }
}
