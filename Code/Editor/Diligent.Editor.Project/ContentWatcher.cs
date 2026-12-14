using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.VFS;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// Watches a project's Content/ for records changed, added or deleted by something other than the
/// editor (a git pull, a text editor, another tool) and brings the source database in line.
///
/// A stat sweep: each Poll walks the folder and compares every file's size and modification time
/// with what it last took in. A path is acted on only once it has settled, the same on two looks in
/// a row, so a file still being written is never read half done; a path the database cannot read yet
/// (cut off, broken) is looked at again on later polls until it reads or changes. One poll's settled
/// paths go to one ContentDatabase.Refresh, so a record is reported once however many of its files
/// changed, and while other paths are still changing the settled ones wait for them (up to
/// MaxHoldPolls polls), so a pull spread over several polls is one refresh.
///
/// The editor's own writes are not outside changes: the project keeps the paths written through its
/// Content/ mount (EditorProject.RecordContentWrites), and each poll first takes those paths in as
/// they are now, reporting nothing. Every write the editor makes into Content/ goes through that
/// mount: the source database's (a record written, a data stream, a rename, a move, a delete, a
/// group's folder) and the code that writes beside it.
///
/// A sweep is O(files), so the caller throttles it (EditorCookService polls about once a second and
/// when the window regains focus) and holds it off while a background reader has the database,
/// since a refresh changes its index. The sweep only reads the mount, so it may run on another
/// thread (Sweep) and be taken in on the main thread after (Apply); everything else is main thread
/// only. A sweep that read a file before the editor wrote it shows the file as it was: Apply takes
/// the editor's writes in first, the stale look waits as pending, and the next look, matching what
/// was taken in, drops it.
///
/// THE END IS A DISPOSE, where the Beef's destructor stopped the project recording its own writes:
/// a finalizer would leave the project recording for as long as the collector pleased, and a
/// watcher is a thing the editor opens and closes deliberately.
public sealed class ContentWatcher : IDisposable
{
    /// How many polls settled paths wait for others still changing beside them before they go
    /// anyway: a file someone keeps writing must not hold the rest back for ever.
    public const int MaxHoldPolls = 5;

    private readonly EditorProject m_project;

    /// Every file under Content/ as it was last taken in, by mount relative path.
    private readonly Dictionary<string, Look> m_snapshot = [];

    private readonly Dictionary<string, Pending> m_pending = [];

    private readonly List<RemovedRecord> m_removed = [];

    private bool m_disposed;

    /// Takes in what Content/ holds now, reporting none of it, and has the project keep the
    /// editor's writes until it goes. The project is BORROWED and outlives it.
    public ContentWatcher(EditorProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        m_project = project;

        // Before the sweep: a worker's write landing during it is taken in at the first poll.
        m_project.RecordContentWrites(true);
        Sweep(Mount, string.Empty, m_snapshot);
    }

    /// Where each record the last Poll removed lived, valid until the next Poll.
    public IReadOnlyList<RemovedRecord> RemovedRecords => m_removed;

    /// Paths seen changing (or settled and waiting) that have not been acted on yet.
    public int PendingCount => m_pending.Count;

    /// The Content/ mount a sweep reads.
    public NativeFileSystem Mount => m_project.ContentMount;

    /// One look at Content/: a sweep now, then Apply.
    public bool Poll(ContentChanges outChanges)
    {
        Dictionary<string, Look> now = [];
        Sweep(Mount, string.Empty, now);
        return Apply(now, outChanges);
    }

