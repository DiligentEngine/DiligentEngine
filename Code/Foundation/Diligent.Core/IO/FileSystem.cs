using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Diligent.Core.IO;

/// Who may read a file a whole-file write makes: whoever its folder lets
/// (<see cref="FileAccessRule.Shared"/>), or its owner alone
/// (<see cref="FileAccessRule.OwnerOnly"/>, for a secret such as a token).
public enum FileAccessRule : byte
{
    Shared,
    OwnerOnly,
}

/// What <see cref="FileSystem.ListDirectory"/> calls for each child of a directory. The name is
/// the ENTRY's, not a path, and it is only valid for the length of the call.
public delegate void DirectoryEntry(ReadOnlySpan<char> name, bool isDirectory);

/// Whole-file helpers and the directory queries, on one surface.
///
/// The whole-file helpers go through <see cref="FileStream"/> rather than the framework's File,
/// so they exercise the same stack everything else in Core does.
///
/// As with <see cref="FileStream"/>, paths are strings here: every framework file API takes one,
/// so a span parameter would only hide a `ToString` per call.
public static partial class FileSystem
{
    /// Reads an entire file, replacing whatever <paramref name="outData"/> held. On failure it is
    /// left empty rather than partly filled.
    public static Result ReadFile(string path, List<byte> outData)
    {
        ArgumentNullException.ThrowIfNull(outData);
        outData.Clear();

        using FileStream file = new FileStream(path, FileMode.Read);
        if (!file.IsValid)
        {
            return ErrorCode.NotFound;
        }

        long size = file.Size();
        if (size < 0)
        {
            return ErrorCode.Internal;
        }

        if (size == 0)
        {
            return Result.Ok;
        }

        // A List cannot be longer than int.MaxValue, which the Beef never had to say because its
        // own int is the machine's word. A file that big is read as regions, not whole.
        if (size > int.MaxValue)
        {
            return ErrorCode.OutOfRange;
        }

        // SetCount is the framework's name for Beef's GrowUninitialized: the elements are there
        // to be written over, not zeroed first.
        CollectionsMarshal.SetCount(outData, (int)size);
        if (file.Read(CollectionsMarshal.AsSpan(outData)) != (int)size)
        {
            outData.Clear();
            return ErrorCode.Internal;
        }

        return Result.Ok;
    }

    /// Writes a buffer to a file, replacing its contents whole or not at all
    /// (<see cref="WriteFileAtomic(string, ReadOnlySpan{byte}, FileAccessRule)"/>): never a file
    /// cut short by a crash or a full disk.
    public static Result WriteFile(string path, ReadOnlySpan<byte> data) =>
        WriteFileAtomic(path, data);

    private static int s_temporaryWrites;

    /// The temporary a whole-file write goes to before it is moved over <paramref name="path"/>:
    /// "&lt;path&gt;.&lt;process&gt;-&lt;n&gt;.tmp", unique to the process and to the write, so
    /// two writers of one file never share a temporary. The ".tmp" ending is what file watchers
    /// skip.
    public static string TemporaryPathFor(string path)
    {
        int n = Interlocked.Increment(ref s_temporaryWrites);
        return $"{path}.{Environment.ProcessId}-{n}.tmp";
    }

    /// Writes a buffer to a file so that a reader, or the next run after a crash or a power loss,
    /// sees the old contents or the new ones, never a torn mix: the bytes go to a temporary beside
    /// the target (<see cref="TemporaryPathFor"/>), are flushed to the device, and the temporary
    /// is moved over the target (a rename on one volume replaces it atomically). A failed write
    /// leaves the target as it was and no temporary behind. <see cref="FileAccessRule.OwnerOnly"/>
    /// makes the temporary its owner's alone before the bytes go in.
    public static Result WriteFileAtomic(
        string path, ReadOnlySpan<byte> data, FileAccessRule access = FileAccessRule.Shared)
    {
        string temporary = TemporaryPathFor(path);
        bool written;
        {
            // Closed at the end of this block, before the move: Windows does not replace a file a
            // handle of this process still holds open for writing.
            using FileStream file = new FileStream(temporary, FileMode.Write);
            written = file.IsValid
                && (access == FileAccessRule.Shared || file.RestrictToOwner())
                && (data.Length == 0 || file.Write(data) == data.Length)
                && file.Sync();
        }

        return Commit(temporary, path, written);
    }

