namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.VFS;

/// The DEVELOPMENT source provider: built in shaders as files in a FOLDER OF A MOUNT.
///
/// The naming convention is the whole interface: the shader NAME is the file stem and the
/// stage is the double extension, so "tonemap.ps.hlsl" serves the fragment stage of
/// "tonemap". Shared code lives in .hlsli beside them.
///
/// It doubles as the compiler's include resolver, so an #include is read back through the
/// same mount rather than off the native filesystem. That is what lets a pak backed mount
/// serve a corpus a directory would otherwise have to.
///
/// The manifest is scanned EAGERLY, because built ins have to be enumerable for tooling, but
/// the sources themselves are read lazily.
public sealed class FileShaderSourceProvider : IShaderSourceProvider, IShaderIncludeResolver
{
    /// PollChanges is called once per frame and the sweep is proportional to the file count,
    /// so only every Nth call actually sweeps. About a second at sixty frames per second:
    /// this is hot reload, not a race.
    public const uint PollEveryNCalls = 60;

    private const uint MaxFolderDepth = 8;

    private readonly List<Entry> m_entries = [];

    /// Mount relative, and "" means the mount root.
    private string m_folder = string.Empty;

    /// BORROWED: the application owns the data mount and outlives this.
    private IFileSystem? m_mount;

    /// Owned by the mount.
    private IChangeSource? m_changes;

    private uint m_callsSinceSweep;

    /// The folder the manifest was scanned from, mount relative.
    public string Folder => m_folder;

    public int ShaderFileCount => m_entries.Count;

    /// Whether the mount can report changes, which is what makes hot reload live. A native
    /// mount can; a pak cannot.
    public bool SupportsReload => m_changes != null;

