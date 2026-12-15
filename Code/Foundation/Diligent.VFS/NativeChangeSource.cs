using System;
using System.Collections.Generic;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS;

/// A stat-sweep change source over a filesystem that can enumerate and stat.
///
/// Track snapshots every regular file under a directory, recursively, and each Poll re-walks the
/// tracked trees and diffs size and modification time against the snapshot, emitting whatever was
/// added, changed or removed.
///
/// Deterministic and portable, with no inotify or ReadDirectoryChangesW plumbing behind it. A
/// sweep is O(files), so throttling the poll rate is the CALLER's job. A platform event backend
/// can replace the sweep behind the same Poll later.
public sealed class NativeChangeSource : IChangeSource
{
    private readonly IFileSystem m_fileSystem;
    private readonly List<string> m_roots = [];
    private readonly Dictionary<string, Entry> m_snapshot = [];
    private readonly Func<string, bool>? m_skipFolder;

    public NativeChangeSource(IFileSystem fileSystem) => m_fileSystem = fileSystem;

    /// <paramref name="skipFolder"/> names the folders the walk does not enter (their path within
    /// the file system): a build's output under a code folder changes on every build, and is not
    /// what the watch is for.
    public NativeChangeSource(IFileSystem fileSystem, Func<string, bool> skipFolder)
    {
        m_fileSystem = fileSystem;
        m_skipFolder = skipFolder;
    }

    public void Track(string locator)
    {
        foreach (string existing in m_roots)
        {
            if (existing == locator)
            {
                return;
            }
        }

        m_roots.Add(locator);

        // Baseline WITHOUT emitting: files that were already there are not changes.
        Sweep(locator, null);
    }

    public void Untrack(string locator)
    {
        for (int i = 0; i < m_roots.Count; i++)
        {
            if (m_roots[i] == locator)
            {
                m_roots.RemoveAt(i);
                break;
            }
        }

        RebuildSnapshot();
    }

    public bool Poll(List<string> outChanged)
    {
        ArgumentNullException.ThrowIfNull(outChanged);

        int before = outChanged.Count;

        // Beef mutated each value in place through a ref over the dictionary; a C# dictionary
        // hands out copies, so the keys are collected first and the values written back.
        foreach (string key in new List<string>(m_snapshot.Keys))
        {
            Entry entry = m_snapshot[key];
            entry.Seen = false;
            m_snapshot[key] = entry;
        }

        foreach (string root in m_roots)
        {
            Sweep(root, outChanged);
        }

        // Whatever the walk did not reach is gone.
        List<string> removed = [];
        foreach (KeyValuePair<string, Entry> pair in m_snapshot)
        {
            if (!pair.Value.Seen)
            {
                removed.Add(pair.Key);
            }
        }

        foreach (string path in removed)
        {
            outChanged.Add(path);
            _ = m_snapshot.Remove(path);
        }

        return outChanged.Count != before;
    }

    /// Walks a folder recursively, stats the regular files and diffs them against the snapshot. A
    /// null outChanged means baseline mode: record without emitting.
    private void Sweep(string folder, List<string>? outChanged)
    {
        if (m_fileSystem is not IEnumerableFileSystem enumerable
            || m_fileSystem is not IStatFileSystem stat)
        {
            return;
        }

        List<DirEntry> entries = [];
        if (enumerable.Enumerate(folder, entries).IsError)
        {
            return;
        }

        foreach (DirEntry entry in entries)
        {
            string child = folder.Length == 0 ? entry.Name : Path.Join(folder, entry.Name);

            if (entry.IsDirectory)
            {
                if ((m_skipFolder != null) && m_skipFolder(child))
                {
                    continue;
                }

                Sweep(child, outChanged);
                continue;
            }

            if (!stat.Stat(child, out FileStatInfo info))
            {
                continue;
            }

            if (m_snapshot.TryGetValue(child, out Entry existing))
            {
                bool changed = existing.Size != info.Size
                    || existing.ModifiedTicks != info.ModifiedTicks;

                m_snapshot[child] = new Entry
                {
                    Size = info.Size,
                    ModifiedTicks = info.ModifiedTicks,
                    Seen = true,
                };

                if (changed)
                {
                    outChanged?.Add(child);
                }
            }
            else
            {
                m_snapshot.Add(child, new Entry
                {
                    Size = info.Size,
                    ModifiedTicks = info.ModifiedTicks,
                    Seen = true,
                });

                // New since the baseline, which is a change unless we ARE the baseline.
                outChanged?.Add(child);
            }
        }
    }

    private void RebuildSnapshot()
    {
        m_snapshot.Clear();

        foreach (string root in m_roots)
        {
            Sweep(root, null);
        }
    }

    private struct Entry
    {
        public long Size;
        public long ModifiedTicks;

        /// Cleared before each sweep; an entry still unmarked afterwards is gone.
        public bool Seen;
    }
}