    /// <see cref="WriteFileAtomic(string, ReadOnlySpan{byte}, FileAccessRule)"/> for contents
    /// written as they are made, too large to hold in memory whole: `write` fills the temporary
    /// through the stream it is given (which seeks, to patch what it wrote) and answers whether
    /// every byte went in. False leaves the target as it was.
    public static Result WriteFileAtomic(string path, Func<IStream, bool> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        string temporary = TemporaryPathFor(path);
        bool written;
        {
            using FileStream file = new FileStream(temporary, FileMode.Write);
            written = file.IsValid && write(file) && file.Sync();
        }

        return Commit(temporary, path, written);
    }

    /// The temporary moved over the target when it was written, else removed.
    private static Result Commit(string temporary, string path, bool written)
    {
        if (!written || !MoveReplacing(temporary, path))
        {
            _ = DeleteFile(temporary);
            return ErrorCode.Internal;
        }

        return Result.Ok;
    }

    /// Moves a file that could not be read out of the way, so that what replaces it never writes
    /// over it and it can still be recovered by hand: to "&lt;path&gt;.unreadable", or
    /// "&lt;path&gt;.unreadable-2", -3 and on when that is taken. <paramref name="aside"/> is
    /// where it went; an error when it could not be moved, and then nothing may be written over
    /// it.
    public static Result SetAsideUnreadable(string path, out string aside)
    {
        aside = path + ".unreadable";
        for (int n = 2; FileExists(aside); n++)
        {
            aside = $"{path}.unreadable-{n}";
        }

        if (!MoveFile(path, aside))
        {
            aside = string.Empty;
            return ErrorCode.Internal;
        }

        return Result.Ok;
    }

