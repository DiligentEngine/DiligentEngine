using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

namespace Diligent.VFS;

/// One mount made of a base and named layers over it, read as one tree. A plugin package's Data/
/// is laid over the engine's data root this way, so a file the package holds is read at the same
/// path it had under the data root, and no caller knows where it is.
///
/// Nothing shadows anything: a layer that holds a file the base or another layer already holds is
/// refused when it is added, naming both, so which one answers never depends on order. A write
/// goes to the place that holds the path, and a new file to the base. The change source watches
/// the base and every layer, those added after a Track included.
public sealed class LayeredFileSystem : IFileSystem, IEnumerableFileSystem, IWritableFileSystem,
    IStatFileSystem, IWatchableFileSystem
{
    private sealed class Layer
    {
        public Layer(string name, IFileSystem fileSystem)
        {
            Name = name;
            FileSystem = fileSystem;
        }

        public string Name { get; }

        public IFileSystem FileSystem { get; }
    }

    private readonly IFileSystem m_base;
    private readonly string m_baseName;
    private readonly List<Layer> m_layers = [];

    /// Lazy: most mounts are never watched.
    private LayeredChangeSource? m_changeSource;

    /// `baseName` is how a refusal names the base ("the data root").
    public LayeredFileSystem(IFileSystem @base, string baseName)
    {
        ArgumentNullException.ThrowIfNull(@base);
        m_base = @base;
        m_baseName = baseName ?? string.Empty;
    }

    public IFileSystem Base => m_base;

    public int LayerCount => m_layers.Count;

    public string LayerName(int index) => m_layers[index].Name;

    public bool HasLayer(string name) => FindLayer(name) != null;

    /// Lays `layer` over the mount under `name`. Refused (AlreadyExists) when a file it holds is
    /// also held by the base or another layer; and (InvalidArgument) when a layer of that name is
    /// already laid or the layer cannot be listed.
    public Result AddLayer(string name, IFileSystem layer) => AddLayer(name, layer, out _);

    /// AddLayer, with `outRefusal` saying which path and where when it is refused (empty when
    /// laid).
    public Result AddLayer(string name, IFileSystem layer, out string outRefusal)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(layer);

        outRefusal = string.Empty;
        IEnumerableFileSystem? enumerable = layer as IEnumerableFileSystem;
        if ((enumerable == null) || (FindLayer(name) != null))
        {
            string why = (enumerable == null)
                ? "it cannot be listed"
                : "a layer of that name is there";
            outRefusal = $"'{name}' cannot be laid over {m_baseName}: {why}";
            return ErrorCode.InvalidArgument;
        }

        string clash = CheckClashes(name, enumerable, string.Empty);
        if (clash.Length != 0)
        {
            outRefusal = clash;
            return ErrorCode.AlreadyExists;
        }

        m_layers.Add(new Layer(name, layer));
        m_changeSource?.LayerAdded(layer);
        return Result.Ok;
    }

    /// Takes the layer `name` away; its files are no longer in the mount. False when none is laid.
    public bool RemoveLayer(string name)
    {
        for (int i = 0; i < m_layers.Count; i++)
        {
            if (m_layers[i].Name == name)
            {
                m_layers.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// Calls `visit` with the base, then each layer in the order they were laid.
    public void ForEachMount(Action<IFileSystem> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        visit(m_base);
        foreach (Layer layer in m_layers)
        {
            visit(layer.FileSystem);
        }
    }

    // ---- IFileSystem ----

    public IStream? Open(string path, FileMode mode) => (Holder(path) ?? m_base).Open(path, mode);

    public bool Exists(string path) => Holder(path) != null;

    // ---- IEnumerableFileSystem: the folder's entries in every mount, a folder named once ----

    public Result Enumerate(string folder, List<DirEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(outEntries);

        bool found = false;
        int first = outEntries.Count;
        List<DirEntry> entries = [];
        ForEachMount(fs =>
        {
            if (fs is not IEnumerableFileSystem enumerable)
            {
                return;
            }

            entries.Clear();
            if (enumerable.Enumerate(folder, entries).IsError)
            {
                return;
            }

            found = true;
            foreach (DirEntry entry in entries)
            {
                bool known = false;
                for (int i = first; (i < outEntries.Count) && !known; i++)
                {
                    known = outEntries[i].Name == entry.Name;
                }

                if (!known)
                {
                    outEntries.Add(new DirEntry(entry.Name, entry.IsDirectory));
                }
            }
        });
        return found ? Result.Ok : ErrorCode.NotFound;
    }

    // ---- IStatFileSystem ----

    public bool Stat(string path, out FileStatInfo info)
    {
        info = default;
        return (Holder(path) is IStatFileSystem stat) && stat.Stat(path, out info);
    }

    // ---- IWritableFileSystem: to the mount that holds the path, a new one to the base ----

    public Result Save(string path, ReadOnlySpan<byte> data)
    {
        IWritableFileSystem? writable = WritableFor(path);
        return (writable != null) ? writable.Save(path, data) : ErrorCode.NotSupported;
    }

    public Result Delete(string path)
    {
        IWritableFileSystem? writable = WritableFor(path);
        return (writable != null) ? writable.Delete(path) : ErrorCode.NotSupported;
    }

    public Result CreateDirectory(string path)
    {
        IWritableFileSystem? writable = WritableFor(path);
        return (writable != null) ? writable.CreateDirectory(path) : ErrorCode.NotSupported;
    }

    /// Within one mount: the one that holds `from`.
    public Result Move(string from, string to)
    {
        IWritableFileSystem? writable = WritableFor(from);
        return (writable != null) ? writable.Move(from, to) : ErrorCode.NotSupported;
    }

    public Result DeleteDirectory(string path)
    {
        IWritableFileSystem? writable = WritableFor(path);
        return (writable != null) ? writable.DeleteDirectory(path) : ErrorCode.NotSupported;
    }

    // ---- IWatchableFileSystem ----

    public IChangeSource ChangeSource => m_changeSource ??= new LayeredChangeSource(this);

    private Layer? FindLayer(string name)
    {
        foreach (Layer layer in m_layers)
        {
            if (layer.Name == name)
            {
                return layer;
            }
        }

        return null;
    }

    /// The mount that holds `path`: the base, else the layer that has it; null when none does.
    private IFileSystem? Holder(string path)
    {
        if (m_base.Exists(path))
        {
            return m_base;
        }

        foreach (Layer layer in m_layers)
        {
            if (layer.FileSystem.Exists(path))
            {
                return layer.FileSystem;
            }
        }

        return null;
    }

    private IWritableFileSystem? WritableFor(string path) =>
        (Holder(path) ?? m_base) as IWritableFileSystem;

    /// Walks the layer under `folder`; the first file the base or a laid layer also holds is
    /// described in what comes back (empty when none is).
    private string CheckClashes(string name, IEnumerableFileSystem enumerable, string folder)
    {
        List<DirEntry> entries = [];
        if (enumerable.Enumerate(folder, entries).IsError)
        {
            return string.Empty;
        }

        foreach (DirEntry entry in entries)
        {
            string path = (folder.Length == 0) ? entry.Name : $"{folder}/{entry.Name}";
            if (entry.IsDirectory)
            {
                string inner = CheckClashes(name, enumerable, path);
                if (inner.Length != 0)
                {
                    return inner;
                }

                continue;
            }

            if (m_base.Exists(path))
            {
                return $"'{path}' is in both {name} and {m_baseName}";
            }

            foreach (Layer other in m_layers)
            {
                if (other.FileSystem.Exists(path))
                {
                    return $"'{path}' is in both {name} and {other.Name}";
                }
            }
        }

        return string.Empty;
    }
}

/// The change source of a LayeredFileSystem: each tracked folder is tracked in the base and in
/// every layer that can be watched, and a poll asks each of them.
public sealed class LayeredChangeSource : IChangeSource
{
    private readonly LayeredFileSystem m_owner;
    private readonly List<string> m_roots = [];

    public LayeredChangeSource(LayeredFileSystem owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        m_owner = owner;
    }

    private static IChangeSource? SourceOf(IFileSystem fs) =>
        (fs as IWatchableFileSystem)?.ChangeSource;

    /// A layer was added: it starts watching what is already tracked.
    public void LayerAdded(IFileSystem layer)
    {
        IChangeSource? source = SourceOf(layer);
        if (source == null)
        {
            return;
        }

        foreach (string root in m_roots)
        {
            source.Track(root);
        }
    }

    public void Track(string locator)
    {
        foreach (string root in m_roots)
        {
            if (root == locator)
            {
                return;
            }
        }

        m_roots.Add(locator);
        m_owner.ForEachMount(fs => SourceOf(fs)?.Track(locator));
    }

    public void Untrack(string locator)
    {
        _ = m_roots.Remove(locator);
        m_owner.ForEachMount(fs => SourceOf(fs)?.Untrack(locator));
    }

    public bool Poll(List<string> outChanged)
    {
        ArgumentNullException.ThrowIfNull(outChanged);

        bool any = false;
        m_owner.ForEachMount(fs =>
        {
            IChangeSource? source = SourceOf(fs);
            if (source != null)
            {
                any = source.Poll(outChanged) || any;
            }
        });
        return any;
    }
}