    /// One look at Content/ from a sweep made before (on any thread), whose paths stay the
    /// caller's: what the editor wrote since is taken in without a word, then every path that
    /// changed and has settled goes to the source database in one refresh, its changes into
    /// `outChanges` (cleared first) and where each removed record lived into RemovedRecords. True
    /// when the refresh added, changed or removed a record. Main thread.
    public bool Apply(Dictionary<string, Look> now, ContentChanges outChanges)
    {
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(outChanges);
        outChanges.Clear();
        m_removed.Clear();
        TakeInWrites();

        foreach (KeyValuePair<string, Look> pair in now)
        {
            if (m_snapshot.TryGetValue(pair.Key, out Look known) && known.Same(pair.Value))
            {
                // Back to what was taken in.
                _ = m_pending.Remove(pair.Key);
            }
            else
            {
                Observe(pair.Key, pair.Value);
            }
        }

        foreach (KeyValuePair<string, Look> pair in m_snapshot)
        {
            if (!now.ContainsKey(pair.Key))
            {
                // Gone.
                Observe(pair.Key, default);
            }
        }

        // A file that came and went again between looks: nothing to tell.
        List<string> vanished = [];
        foreach (KeyValuePair<string, Pending> pair in m_pending)
        {
            if (!now.ContainsKey(pair.Key) && !m_snapshot.ContainsKey(pair.Key))
            {
                vanished.Add(pair.Key);
            }
        }

        foreach (string path in vanished)
        {
            _ = m_pending.Remove(path);
        }

        // The settled paths go together once nothing beside them is still changing, or once they
        // have waited long enough for it.
        List<string> settled = [];
        bool changing = false;
        int waited = 0;
        foreach (KeyValuePair<string, Pending> pair in m_pending)
        {
            if (!pair.Value.Settled)
            {
                changing = true;
                continue;
            }

            settled.Add(pair.Key);
            waited = Math.Max(waited, pair.Value.Waited);
        }

        if ((settled.Count == 0) || (changing && (waited < MaxHoldPolls)))
        {
            return false;
        }

        // Envelopes first: a data stream that changed with its envelope then names the record the
        // envelope's refresh left, not one it replaced.
        ContentDatabase database = m_project.SourceDb;
        string suffix = "." + database.Extension;
        settled.Sort((a, b) =>
        {
            bool left = a.EndsWith(suffix, StringComparison.Ordinal);
            bool right = b.EndsWith(suffix, StringComparison.Ordinal);
            return (left == right) ? 0 : (left ? -1 : 1);
        });

        // Where each record a changed envelope names lives, before the refresh can drop it.
        List<RemovedRecord> places = [];
        List<string> paths = [];
        foreach (string path in settled)
        {
            paths.Add(path);
            if (!path.EndsWith(suffix, StringComparison.Ordinal))
            {
                continue;
            }

            string recordPath = path[..^suffix.Length];
            Instance? instance = database.GetInstanceByPath(recordPath);
            if (instance != null)
            {
                places.Add(new RemovedRecord
                {
                    Id = instance.Id,
                    Former = instance,
                    Path = recordPath,
                    TypeName = instance.TypeName,
                });
            }
        }

        database.Refresh(paths, outChanges);
        for (int i = 0; i < places.Count;)
        {
            if (outChanges.Removed.Contains(places[i].Id))
            {
                m_removed.Add(places[i]);
                places.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        // Taken in, but for a path the database could not read: it stays settled and is tried again
        // at the next poll.
        foreach (string path in settled)
        {
            if (outChanges.Unreadable.Contains(path))
            {
                continue;
            }

            Look look = m_pending[path].Last;
            if (look.Exists)
            {
                m_snapshot[path] = look;
            }
            else
            {
                _ = m_snapshot.Remove(path);
            }

            _ = m_pending.Remove(path);
        }

        return (outChanges.Added.Count > 0) || (outChanges.Changed.Count > 0)
            || (outChanges.Removed.Count > 0);
    }

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_project.RecordContentWrites(false);
    }

    /// Every entry under the folder `path`.
    private static void RemoveUnder<T>(Dictionary<string, T> map, string path)
    {
        string prefix = path + "/";
        List<string> under = [];
        foreach (string key in map.Keys)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                under.Add(key);
            }
        }

