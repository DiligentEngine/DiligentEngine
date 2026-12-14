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
///
/// Links make a folder within the mount another folder on disk ("Code" a project's code folder,
/// "Plugins/dialogue" a plugin package's content): a path under a link resolves under its folder,
/// listing the link's parent shows it in place of any folder of its name there, and the folders
/// above it are listed though nothing is on disk for them. A read-only link refuses every write
/// through it (ErrorCode.ReadOnly), and a link's own folder, or one above it, cannot be moved,
/// deleted or made by hand.
public sealed class NativeFileSystem
    : IFileSystem, IEnumerableFileSystem, IWritableFileSystem, IStatFileSystem,
        IWatchableFileSystem
{
    private sealed class LinkedFolder
    {
        /// Within the mount.
        public string Path = string.Empty;

        /// On disk.
        public string Folder = string.Empty;

        public bool ReadOnly;
    }

    private readonly string m_root;
    private readonly List<LinkedFolder> m_links = [];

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

    /// Makes the folder <paramref name="path"/> within this mount (one part, "Code", or more,
    /// "Plugins/dialogue") the folder <paramref name="folder"/> on disk: a path under it resolves
    /// under that folder, and listing its parent shows it in place of any folder of its name there.
    /// A read-only link refuses every write through it. A second link at the same path replaces
    /// the first.
    public void Link(string path, string folder, bool readOnly = false)
    {
        _ = Unlink(path);
        m_links.Add(new LinkedFolder
        {
            Path = path ?? string.Empty,
            Folder = folder ?? string.Empty,
            ReadOnly = readOnly,
        });
    }

    /// Takes the link at <paramref name="path"/> away; what it showed is gone from the mount.
    /// False when none is there.
    public bool Unlink(string path)
    {
        for (int i = 0; i < m_links.Count; i++)
        {
            if (m_links[i].Path == path)
            {
                m_links.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// Takes every link away (what follows a changed set links it again).
    public void UnlinkAll() => m_links.Clear();

    /// Whether a write to <paramref name="path"/> is refused: it is under a read-only link.
    public bool IsReadOnly(string path)
    {
        LinkedFolder? link = LinkOf(path, out _);
        return link != null && link.ReadOnly;
    }

    /// Whether <paramref name="path"/> is a link's own folder or one on the way to a link
    /// ("Plugins" for "Plugins/dialogue"): the links', which no write through the mount moves or
    /// deletes.
    public bool IsFixed(string path) => IsLink(path) || AboveLink(path);

    /// Whether <paramref name="path"/> is a link's own folder.
    public bool IsLink(string path)
    {
        foreach (LinkedFolder link in m_links)
        {
            if (link.Path == path)
            {
                return true;
            }
        }

        return false;
    }

    /// The file on disk that <paramref name="path"/> (relative to the mount) names.
    public string FullPath(string path)
    {
        LinkedFolder? link = LinkOf(path, out ReadOnlySpan<char> rest);
        if (link != null)
        {
            return rest.IsEmpty ? link.Folder : Path.Join(link.Folder, rest);
        }

        return Path.Join(m_root, path);
    }

    private string Resolve(string path) => FullPath(path);

    /// Whether <paramref name="path"/> is <paramref name="folder"/> or under it (the root, "" or
    /// ".", holds everything); <paramref name="rest"/> is what follows it.
    private static bool Within(ReadOnlySpan<char> path, ReadOnlySpan<char> folder,
        out ReadOnlySpan<char> rest)
    {
        if (folder.IsEmpty || folder.SequenceEqual("."))
        {
            rest = path;
            return true;
        }

        return SourcePath.AfterFolder(path, folder, out rest);
    }

    /// The link <paramref name="path"/> is at or under (the deepest), <paramref name="rest"/> what
    /// follows it; null when none.
    private LinkedFolder? LinkOf(string path, out ReadOnlySpan<char> rest)
    {
        rest = default;
        LinkedFolder? found = null;
        foreach (LinkedFolder link in m_links)
        {
            if (SourcePath.AfterFolder(path, link.Path, out ReadOnlySpan<char> candidate)
                && (found == null || link.Path.Length > found.Path.Length))
            {
                found = link;
                rest = candidate;
            }
        }

        return found;
    }

    /// Whether <paramref name="path"/> is a folder on the way to a link ("Plugins" for
    /// "Plugins/dialogue"), which the mount shows whether or not it is on disk.
    private bool AboveLink(ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
        {
            return false;
        }

        foreach (LinkedFolder link in m_links)
        {
            if (SourcePath.AfterFolder(link.Path, path, out ReadOnlySpan<char> below)
                && !below.IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    /// Why a write to <paramref name="path"/> is refused, or Ok: under a read-only link
    /// (ReadOnly), or a link's own folder, one above it or something new in one above it, which
    /// are the links' and not the mount's (NotSupported).
    private Result RefuseWrite(string path)
    {
        // Nor is anything made beside the links in a folder above them ("Plugins/Other").
        if (IsLink(path) || AboveLink(path) || AboveLink(Path.Parent(path)))
        {
            return ErrorCode.NotSupported;
        }

        return IsReadOnly(path) ? ErrorCode.ReadOnly : Result.Ok;
    }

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
        if (AboveLink(path))
        {
            return true;
        }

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

        bool ok = FileSystem.ListDirectory(full,
            (name, isDirectory) => outEntries.Add(new DirEntry(name.ToString(), isDirectory)));

        // A link directly in the folder stands in for any folder of its name there; one deeper
        // shows the folder on its way, made or not.
        foreach (LinkedFolder link in m_links)
        {
            if (!Within(link.Path, folder, out ReadOnlySpan<char> below) || below.IsEmpty)
            {
                continue;
            }

            int slash = below.IndexOf('/');
            string name = (slash < 0) ? below.ToString() : below[..slash].ToString();
            bool direct = slash < 0;
            bool listed = false;
            for (int i = outEntries.Count - 1; i >= before; i--)
            {
                if (outEntries[i].Name != name)
                {
                    continue;
                }

                if (direct)
                {
                    outEntries.RemoveAt(i);
                }
                else
                {
                    listed |= outEntries[i].IsDirectory;
                }
            }

            if (!listed && (!direct || FileSystem.DirectoryExists(link.Folder)))
            {
                outEntries.Add(new DirEntry(name, true));
                ok = true;
            }
        }

        return ok ? Result.Ok : ErrorCode.NotFound;
    }

    // ---- IWritableFileSystem ----

    public Result Save(string path, ReadOnlySpan<byte> data)
    {
        Result refused = RefuseWrite(path);
        if (refused.IsError)
        {
            return refused;
        }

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
        Result refused = RefuseWrite(path);
        if (refused.IsError)
        {
            return refused;
        }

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
        Result refusedFrom = RefuseWrite(from);
        if (refusedFrom.IsError)
        {
            return refusedFrom;
        }

        Result refusedTo = RefuseWrite(to);
        if (refusedTo.IsError)
        {
            return refusedTo;
        }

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
        Result refused = RefuseWrite(path);
        if (refused.IsError)
        {
            return refused;
        }

        bool removed = FileSystem.RemoveDirectory(Resolve(path));
        Wrote(path);
        return removed ? Result.Ok : ErrorCode.NotFound;
    }

    public Result CreateDirectory(string path)
    {
        if (AboveLink(path) || IsLink(path))
        {
            return Result.Ok; // there already
        }

        Result refused = RefuseWrite(path);
        if (refused.IsError)
        {
            return refused;
        }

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
