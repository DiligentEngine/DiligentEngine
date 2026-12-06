using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS;

/// Backs logical paths with a real directory prefix.
///
/// Reads, enumerates, writes, stats and watches, so it implements every capability: one class and
/// a list of interfaces.
public sealed class NativeFileSystem
    : IFileSystem, IEnumerableFileSystem, IWritableFileSystem, IStatFileSystem,
        IWatchableFileSystem
{
    private readonly string m_root;

    /// MapFolder: the top-level name read from another folder (empty when nothing is mapped), and
    /// that folder on disk.
    private string m_mappedName = string.Empty;
    private string m_mappedRoot = string.Empty;

    /// Lazy: most mounts are never watched, and a change source carries a file snapshot.
    private NativeChangeSource? m_changeSource;

    public NativeFileSystem(string root) => m_root = root ?? string.Empty;

    public string Root => m_root;

    /// Told, after the attempt, of each path a write through this mount touched: a file saved or
    /// deleted, a directory made or removed, both ends of a move. Whoever watches the folder for
    /// changes made elsewhere hears its own process's writes here, so they never come back to it
    /// as outside changes. Called on the thread that wrote.
    ///
    /// The Beef declared an owned delegate field and deleted it with the mount; a C# delegate is
    /// collected, so this is a plain property.
    public Action<string>? OnWritten { get; set; }

    /// Makes the top-level folder <paramref name="name"/> of this mount another folder on disk:
    /// a path whose first part is that name resolves under <paramref name="folder"/>, and listing
    /// the root shows the name in place of any folder of that name under it (a project's Code/
    /// beside its Sources/, read as one). One mapping; a second replaces the first.
    public void MapFolder(string name, string folder)
    {
        m_mappedName = name ?? string.Empty;
        m_mappedRoot = folder ?? string.Empty;
    }

    /// The file on disk that <paramref name="path"/> (relative to the mount) names.
    public string FullPath(string path)
    {
        if (SourcePath.AfterFolder(path, m_mappedName, out ReadOnlySpan<char> rest))
        {
            return rest.IsEmpty ? m_mappedRoot : Path.Join(m_mappedRoot, rest);
        }

        return Path.Join(m_root, path);
    }

    private string Resolve(string path) => FullPath(path);

    /// Whether a folder is the mount's root.
    private static bool IsTop(string folder) => folder.Length == 0 || folder == ".";

    // ---- IFileSystem ----

    public IStream? Open(string path, FileMode mode)
    {
        FileStream stream = new FileStream(Resolve(path), mode);
        if (!stream.IsValid)
        {
            stream.Dispose();
            return null;
        }

        return stream;
    }

    public bool Exists(string path)
    {
        string full = Resolve(path);
        return FileSystem.FileExists(full) || FileSystem.DirectoryExists(full);
    }

    // ---- IWatchableFileSystem ----

    public IChangeSource ChangeSource => m_changeSource ??= new NativeChangeSource(this);

    // ---- IStatFileSystem ----

    public bool Stat(string path, out FileStatInfo info)
    {
        info = default;

        if (!FileSystem.TryStat(Resolve(path), out long size, out long modified))
        {
            return false;
        }

        info.Size = size;
        info.ModifiedTicks = modified;
        return true;
    }

    // ---- IEnumerableFileSystem ----

    public Result Enumerate(string folder, List<DirEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(outEntries);

        string full = Resolve(folder);
        int before = outEntries.Count;

        if (!FileSystem.ListDirectory(full,
            (name, isDirectory) => outEntries.Add(new DirEntry(name.ToString(), isDirectory))))
        {
            return ErrorCode.NotFound;
        }

        if (m_mappedName.Length != 0 && IsTop(folder))
        {
            // The mapped folder stands in for any folder of its name under the root.
            for (int i = outEntries.Count - 1; i >= before; i--)
            {
                if (outEntries[i].Name == m_mappedName)
                {
                    outEntries.RemoveAt(i);
                }
            }

            if (FileSystem.DirectoryExists(m_mappedRoot))
            {
                outEntries.Add(new DirEntry(m_mappedName, true));
            }
        }

        return Result.Ok;
    }

    // ---- IWritableFileSystem ----

    public Result Save(string path, ReadOnlySpan<byte> data)
    {
        string full = Resolve(path);
        EnsureParentDirectories(full);

        // Whole or not at all: a crash or a full disk mid-save leaves the old file, never a
        // truncated one.
        Result written = FileSystem.WriteFileAtomic(full, data);
        Wrote(path); // the file is as it will stay
        return written;
    }

    public Result Delete(string path)
    {
        string full = Resolve(path);

        // Checked rather than inferred from the platform call: unlink reports success for a file
        // that was never there on some targets and failure on others, and a mount should answer
        // the same question the same way everywhere. A caller that wants this to be idempotent
        // asks Exists first.
        if (!FileSystem.FileExists(full))
        {
            return ErrorCode.NotFound;
        }

        bool deleted = FileSystem.DeleteFile(full);
        Wrote(path);
        return deleted ? Result.Ok : ErrorCode.Internal;
    }

    public Result Move(string from, string to)
    {
        string fullFrom = Resolve(from);
        string fullTo = Resolve(to);
        EnsureParentDirectories(fullTo);

        bool moved = FileSystem.MoveFile(fullFrom, fullTo);
        Wrote(from);
        Wrote(to);
        return moved ? Result.Ok : ErrorCode.NotFound;
    }

    public Result DeleteDirectory(string path)
    {
        bool removed = FileSystem.RemoveDirectory(Resolve(path));
        Wrote(path);
        return removed ? Result.Ok : ErrorCode.NotFound;
    }

    public Result CreateDirectory(string path)
    {
        string full = Resolve(path);
        EnsureParentDirectories(full);

        bool made = FileSystem.CreateDirectory(full);
        Wrote(path);
        return made ? Result.Ok : ErrorCode.Unknown;
    }

    private void Wrote(string path) => OnWritten?.Invoke(path);

    /// Creates every ancestor directory of a full path. The last component is the file itself and
    /// is left to the caller, which is why this walks separators rather than taking the parent:
    /// an intermediate directory may be missing too.
    private static void EnsureParentDirectories(string full)
    {
        for (int i = 1; i < full.Length; i++)
        {
            if (Path.IsSeparator(full[i]))
            {
                _ = FileSystem.CreateDirectory(full[..i]);
            }
        }
    }
}