        foreach (string key in under)
        {
            _ = map.Remove(key);
        }
    }

    /// A path that differs from what was taken in, looked at once more: settled when it looks as it
    /// did last time, waiting again when not.
    private void Observe(string path, Look look)
    {
        if (m_pending.TryGetValue(path, out Pending pending))
        {
            if (pending.Last.Same(look))
            {
                if (pending.Settled)
                {
                    pending.Waited++;
                }

                pending.Settled = true;
            }
            else
            {
                pending.Last = look;
                pending.Settled = false;
                pending.Waited = 0;
            }

            m_pending[path] = pending;
            return;
        }

        m_pending[path] = new Pending { Last = look };
    }

    /// The paths the editor wrote since the last poll, each taken in as it is now.
    private void TakeInWrites()
    {
        List<string> written = [];
        m_project.TakeContentWrites(written);
        foreach (string path in written)
        {
            TakeIn(path);
        }
    }

    /// A path the editor wrote: a file's look now, or for a directory (a group made, renamed or
    /// moved) the files under it now, and nothing for one gone; whatever was known of it before
    /// goes, a change seen waiting there with it.
    private void TakeIn(string path)
    {
        // The root: taking it in whole would swallow every outside change.
        if (path.Length == 0)
        {
            return;
        }

        _ = m_pending.Remove(path);
        if (LookAt(Mount, path, out Look look))
        {
            m_snapshot[path] = look;
            return;
        }

        // A file deleted had its own entry; anything else may have files under it.
        if (m_snapshot.Remove(path))
        {
            return;
        }

        RemoveUnder(m_snapshot, path);
        RemoveUnder(m_pending, path);
        if (Mount.Exists(path))
        {
            Sweep(Mount, path, m_snapshot);
        }
    }

    /// Every regular file under `folder` of `mount`, recursively, into `into` with its look. Read
    /// from the directory listing itself, which carries each file's size and time: a stat per file
    /// looks its name up in its folder's listing again. Reads the mount only: any thread, beside
    /// the main thread's writes through it.
    public static void Sweep(NativeFileSystem mount, string folder, Dictionary<string, Look> into)
    {
        ArgumentNullException.ThrowIfNull(mount);
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(into);
        string root = mount.Root;
        string full = (folder.Length == 0) ? root : IoPath.Join(root, folder);
        if (!System.IO.Directory.Exists(full))
        {
            return;
        }

        foreach (System.IO.FileSystemInfo entry
            in new System.IO.DirectoryInfo(full).EnumerateFileSystemInfos())
        {
            string child = (folder.Length == 0) ? entry.Name : $"{folder}/{entry.Name}";
            if (entry is System.IO.DirectoryInfo)
            {
                Sweep(mount, child, into);
                continue;
            }

            into[child] = new Look
            {
                Exists = true,
                Size = (entry as System.IO.FileInfo)?.Length ?? 0,
                ModifiedTicks = entry.LastWriteTimeUtc.Ticks,
            };
        }
    }

    /// False when `path` is not a regular file on the mount.
    private static bool LookAt(NativeFileSystem mount, string path, out Look look)
    {
        look = default;
        if (!mount.Stat(path, out FileStatInfo info))
        {
            return false;
        }

        look.Exists = true;
        look.Size = info.Size;
        look.ModifiedTicks = info.ModifiedTicks;
        return true;
    }

    /// Where a record a poll removed lived, for a page still editing it to write it back.
    public sealed class RemovedRecord
    {
        public Guid Id;

        /// The record the database dropped: a holder of it (the asset selection) compares it by
        /// identity and never reads it. The Beef FREED it here, and a holder compared a dangling
        /// pointer; the collector keeps it alive for as long as anyone holds it, which is the same
        /// comparison and none of the hazard.
        public Instance? Former;

        /// Its record path, "group/name", without the extension.
        public string Path = string.Empty;

        public string TypeName = string.Empty;
    }

    /// A file's size and modification time, as a sweep saw it.
    public struct Look
    {
        public bool Exists;

        public long Size;

        public long ModifiedTicks;

        public bool Same(Look other) => (Exists == other.Exists) && (Size == other.Size)
            && (ModifiedTicks == other.ModifiedTicks);
    }

    /// A path seen to differ from what was taken in, not acted on yet.
    private struct Pending
    {
        public Look Last;

        /// The same on the last two looks.
        public bool Settled;

        /// Polls it has waited, settled, for paths still changing beside it.
        public int Waited;
    }
}