    /// A move that replaces an existing target. The framework's `File.Move` with overwrite is
    /// POSIX `rename` on Linux, which does; on Windows it is `MoveFileEx`, which refuses to
    /// replace a file another handle has open, even one opened with FILE_SHARE_DELETE, so a save
    /// over a file a reader held failed there. A rename with POSIX semantics (Windows 10 1809 and
    /// later, NTFS) replaces it, and the reader keeps the file it opened. Where that is not
    /// supported (an older system, a FAT volume), MoveFileEx, which is what `File.Move` is.
    private static bool MoveReplacing(string from, string to)
    {
        if (OperatingSystem.IsWindows() && PosixRename(from, to))
        {
            return true;
        }

        try
        {
            File.Move(from, to, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// FILE_RENAME_INFO, its name running on past the record:
    ///
    ///     0   DWORD  Flags
    ///     8   HANDLE RootDirectory
    ///     16  DWORD  FileNameLength
    ///     20  WCHAR  FileName[]
    ///
    /// The Beef declared that as a struct and took `offsetof` of its last field. Those offsets
    /// are the ABI, so they are written here rather than asked of a layout at run time, which is
    /// also what keeps this reflection-free for the AOT player.
    private static bool PosixRename(string from, string to)
    {
        const int NameOffset = 20;

        int nameBytes = to.Length * sizeof(char);
        int size = NameOffset + nameBytes + sizeof(char); // room for the terminator as well

        // In words, so the record is aligned for the handle at offset 8.
        Span<long> words = size <= 1024 ? stackalloc long[128] : new long[(size + 7) / 8];
        Span<byte> record = MemoryMarshal.AsBytes(words);
        record.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(
            record, RenameReplaceIfExists | RenamePosixSemantics);
        BinaryPrimitives.WriteUInt32LittleEndian(record[16..], (uint)nameBytes); // no terminator
        to.CopyTo(MemoryMarshal.Cast<byte, char>(record[NameOffset..]));

        nint handle = CreateFileW(
            from,
            Delete | Synchronize,
            ShareReadWriteDelete,
            0,
            OpenExisting,
            FileAttributeNormal,
            0);
        if (handle == InvalidHandle)
        {
            return false;
        }

        int renamed = SetFileInformationByHandle(
            handle, FileRenameInfoEx, ref record[0], (uint)(NameOffset + nameBytes));
        _ = CloseHandle(handle);
        return renamed != 0;
    }

    public static bool FileExists(string path) => File.Exists(path);

    // EVERY entry, the way readdir answers. The framework's default skips hidden and system
    // entries, and on Linux and macOS a name with a leading dot IS hidden to it, so a listing
    // left out `.dataroot` and every other dotfile: a recursive remove then found the folder not
    // empty and failed. Windows marks nothing hidden by its name, which is why it never showed.
    private static readonly EnumerationOptions s_everyEntry = new EnumerationOptions
    {
        AttributesToSkip = 0,
    };

    /// Calls <paramref name="onEntry"/> for each immediate child of a directory, with the entry's
    /// NAME rather than its path. False when the directory cannot be opened.
    ///
    /// A callback rather than a filled list: the name is only valid during the call, and Core has
    /// no business deciding who owns a copy of it.
    public static bool ListDirectory(string path, DirectoryEntry onEntry)
    {
        ArgumentNullException.ThrowIfNull(onEntry);
        if (!Directory.Exists(path))
        {
            return false;
        }

        // The transform is handed a `ref FileSystemEntry` whose FileName is a span into the
        // platform's own buffer, which is the Beef's "valid only during the call" contract
        // exactly, and the only route in the framework that does not allocate a string per entry.
        // The entry is addressable there and nowhere else, so the callback runs inside the
        // transform and the enumeration itself yields nothing anyone looks at. It also leaves the
        // self and parent links out, which the Beef had to skip by hand.
        FileSystemEnumerable<byte> entries = new FileSystemEnumerable<byte>(
            path,
            (ref FileSystemEntry entry) =>
            {
                onEntry(entry.FileName, entry.IsDirectory);
                return 0;
            },
            s_everyEntry);

        foreach (byte _ in entries)
        {
        }

        return true;
    }

    /// Size and last-write time of one regular file. False when the path is not one.
    ///
    /// The time is in ticks rather than whole seconds. A stat sweep diffs these to find what
    /// changed, and a file edited twice within one second is exactly the case a
    /// second-granularity stamp cannot see.
    ///
    /// The Beef walked the parent directory looking for the entry, because that was the one place
    /// its corlib gave both numbers at once. A FileInfo gives both from one stat, and its Exists
    /// is false for a directory as well as for something absent, which is both of the cases the
    /// walk was ruling out.
    public static bool TryStat(string path, out long size, out long modifiedTicks)
    {
        size = 0;
        modifiedTicks = 0;

        try
        {
            FileInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                return false;
            }

            size = info.Length;
            modifiedTicks = info.LastWriteTimeUtc.Ticks;
            return true;
        }
        catch (Exception e) when (e is IOException or ArgumentException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// Moves a file OR a directory, which is what the Beef's one line did: its `File.Move` was
    /// the platform rename (MoveFileW, rename), and both move a directory as happily as a file.
    /// .NET splits them and `File.Move` refuses a directory outright, so the directory case is
    /// named here rather than left to each caller to discover. A content group's rename is a
    /// directory move, and that is how this was found.
    public static bool MoveFile(string from, string to)
    {
        try
        {
            if (Directory.Exists(from))
            {
                Directory.Move(from, to);
                return true;
            }

            File.Move(from, to);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// The directory holding this executable.
    ///
    /// Discovery anchors here rather than at the working directory, which is unreliable: an
    /// application launched from a menu or a desktop entry inherits whatever directory the
    /// launcher happened to be in.
    ///
    /// `AppContext.BaseDirectory` rather than the executable's own path, which is what the Beef
    /// asked for: they are the same folder for the AOT player and for any app with its own host,
    /// and where they differ (`dotnet run`, `dotnet test`) the base directory is the one holding
    /// the application's files while the process path names the shared host. It ends in a
    /// separator, which is trimmed so this reads as a directory path like every other.
    public static string ExecutableDirectory =>
        System.IO.Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    public static string CurrentDirectory => Directory.GetCurrentDirectory();

    public static bool DeleteFile(string path)
    {
        try
        {
            // The framework treats an absent file as deleted, where the Beef's primitive reported
            // the failure. Every caller here wants the file gone, so idempotent is the useful
            // answer; nothing reads this to find out whether the file had been there.
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    public static bool DirectoryExists(string path) => Directory.Exists(path);

    /// Gives the file at <paramref name="path"/> the Unix permission bits
    /// <paramref name="mode"/> (0755 is 0x1ED), as an unpacked download that carries executables
    /// needs. True with nothing done where files have no Unix mode (Windows); false when the
    /// platform refuses.
    public static bool SetPermissions(string path, uint mode)
    {
        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            File.SetUnixFileMode(path, (UnixFileMode)(mode & 0x1FF));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    public static bool CreateDirectory(string path)
    {
        try
        {
            _ = Directory.CreateDirectory(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// Empty directories only, which is all the platform primitive does. A populated one fails
    /// quietly, which is how stale test scratch directories accumulate.
    public static bool RemoveDirectory(string path)
    {
        try
        {
            Directory.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// A directory and everything under it. A directory that is already absent counts as gone, so
    /// this is idempotent.
    ///
    /// A link is removed, never walked: walking it would delete what it points to, which may lie
    /// outside the tree being removed. (The platform's listing reports a link to a directory as a
    /// directory, so a link inside the tree would be walked too.)
    ///
    /// Written out rather than handed to the framework's recursive Delete, which has its own
    /// answers on links, on read-only files and on a directory that is already gone, none of them
    /// in its contract.
    public static bool RemoveDirectoryRecursive(string path)
    {
        if (IsSymbolicLink(path))
        {
            // A directory link on Windows goes by RemoveDirectory.
            return DeleteFile(path) || RemoveDirectory(path);
        }

        if (!Directory.Exists(path))
        {
            return true;
        }

        List<string> files = [];
        List<string> folders = [];
        _ = ListDirectory(path, (name, isDirectory) =>
        {
            string child = Path.Join(path, name);
            (isDirectory && !IsSymbolicLink(child) ? folders : files).Add(child);
        });

        bool removed = true;
        foreach (string folder in folders)
        {
            removed &= RemoveDirectoryRecursive(folder);
        }

        foreach (string file in files)
        {
            if (IsSymbolicLink(file))
            {
                removed &= DeleteFile(file) || RemoveDirectory(file);
                continue;
            }

            // A read-only file is deleted too, as the platform's tree delete does.
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException
                or ArgumentException)
            {
                // It may not have been read-only, and the delete below will say either way.
            }

            removed &= DeleteFile(file);
        }

        _ = RemoveDirectory(path);
        return removed && !Directory.Exists(path);
    }

    /// Whether <paramref name="path"/> itself is a symbolic link (on Windows, any reparse point:
    /// a symlink or a junction), not what it points to.
    ///
    /// `LinkTarget` is the framework's answer for both, read without following, so the Beef's
    /// GetFileAttributesW and readlink are both gone.
    public static bool IsSymbolicLink(string path)
    {
        try
        {
            FileSystemInfo info = Directory.Exists(path)
                ? new DirectoryInfo(path)
                : new FileInfo(path);
            return info.LinkTarget is not null;
        }
        catch (Exception e) when (e is IOException or ArgumentException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// Makes <paramref name="link"/> point to <paramref name="target"/>;
    /// <paramref name="directory"/> when the target is one (Windows needs to know). False when
    /// the platform refuses (Windows without developer mode or the privilege).
    public static bool CreateSymbolicLink(string target, string link, bool directory)
    {
        try
        {
            // The framework takes them the other way round, the link first.
            _ = directory
                ? Directory.CreateSymbolicLink(link, target)
                : File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException
            or ArgumentException or NotSupportedException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <paramref name="path"/> with every symbolic link followed, absolute; false (and nothing
    /// set) when it does not exist. How the folder of a command found on PATH is learned when
    /// PATH holds a link to it (a snap's tools).
    ///
    /// Still the platform call the Beef made. The framework's ResolveLinkTarget answers for a
    /// path that IS a link and nothing for one that merely leads through one, and GetFullPath
    /// follows no links at all, so neither is this.
    public static bool TryResolveLinks(string path, [NotNullWhen(true)] out string? resolved)
    {
        resolved = null;

        if (OperatingSystem.IsWindows())
        {
            // Opened for no access (backup semantics, so a folder opens too): enough to ask the
            // final path of what the links lead to.
            nint handle = CreateFileW(
                path, 0, ShareReadWriteDelete, 0, OpenExisting, FileFlagBackupSemantics, 0);
            if (handle == InvalidHandle)
            {
                return false;
            }

            // In ushorts, because `char` is not blittable to the interop generator: its native
            // width is a marshalling decision there, while a UTF-16 code unit is just 16 bits.
            Span<ushort> units = stackalloc ushort[PathChars];
            uint length = GetFinalPathNameByHandleW(
                handle, ref units[0], PathChars, FileNameNormalized);
            _ = CloseHandle(handle);
            if (length == 0 || length >= PathChars)
            {
                return false;
            }

            ReadOnlySpan<char> text = MemoryMarshal.Cast<ushort, char>(units)[..(int)length];

            // "\\?\C:\..." for a drive path: the prefix goes ("\\?\UNC\..." stays as it is).
            if (text.Length > 5 && text[0] == '\\' && text[1] == '\\' && text[2] == '?' &&
                text[3] == '\\' && text[5] == ':')
            {
                text = text[4..];
            }

            resolved = text.ToString();
            return true;
        }

        Span<byte> narrow = stackalloc byte[PathChars]; // PATH_MAX on Linux
        if (Realpath(path, ref narrow[0]) == 0)
        {
            return false;
        }

        int end = narrow.IndexOf((byte)0);
        resolved = Encoding.UTF8.GetString(narrow[..(end < 0 ? narrow.Length : end)]);
        return true;
    }

    /// What the two platform calls below are given room to answer in: PATH_MAX on Linux, and
    /// more than a Windows path can be.
    private const int PathChars = 4096;

    private const nint InvalidHandle = -1;
    private const uint Delete = 0x00010000;
    private const uint Synchronize = 0x00100000;
    private const uint ShareReadWriteDelete = 0x7;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x80;
    private const uint FileFlagBackupSemantics = 0x02000000;
    private const uint FileNameNormalized = 0x0;
    private const uint RenameReplaceIfExists = 0x1;
    private const uint RenamePosixSemantics = 0x2;

    /// FILE_INFO_BY_HANDLE_CLASS's FileRenameInfoEx.
    private const int FileRenameInfoEx = 22;

    [LibraryImport("kernel32", EntryPoint = "CreateFileW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFileW(
        string name,
        uint access,
        uint share,
        nint security,
        uint disposition,
        uint flags,
        nint templateFile);

    [LibraryImport("kernel32", EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    private static partial int SetFileInformationByHandle(
        nint file, int infoClass, ref byte info, uint size);

    [LibraryImport("kernel32", EntryPoint = "CloseHandle")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("kernel32", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    private static partial uint GetFinalPathNameByHandleW(
        nint file, ref ushort path, uint count, uint flags);

    [LibraryImport("libc", EntryPoint = "realpath", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Realpath(string path, ref byte resolved);
}
