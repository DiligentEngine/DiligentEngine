using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core.IO;
using Zlib;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Zip;

/// One file or folder in an archive, as its central directory names it.
public sealed class ZipEntry
{
    /// Its path in the archive, with forward slashes ("Scenes/Level1.scene").
    public string Name { get; set; } = string.Empty;

    /// Its bytes once extracted.
    public ulong Size { get; set; }

    /// Its bytes in the archive.
    public ulong CompressedSize { get; set; }

    /// The CRC-32 of its extracted bytes.
    public uint Crc { get; set; }

    /// 0 stored, 8 deflate.
    public ushort Method { get; set; }

    /// Where its local header starts.
    public ulong LocalHeader { get; set; }

    /// A folder (its name ends with '/').
    public bool Directory { get; set; }

    /// Its Unix permission bits (0755 is 0x1ED) when a Unix host made the archive, which keeps the
    /// file's mode in the high half of the entry's external attributes; 0 when it says none (a
    /// DOS or Windows host's, or a Unix one's that left them out). Extracting sets them.
    public uint Mode { get; set; }
}

/// The free functions the Beef declared in a bare `static` block, which C# has no counterpart for:
/// a named static class is where they live.
public static class Zip
{
    /// The CRC-32 (IEEE 802.3, as zip uses) of bytes, continuing from crc.
    public static unsafe uint Crc32(ReadOnlySpan<byte> bytes, uint crc = 0)
    {
        // zlib's, fed in pieces its 32-bit count holds.
        CULong value = new CULong(crc);
        int at = 0;
        fixed (byte* start = bytes)
        {
            while (at < bytes.Length)
            {
                int piece = int.Min(bytes.Length - at, 1 << 30);
                value = Zlib.Zlib.z_crc32(value, start + at, (uint)piece);
                at += piece;
            }
        }

        return (uint)value.Value;
    }

    /// Whether an entry's name stays inside the folder it is extracted to: a relative path with no
    /// "..", no drive letter, and no empty name. Backslashes count as separators.
    public static bool IsSafeEntryName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || (name[0] == '/') || (name[0] == '\\'))
        {
            return false;
        }

        if ((name.Length >= 2) && (name[1] == ':'))
        {
            // A drive letter.
            return false;
        }

        int start = 0;
        for (int i = 0; i <= name.Length; i++)
        {
            if ((i < name.Length) && (name[i] != '/') && (name[i] != '\\'))
            {
                continue;
            }

            if (name[start..i].SequenceEqual(".."))
            {
                return false;
            }

            start = i + 1;
        }

        return true;
    }
}

/// A zip archive (PKWARE's APPNOTE format, as zip tools and release assets write it), read for the
/// sample downloads.
///
/// The central directory is read from the end of the stream; each entry is stored or deflated
/// (inflated by zlib) and checked against its CRC-32. Extracting writes every entry under a
/// folder, refusing the whole archive before anything is written when a name would land outside
/// it. Not read: Zip64 (over 4 GB or 65535 entries), encrypted entries, and compression methods
/// other than stored and deflate.
public sealed class ZipArchive
{
    private const uint EndOfDirectorySignature = 0x06054b50;
    private const uint DirectoryEntrySignature = 0x02014b50;
    private const uint LocalHeaderSignature = 0x04034b50;
    private const uint Zip64LocatorSignature = 0x07064b50;

    /// The end record without its comment.
    private const int EndSize = 22;

    /// A directory entry without its name and extras.
    private const int DirectoryEntrySize = 46;

    /// A local header without its name and extras.
    private const int LocalHeaderSize = 30;

    /// The hosts, in the high byte of a directory entry's "version made by", whose external
    /// attributes carry a Unix mode: Unix, and Darwin (OS X).
    private const byte HostUnix = 3;
    private const byte HostDarwin = 19;

    /// The permission bits of a mode (0777): not its file type, nor setuid, setgid or sticky, which
    /// an extracted download has no business setting.
    private const uint PermissionBits = 0x1FF;

    private readonly List<ZipEntry> m_entries = [];

    /// BORROWED: the caller's, outliving the archive.
    private IStream? m_stream;

    public List<ZipEntry> Entries => m_entries;

    /// The extracted bytes of all its files together.
    public ulong TotalSize
    {
        get
        {
            ulong total = 0;
            foreach (ZipEntry e in m_entries)
            {
                total += e.Directory ? 0 : e.Size;
            }

            return total;
        }
    }

