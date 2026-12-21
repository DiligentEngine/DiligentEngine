using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Engine.Project;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// A folder or a file under one of the project's code folders.
public sealed class CodeEntry
{
    public string Name = string.Empty;

    /// Within the project, with forward slashes: Code/Lantern/Plugin.xml.
    public string Path = string.Empty;

    public bool IsFolder;

    /// Null for a code folder itself.
    public CodeEntry? Parent;

    /// Folders first, then files, each by name.
    public List<CodeEntry> Children { get; } = [];
}

/// The project's code folders as they are on disk, a tree each: Code/, the game's code, and
/// Plugins/, the project's local plugins, when it is there. What the code watch skips is not
/// listed (a build's bin/ and obj/, any name starting with a dot), so the tree and the watch agree.
///
/// Load walks the folders and is a worker's job; after it, the tree is the main thread's, kept in
/// step by Apply with the files a sweep of the watch found changed, rather than walked again. The
/// watch sees files, so a folder shows once a file is in it, and goes when it is gone from disk.
public sealed class CodeTree
{
    /// The folders, in the order they are shown.
    public static readonly string[] Folders = [ProjectLayout.CodeDir, ProjectLayout.PluginsDir];

    private readonly string m_projectDirectory;
    private readonly CodeEntry?[] m_roots = new CodeEntry?[Folders.Length];

    public CodeTree(string projectDirectory)
    {
        ArgumentNullException.ThrowIfNull(projectDirectory);
        m_projectDirectory = projectDirectory;
    }

    /// Counts the changes: a view rebuilds when it moves.
    public int Version { get; private set; }

    /// The folder's tree (one of Folders); null when the project has no such folder.
    public CodeEntry? Root(string folder)
    {
        int index = Array.IndexOf(Folders, folder);
        return (index < 0) ? null : m_roots[index];
    }

    /// Walks the folders. A worker's call, before the tree is handed to the main thread.
    public void Load()
    {
        for (int i = 0; i < Folders.Length; i++)
        {
            string folder = Folders[i];
            m_roots[i] = null;
            if (FileSystem.DirectoryExists(Full(folder)))
            {
                CodeEntry root = new CodeEntry { Name = folder, Path = folder, IsFolder = true };
                Walk(root);
                m_roots[i] = root;
            }
        }

        Version++;
    }

    /// The entry at `path` (within the project); null when the tree has none.
    public CodeEntry? Find(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string[] segments = Segments(path);
        if (segments.Length == 0)
        {
            return null;
        }

        CodeEntry? entry = Root(segments[0]);
        for (int i = 1; (i < segments.Length) && (entry != null); i++)
        {
            entry = Child(entry, segments[i]);
        }

        return entry;
    }

    /// The files a sweep found added, changed or removed (paths within the project): each one there
    /// now is listed, with the folders it is in, and each one gone is taken out, with any folder
    /// around it that is gone from disk too. True when the tree changed.
    public bool Apply(IReadOnlyList<string> changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        bool any = false;
        foreach (string path in changed)
        {
            any |= ApplyOne(path);
        }

        if (any)
        {
            Version++;
        }

        return any;
    }

    /// Whether a name under a code folder is listed: not a build's output folder, nothing hidden.
    public static bool IsListed(string name, bool isFolder)
    {
        ArgumentNullException.ThrowIfNull(name);
        return isFolder ? !CodeWatch.IsSkipped(name) : !name.StartsWith('.');
    }

    private bool ApplyOne(string path)
    {
        string[] segments = Segments(path);
        int index = (segments.Length < 2) ? -1 : Array.IndexOf(Folders, segments[0]);
        if (index < 0)
        {
            return false;
        }

        for (int i = 1; i < segments.Length; i++)
        {
            if (!IsListed(segments[i], i < (segments.Length - 1)))
            {
                return false;
            }
        }

        string relative = string.Join('/', segments);
        if (FileSystem.FileExists(Full(relative)))
        {
            return Add(index, segments);
        }

        return Remove(index, segments);
    }

    private bool Add(int index, string[] segments)
    {
        bool added = false;
        CodeEntry? entry = m_roots[index];
        if (entry == null)
        {
            entry = new CodeEntry { Name = segments[0], Path = segments[0], IsFolder = true };
            m_roots[index] = entry;
            added = true;
        }

        for (int i = 1; i < segments.Length; i++)
        {
            bool isFolder = i < (segments.Length - 1);
            CodeEntry? child = Child(entry, segments[i]);
            if (child == null)
            {
                child = new CodeEntry
                {
                    Name = segments[i],
                    Path = entry.Path + "/" + segments[i],
                    IsFolder = isFolder,
                    Parent = entry,
                };
                Insert(entry, child);
                added = true;
            }

            entry = child;
        }

        return added;
    }

    private bool Remove(int index, string[] segments)
    {
        CodeEntry? entry = m_roots[index];
        for (int i = 1; (i < segments.Length) && (entry != null); i++)
        {
            entry = Child(entry, segments[i]);
        }

        if ((entry == null) || entry.IsFolder)
        {
            return false;
        }

        // The file, then each folder around it that went with it.
        while (entry.Parent != null)
        {
            CodeEntry parent = entry.Parent;
            _ = parent.Children.Remove(entry);
            entry.Parent = null;
            if (FileSystem.DirectoryExists(Full(parent.Path)))
            {
                return true;
            }

            entry = parent;
        }

        m_roots[index] = null;
        return true;
    }

    private void Walk(CodeEntry folder)
    {
        List<(string Name, bool IsFolder)> found = [];
        _ = FileSystem.ListDirectory(Full(folder.Path),
            (name, isDirectory) => found.Add((new string(name), isDirectory)));
        foreach ((string name, bool isFolder) in found)
        {
            if (!IsListed(name, isFolder))
            {
                continue;
            }

            CodeEntry child = new CodeEntry
            {
                Name = name,
                Path = folder.Path + "/" + name,
                IsFolder = isFolder,
                Parent = folder,
            };
            folder.Children.Add(child);
            if (isFolder)
            {
                Walk(child);
            }
        }

        folder.Children.Sort(Compare);
    }

    private string Full(string relative) => CorePath.Join(m_projectDirectory, relative);

    private static CodeEntry? Child(CodeEntry folder, string name) =>
        folder.Children.Find(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Insert(CodeEntry folder, CodeEntry child)
    {
        int at = 0;
        while ((at < folder.Children.Count) && (Compare(folder.Children[at], child) < 0))
        {
            at++;
        }

        folder.Children.Insert(at, child);
    }

    /// Folders before files, then by name as a reader sorts them, case only breaking a tie.
    private static int Compare(CodeEntry a, CodeEntry b)
    {
        if (a.IsFolder != b.IsFolder)
        {
            return a.IsFolder ? -1 : 1;
        }

        int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return (byName != 0) ? byName : string.CompareOrdinal(a.Name, b.Name);
    }

    private static string[] Segments(string path) =>
        path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
}
