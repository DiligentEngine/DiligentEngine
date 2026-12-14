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
/// since a refresh changes its index. The walk and the comparison only read, so they may run on
/// another thread: Sweep walks the mount, Compare sets what it found against what was taken in (a
/// Baseline the watcher shares read only, copying it before it changes it while a sweep holds it),
/// and Apply, on the main thread, looks only at the paths that differ. A sweep that read a file
/// before the editor wrote it compares it with what was taken in before the write, so it reports
/// nothing of it; Apply takes the editor's writes in first, as always.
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
    private Snapshot m_snapshot = new Snapshot();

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
        Sweep(Mount, string.Empty, m_snapshot.Files);
    }

    /// Where each record the last Poll removed lived, valid until the next Poll.
    public IReadOnlyList<RemovedRecord> RemovedRecords => m_removed;

    /// Paths seen changing (or settled and waiting) that have not been acted on yet.
    public int PendingCount => m_pending.Count;

    /// The Content/ mount a sweep reads.
    public NativeFileSystem Mount => m_project.ContentMount;

    /// What was taken in, for a sweep on another thread to Compare with (read only). BORROWED: a
    /// holder past this call takes a hold (Snapshot.Hold) and lets it go on the main thread.
    public Snapshot Baseline => m_snapshot;

    /// One look at Content/: a sweep now, compared with what was taken in, then Apply.
    public bool Poll(ContentChanges outChanges)
    {
        Found found = new Found();
        Sweep(Mount, string.Empty, found.Files);
        Compare(m_snapshot.Files, found);
        return Apply(found, outChanges);
    }

    /// Sets `found.Files` against `baseline`: its differing and missing paths. Any thread.
    public static void Compare(Dictionary<string, Look> baseline, Found found)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(found);
        found.Differing.Clear();
        found.Missing.Clear();
        foreach (KeyValuePair<string, Look> pair in found.Files)
        {
            if (!baseline.TryGetValue(pair.Key, out Look known) || !known.Same(pair.Value))
            {
                found.Differing.Add(pair.Key);
            }
        }

        foreach (string path in baseline.Keys)
        {
            if (!found.Files.ContainsKey(path))
            {
                found.Missing.Add(path);
            }
        }
    }

    /// One look at Content/ from a sweep made and compared before (on any thread): what the editor
    /// wrote since is taken in without a word, then every path that changed and has settled goes to
    /// the source database in one refresh, its changes into `outChanges` (cleared first) and where
    /// each removed record lived into RemovedRecords. True when the refresh added, changed or
    /// removed a record. Looks only at the paths that differ and the ones waiting. Main thread.
    public bool Apply(Found found, ContentChanges outChanges)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(outChanges);
        outChanges.Clear();
        m_removed.Clear();
        TakeInWrites();

        // Only what the sweep saw differ, set against what is taken in now (the editor's writes
        // since the sweep are in it).
        Dictionary<string, Look> snapshot = m_snapshot.Files;
        foreach (string path in found.Differing)
        {
            Look look = found.Files[path];
            if (snapshot.TryGetValue(path, out Look known) && known.Same(look))
            {
                // Back to what was taken in.
                _ = m_pending.Remove(path);
            }
            else
            {
                Observe(path, look);
            }
        }

        foreach (string path in found.Missing)
        {
            if (snapshot.ContainsKey(path))
            {
                // Gone.
                Observe(path, default);
            }
        }

        // Waiting paths the sweep saw as they were taken in: back to it. A file that came and went
        // again between looks: nothing to tell.
        List<string> vanished = [];
        foreach (KeyValuePair<string, Pending> pair in m_pending)
        {
            bool same = found.Files.TryGetValue(pair.Key, out Look look)
                ? snapshot.TryGetValue(pair.Key, out Look known) && known.Same(look)
                : !snapshot.ContainsKey(pair.Key);
            if (same)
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
                Writable()[path] = look;
            }
            else
            {
                _ = Writable().Remove(path);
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
            Writable()[path] = look;
            return;
        }

        // A file deleted had its own entry; anything else may have files under it.
        if (Writable().Remove(path))
        {
            return;
        }

        RemoveUnder(Writable(), path);
        RemoveUnder(m_pending, path);
        if (Mount.Exists(path))
        {
            Sweep(Mount, path, Writable());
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

    /// The snapshot to change: a copy first while a sweep holds it.
    private Dictionary<string, Look> Writable()
    {
        if (m_snapshot.IsHeld)
        {
            Snapshot copy = new Snapshot();
            foreach (KeyValuePair<string, Look> pair in m_snapshot.Files)
            {
                copy.Files[pair.Key] = pair.Value;
            }

            m_snapshot = copy;
        }

        return m_snapshot.Files;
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

    /// What Content/ held as last taken in. Shared with a sweep on another thread, which only reads
    /// it; the watcher changes a copy while a sweep holds it.
    ///
    /// THE BEEF REFERENCE COUNTED IT and the watcher copied when the count was above its own one.
    /// The collector keeps a snapshot alive for its last reader, so what is left of the count is the
    /// question the watcher asked of it: a hold, taken and let go on the main thread.
    public sealed class Snapshot
    {
        private int m_holds;

        public Dictionary<string, Look> Files { get; } = [];

        /// Whether a sweep holds it, so the watcher must not change it.
        public bool IsHeld => m_holds > 0;

        /// A sweep reads it from now until Release. Main thread.
        public void Hold() => m_holds++;

        /// The sweep that held it has ended. Main thread.
        public void Release() => m_holds--;
    }

    /// What a sweep found, and where that differs from the baseline it was compared with.
    public sealed class Found
    {
        /// Every regular file the sweep found, by its path under the mount.
        public Dictionary<string, Look> Files { get; } = [];

        /// In Files, with a look the baseline has not.
        public List<string> Differing { get; } = [];

        /// In the baseline, not in Files.
        public List<string> Missing { get; } = [];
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