    /// Reads the central directory of the zip in stream, which must outlive the archive. False
    /// with error, said for a person, when it is not a zip this reads.
    public bool Open(IStream stream, out string error)
    {
        ArgumentNullException.ThrowIfNull(stream);

        m_stream = stream;
        m_entries.Clear();
        error = string.Empty;

        long length = stream.Size();
        if (length < EndSize)
        {
            error = "not a zip archive (too short)";
            return false;
        }

        // The end record is the last thing in the file, before a comment of up to 64 KB.
        int tail = (int)long.Min(length, EndSize + 0xFFFF);
        List<byte> end = [];
        if (!ReadAt(stream, (ulong)(length - tail), tail, end))
        {
            error = "the archive could not be read";
            return false;
        }

        Span<byte> endBytes = CollectionsMarshal.AsSpan(end);
        int at = tail - EndSize + 1;
        bool found = false;
        while (at-- > 0)
        {
            if (U32(endBytes[at..]) == EndOfDirectorySignature)
            {
                found = true;
                break;
            }
        }

        if (!found)
        {
            error = "not a zip archive (no end of central directory)";
            return false;
        }

        Span<byte> record = endBytes[at..];
        ushort count = U16(record[10..]);
        uint directorySize = U32(record[12..]);
        uint directoryAt = U32(record[16..]);
        if (((at >= 20) && (U32(endBytes[(at - 20)..]) == Zip64LocatorSignature))
            || (count == 0xFFFF) || (directoryAt == 0xFFFFFFFF))
        {
            error = "a Zip64 archive (over 4 GB or 65535 entries) is not read";
            return false;
        }

        if ((ulong)directoryAt + directorySize > (ulong)length)
        {
            error = "the archive is cut short (its directory runs past its end)";
            return false;
        }

        List<byte> directory = [];
        if (!ReadAt(stream, directoryAt, (int)directorySize, directory))
        {
            error = "the archive's directory could not be read";
            return false;
        }

        Span<byte> directoryBytes = CollectionsMarshal.AsSpan(directory);
        int p = 0;
        for (int i = 0; i < count; i++)
        {
            if ((p + DirectoryEntrySize > directory.Count)
                || (U32(directoryBytes[p..]) != DirectoryEntrySignature))
            {
                error = "the archive's directory is damaged";
                return false;
            }

            Span<byte> e = directoryBytes[p..];
            ushort flags = U16(e[8..]);
            int nameLength = U16(e[28..]);
            int extraLength = U16(e[30..]);
            int commentLength = U16(e[32..]);
            if (p + DirectoryEntrySize + nameLength + extraLength + commentLength
                > directory.Count)
            {
                error = "the archive's directory is damaged";
                return false;
            }

            ZipEntry entry = new ZipEntry();
            entry.Method = U16(e[10..]);
            entry.Crc = U32(e[16..]);
            entry.CompressedSize = U32(e[20..]);
            entry.Size = U32(e[24..]);
            entry.LocalHeader = U32(e[42..]);
            byte host = (byte)(U16(e[4..]) >> 8);
            if ((host == HostUnix) || (host == HostDarwin))
            {
                entry.Mode = (U32(e[38..]) >> 16) & PermissionBits;
            }

            // The name is stored bytes, which the format says are either CP437 or, with the UTF-8
            // flag, UTF-8. Read as UTF-8: that is what every tool the engine downloads from
            // writes, and the Beef read the same bytes straight into its String.
            entry.Name = Encoding.UTF8.GetString(
                e.Slice(DirectoryEntrySize, nameLength));
            entry.Directory = entry.Name.EndsWith('/');

            if ((flags & 1) != 0)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name} is encrypted, which is not read");
                return false;
            }

            if ((entry.CompressedSize == 0xFFFFFFFF) || (entry.Size == 0xFFFFFFFF)
                || (entry.LocalHeader == 0xFFFFFFFF))
            {
                error = "a Zip64 archive (over 4 GB or 65535 entries) is not read";
                return false;
            }