    /// Scans a folder of a mount for the manifest.
    ///
    /// An error when the mount cannot enumerate or the folder is not there, which a caller
    /// falls back from loudly rather than silently serving nothing.
    public Result Initialize(IFileSystem fileSystem, string folder)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);

        m_mount = fileSystem;
        m_folder = folder;
        m_entries.Clear();
        m_changes = null;

        if (fileSystem is not IEnumerableFileSystem enumerable)
        {
            return ErrorCode.Unknown;
        }

        if ((folder.Length != 0) && !fileSystem.Exists(folder))
        {
            return ErrorCode.Unknown;
        }

        List<DirEntry> entries = [];
        if (!enumerable.Enumerate(folder, entries).IsOk)
        {
            return ErrorCode.Unknown;
        }

        foreach (DirEntry entry in entries)
        {
            // A flat root: subdirectories are not searched, matching the cook.
            if (entry.IsDirectory)
            {
                continue;
            }

            if (!ShaderPackCooker.ParseStageFile(entry.Name, out ShaderStage stage,
                out string stem))
            {
                // An .hlsli, or an unrelated file.
                continue;
            }

            m_entries.Add(new Entry
            {
                Name = stem,
                Stage = stage,
                FileName = Locate(entry.Name),
            });
        }

        // Hot reload only where the mount can watch.
        if (fileSystem is IWatchableFileSystem watchable)
        {
            m_changes = watchable.ChangeSource;

            // The WHOLE folder, recursively, so an .hlsli edit is seen too.
            m_changes.Track(folder);
        }

        return Result.Ok;
    }

    /// Every .hlsli in the folder and its subfolders ("surface/forward.hlsli"), as an include
    /// names it from the folder: LoadInclude serves each name back.
    public void CollectIncludeNames(List<string> outNames)
    {
        if (m_mount != null)
        {
            CollectIncludes(string.Empty, 0, outNames);
        }
    }

    /// The preprocessor asks with the path as WRITTEN, relative to the including file: a
    /// first level include arrives bare and is looked up in the folder, and a nested one
    /// already carries the folder prefix. Both are tried, folder first.
    public bool LoadInclude(ReadOnlySpan<char> path, StringBuilder outSource)
    {
        ArgumentNullException.ThrowIfNull(outSource);
        if ((m_mount == null) || path.IsEmpty)
        {
            return false;
        }

        string asked = new string(path);
        string inFolder = Locate(asked);
        if (m_mount.Exists(inFolder) && ReadWholeFile(inFolder, outSource))
        {
            return true;
        }

        return !string.Equals(inFolder, asked, StringComparison.Ordinal)
            && m_mount.Exists(asked) && ReadWholeFile(asked, outSource);
    }

    public bool FetchSource(string name, ShaderStage stage, StringBuilder outSource,
        StringBuilder outEntryPoint)
    {
        ArgumentNullException.ThrowIfNull(outEntryPoint);

        foreach (Entry entry in m_entries)
        {
            if ((entry.Stage == stage)
                && string.Equals(entry.Name, name, StringComparison.Ordinal))
            {
                // A file per stage.
                outEntryPoint.Append(ShaderCorpus.EntryPoint);
                return ReadWholeFile(entry.FileName, outSource);
            }
        }

        return false;
    }

    public void CollectShaderNames(List<string> outNames)
    {
        foreach (Entry entry in m_entries)
        {
            AppendUnique(outNames, entry.Name);
        }
    }

    public bool PollChanges(List<string> outChangedNames)
    {
        if ((m_changes == null) || !ThrottleElapsed())
        {
            return false;
        }

        List<string> changedFiles = [];
        if (!m_changes.Poll(changedFiles))
        {
            return false;
        }

        bool any = false;
        foreach (string file in changedFiles)
        {
            if (file.EndsWith(".hlsli", StringComparison.Ordinal))
            {
                // Which shaders include it is unknown, so EVERYTHING this provider serves
                // reloads. A full recompile is the correct answer in development, and the
                // alternative is tracking an include graph to save a second. The file is
                // named too, so the shader system rebuilds the registered shaders that
                // include.
                any = true;
                AppendUnique(outChangedNames, file);
                foreach (Entry entry in m_entries)
                {
                    AppendUnique(outChangedNames, entry.Name);
                }

                continue;
            }

            foreach (Entry entry in m_entries)
            {
                if (string.Equals(entry.FileName, file, StringComparison.Ordinal))
                {
                    any = true;
                    AppendUnique(outChangedNames, entry.Name);
                    break;
                }
            }
        }

        return any;
    }

    private static void AppendUnique(List<string> outNames, string name)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        foreach (string existing in outNames)
        {
            if (string.Equals(existing, name, StringComparison.Ordinal))
            {
                return;
            }
        }

        outNames.Add(name);
    }

    /// The .hlsli under relative (folder relative) and its subfolders, depth limited.
    private void CollectIncludes(string relative, uint depth, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        if (m_mount is not IEnumerableFileSystem enumerable)
        {
            return;
        }

        string folder = (relative.Length == 0) ? m_folder : Locate(relative);
        List<DirEntry> entries = [];
        if (!enumerable.Enumerate(folder, entries).IsOk)
        {
            return;
        }

        foreach (DirEntry entry in entries)
        {
            string path = (relative.Length == 0)
                ? entry.Name
                : relative + "/" + entry.Name;
            if (entry.IsDirectory)
            {
                if (depth < MaxFolderDepth)
                {
                    CollectIncludes(path, depth + 1, outNames);
                }
            }
            else if (entry.Name.EndsWith(".hlsli", StringComparison.Ordinal))
            {
                outNames.Add(path);
            }
        }
    }

    /// A folder relative name as a mount relative path.
    private string Locate(string name) =>
        (m_folder.Length == 0) ? name : Path.Join(m_folder, name);

    private bool ReadWholeFile(string fileName, StringBuilder outSource)
    {
        // CLEARED first: LoadInclude tries two candidates, and a partial read from the first
        // would otherwise be prefixed onto the second.
        outSource.Clear();

        // IStream is not IDisposable: only some backends' streams hold a resource, so a
        // caller closes with the cast the port's other consumers use, which is what the
        // Beef's `defer delete stream` did here.
        IStream? stream = m_mount!.Open(fileName, FileMode.Read);
        if (stream == null)
        {
            return false;
        }

        try
        {
            long size = stream.Size();
            if (size < 0)
            {
                return false;
            }

            if (size == 0)
            {
                return true;
            }

            byte[] bytes = new byte[size];
            if (stream.Read(bytes) != (int)size)
            {
                return false;
            }

            outSource.Append(Encoding.UTF8.GetString(bytes));
            return true;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    private bool ThrottleElapsed()
    {
        m_callsSinceSweep++;
        if (m_callsSinceSweep < PollEveryNCalls)
        {
            return false;
        }

        m_callsSinceSweep = 0;
        return true;
    }

    private sealed class Entry
    {
        /// The shader name, which is the file stem.
        public string Name { get; init; } = string.Empty;

        public ShaderStage Stage { get; init; }

        /// Mount relative, such as "tonemap.ps.hlsl".
        public string FileName { get; init; } = string.Empty;
    }
}