            m_entries.Add(entry);
            p += DirectoryEntrySize + nameLength + extraLength + commentLength;
        }

        return true;
    }

    /// Where an entry's data starts in the archive, past its local header: a stored entry is its
    /// bytes there, to read in place. False with error when the local header is missing or
    /// damaged.
    public bool DataOffset(ZipEntry entry, out ulong offset, out string error)
    {
        ArgumentNullException.ThrowIfNull(entry);

        offset = 0;
        error = string.Empty;

        // The data follows the local header, whose name and extras may differ from the
        // directory's.
        List<byte> header = [];
        if ((m_stream == null)
            || !ReadAt(m_stream, entry.LocalHeader, LocalHeaderSize, header)
            || (U32(CollectionsMarshal.AsSpan(header)) != LocalHeaderSignature))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Name}: its local header is missing or damaged");
            return false;
        }

        Span<byte> headerBytes = CollectionsMarshal.AsSpan(header);
        offset = entry.LocalHeader + LocalHeaderSize + U16(headerBytes[26..])
            + U16(headerBytes[28..]);
        return true;
    }

    /// An entry's bytes, inflated and checked against its CRC, replacing what outBytes held. False
    /// with error when they cannot be read, do not inflate, or do not match.
    public unsafe bool Read(ZipEntry entry, List<byte> outBytes, out string error)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(outBytes);

        outBytes.Clear();
        error = string.Empty;

        if (m_stream == null)
        {
            error = "no archive is open";
            return false;
        }

        if ((entry.Method != 0) && (entry.Method != 8))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Name} is compressed by method {entry.Method}, which is not read (only stored and deflate)");
            return false;
        }

        if (!DataOffset(entry, out ulong dataAt, out error))
        {
            return false;
        }

        List<byte> packed = [];
        if (!ReadAt(m_stream, dataAt, (int)entry.CompressedSize, packed))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Name}: the archive ends before its data does");
            return false;
        }

        if (entry.Method == 0)
        {
            if (entry.CompressedSize != entry.Size)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name}: a stored entry whose sizes differ");
                return false;
            }

            outBytes.AddRange(packed);
        }
        else
        {
            // Raw deflate (zip keeps no zlib header), into a buffer of the size the directory
            // gives: it must end the stream exactly there. Sizes fit zlib's 32-bit counts, as
            // Zip64 is refused.
            for (int i = 0; i < (int)entry.Size; i++)
            {
                outBytes.Add(0);
            }

            bool whole;
            fixed (byte* input = CollectionsMarshal.AsSpan(packed))
            fixed (byte* output = CollectionsMarshal.AsSpan(outBytes))
            {
                ZStream z = default;
                z.NextIn = input;
                z.AvailIn = (uint)packed.Count;
                z.NextOut = output;
                z.AvailOut = (uint)outBytes.Count;

                bool started = Zlib.Zlib.z_inflateInit2(&z, -Zlib.Zlib.MAX_WBITS)
                    == Zlib.Zlib.Z_OK;
                int result = started
                    ? Zlib.Zlib.z_inflate(&z, Zlib.Zlib.Z_FINISH)
                    : Zlib.Zlib.Z_MEM_ERROR;
                whole = (result == Zlib.Zlib.Z_STREAM_END)
                    && ((ulong)z.TotalOut.Value == entry.Size);
                if (started)
                {
                    _ = Zlib.Zlib.z_inflateEnd(&z);
                }
            }

            if (!whole)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name} does not inflate (the archive is damaged)");
                outBytes.Clear();
                return false;
            }
        }

        if (Zip.Crc32(CollectionsMarshal.AsSpan(outBytes)) != entry.Crc)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Name} does not match its checksum (the archive is damaged)");
            outBytes.Clear();
            return false;
        }

        return true;
    }

    /// Writes every entry under directory (made as needed), telling progress the bytes written of
    /// the total after each file, each file given the mode the archive keeps for it (ZipEntry.Mode;
    /// none kept, a new file's default). Every name is checked first: one that would land outside
    /// directory refuses the archive, and nothing is written. False with error at the first
    /// failure (the files before it stay).
    public bool ExtractAll(string directory, out string error,
        Action<ulong, ulong>? progress = null)
    {
        error = string.Empty;

        foreach (ZipEntry entry in m_entries)
        {
            if (!Zip.IsSafeEntryName(entry.Name))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"the archive names a file outside its folder ({entry.Name}): nothing was extracted");
                return false;
            }
        }

        if (!CreateDirectory(directory))
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{directory} could not be made");
            return false;
        }

        ulong total = TotalSize;
        ulong done = 0;
        List<byte> bytes = [];
        foreach (ZipEntry entry in m_entries)
        {
            string path = Path.Join(directory, entry.Name);
            if (entry.Directory)
            {
                if (!CreateDirectory(path))
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"{path} could not be made");
                    return false;
                }

                continue;
            }

            if (!Read(entry, bytes, out error))
            {
                return false;
            }

            _ = CreateDirectory(new string(Path.Parent(path)));
            if (WriteFile(path, CollectionsMarshal.AsSpan(bytes)).IsError)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{path} could not be written");
                return false;
            }

            if ((entry.Mode != 0) && !SetPermissions(path, entry.Mode))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{path} could not be given its mode");
                return false;
            }

            done += entry.Size;
            progress?.Invoke(done, total);
        }

        return true;
    }

    private static ushort U16(ReadOnlySpan<byte> p) => (ushort)(p[0] | (p[1] << 8));

    private static uint U32(ReadOnlySpan<byte> p) =>
        p[0] | ((uint)p[1] << 8) | ((uint)p[2] << 16) | ((uint)p[3] << 24);

    /// Reads size bytes at `at` into outBytes; false when the stream ends first.
    private static bool ReadAt(IStream stream, ulong at, int size, List<byte> outBytes)
    {
        outBytes.Clear();
        for (int i = 0; i < size; i++)
        {
            outBytes.Add(0);
        }

        if (stream.Seek((long)at, SeekOrigin.Begin) < 0)
        {
            return false;
        }

        return (size == 0) || (stream.Read(CollectionsMarshal.AsSpan(outBytes)) == size);
    }
}
