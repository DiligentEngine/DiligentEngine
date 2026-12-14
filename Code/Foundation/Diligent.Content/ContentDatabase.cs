using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Content;

/// A hierarchical store of serializable objects, addressed by identity or by path.
///
/// A group is a directory, an instance is a file, and a data stream is a sidecar beside it.
/// Identity is decoupled from bytes: the database owns the guid to location mapping and the VFS
/// owns the bytes, so neither has to know how the other works.
///
/// The FORMAT is decided by the caller, through the serializer factory it is handed. The database
/// never names a backend, which is what lets the same store be binary in a shipped build and text
/// in an editor.
///
/// It holds every group and instance. The mount and the factory are borrowed and must outlive it.
public sealed class ContentDatabase : IContentDatabase
{
    /// The keys an envelope's header holds, first in the file: guid, typeName and source.
    public const uint HeaderKeyCount = 3;

    private readonly SerializerFactory m_factory;

    /// Reads the headers at the scan and on refresh; null, m_factory does. BORROWED.
    private readonly SerializerFactory? m_headerFactory;
    private readonly string m_extension;
    private readonly SerializableRegistry m_serializables;
    private readonly Group m_root;
    private readonly List<Group> m_allGroups = [];
    private readonly List<Instance> m_allInstances = [];
    private readonly Dictionary<Guid, Instance> m_byGuid = [];
    private readonly List<DuplicateId> m_duplicates = [];

    private ScanStats m_scanStats;

    /// Told the construction's scan count as it reads; null after it. BORROWED.
    private readonly Action<int>? m_onScanned;

    /// Whether a record held keeps its guid when another claims it; null, the first keeps it.
    /// BORROWED.
    private readonly Func<string, string, bool>? m_keepsIdentity;
    private ulong m_revision;

    /// Scans the mount on construction. The extension is given without a dot.
    ///
    /// The registry is INJECTED rather than reached for, defaulting to the global one. Two
    /// databases in one process can then carry different registrations: a tool inspecting content
    /// built by another build, or a test that wants a table holding exactly the types it declared.
    public ContentDatabase(IFileSystem mount, SerializerFactory factory, string fileExtension,
        SerializableRegistry? serializables = null)
        : this(mount, factory, fileExtension, new ContentScanOptions(), serializables)
    {
    }

    /// As above, reading the headers as `options` says.
    public ContentDatabase(IFileSystem mount, SerializerFactory factory, string fileExtension,
        ContentScanOptions options, SerializableRegistry? serializables = null)
    {
        ArgumentNullException.ThrowIfNull(mount);
        ArgumentNullException.ThrowIfNull(factory);

        Mount = mount;
        m_factory = factory;
        m_headerFactory = options.HeaderFactory;
        m_onScanned = options.OnScanned;
        m_keepsIdentity = options.KeepsIdentity;
        m_extension = fileExtension ?? string.Empty;
        m_serializables = serializables ?? GlobalSerializableRegistry.Current;
        m_root = RegisterGroup(null, string.Empty);

        Scan(m_root, string.Empty);

        // What it reported to may not outlive the construction.
        m_onScanned = null;
    }

    public IFileSystem Mount { get; }

    /// What this database resolves stored type names through.
    public SerializableRegistry Serializables => m_serializables;

    public string Extension => m_extension;

    public ScanStats LastScanStats => m_scanStats;

    public Group RootGroup => m_root;

    /// Whether `group` is a link: its folder is another folder on disk (a plugin's content,
    /// Plugins/&lt;id&gt;), which stays where it is.
    public bool IsLinked(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (Mount is IWritableFileSystem writable) && (group.Parent != null)
            && writable.IsLink(group.GetPath());
    }

    /// Whether `group` keeps its place: a link's group, or the one above links (Plugins), which no
    /// rename, move or delete through the database touches.
    public bool IsFixed(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (Mount is IWritableFileSystem writable) && (group.Parent != null)
            && writable.IsFixed(group.GetPath());
    }

    /// Whether nothing under `group` may change (a read-only link's content: an official plugin's
    /// in an editor distribution).
    public bool IsReadOnly(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return (Mount is not IWritableFileSystem writable) || writable.IsReadOnly(group.GetPath());
    }

    /// Every guid two records claim, each logged as it was found; tooling can name both.
    public IReadOnlyList<DuplicateId> DuplicateIds => m_duplicates;

    /// Counts the changes to the tree's shape: a group or an instance added, removed, renamed or
    /// moved. A view of the tree (the asset browser) builds again when it moves, however the
    /// change came (a page, an import, an agent's write). An instance's content being written does
    /// not move it.
    public ulong Revision => m_revision;

    /// The factory itself, for a caller that has to hand it on rather than use it: a cook passes
    /// it to every builder, since a faithful clone of a polymorphic graph goes out through a
    /// serializer and back.
    public SerializerFactory Serializers => m_factory;

    public Instance? GetInstance(Guid id) =>
        m_byGuid.TryGetValue(id, out Instance? instance) ? instance : null;

    /// Walks "group/sub/name". An empty segment is skipped, so a leading or doubled slash is
    /// tolerated rather than being a different path.
    public Instance? GetInstanceByPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        Group? group = m_root;
        int start = 0;

        for (int i = 0; i <= path.Length; i++)
        {
            bool atEnd = i == path.Length;
            if (!atEnd && path[i] != '/')
            {
                continue;
            }

            ReadOnlySpan<char> part = path.AsSpan(start, i - start);
            start = i + 1;

            if (part.IsEmpty)
            {
                continue;
            }

            if (atEnd)
            {
                return group!.GetInstance(part);
            }

            group = group!.GetGroup(part);
            if (group is null)
            {
                return null;
            }
        }

        return null;
    }

    public ISerializable? ReadObject(Guid id) => GetInstance(id)?.ReadObject();

    /// Makes a serializer for a stream.
    public SerializerContext CreateSerializer(IStream stream, SerializeMode mode) =>
        m_factory(stream, mode);

    // ---- tooling ----

    /// Reads an envelope's header from `stream`: the header factory's reader when there is one.
    private SerializerContext HeaderReader(IStream stream) =>
        (m_headerFactory ?? m_factory)(stream, SerializeMode.Read);

    /// Removes an instance: its envelope and every data-stream sidecar, then its place in the tree
    /// and the identity index.
    public Result DeleteInstance(Guid id)
    {
        Instance? instance = GetInstance(id);
        if (instance is null)
        {
            return ErrorCode.NotFound;
        }

        if (Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        if (writable.IsReadOnly(instance.EnvelopePath()))
        {
            return ErrorCode.ReadOnly; // nothing deleted, and the record stays
        }

        _ = writable.Delete(instance.EnvelopePath());
        DeleteSidecars(instance);

        instance.OwningGroup.RemoveInstance(instance);
        _ = m_byGuid.Remove(id);
        _ = m_allInstances.Remove(instance);
        return Result.Ok;
    }

    /// Renames an instance in place: same group, same identity, and the files move, because the
    /// NAME IS THE FILENAME and the envelope does not store it.
    ///
    /// References by identity are untouched by design: renaming an asset should not break anything
    /// pointing at it.
    public Result RenameInstance(Guid id, string newName)
    {
        Instance? instance = GetInstance(id);
        if (instance is null)
        {
            return ErrorCode.NotFound;
        }

        if (instance.Name == newName)
        {
            return Result.Ok;
        }

        // Taken in any case but its own ("rock" may become "Rock"): two names one file apart on a
        // case-insensitive file system.
        Group group = instance.OwningGroup;
        Instance? taken = group.GetInstanceIgnoringCase(newName);
        if (taken is not null && !ReferenceEquals(taken, instance))
        {
            return ErrorCode.AlreadyExists;
        }

        if (Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        if (writable.IsReadOnly(instance.EnvelopePath()))
        {
            return ErrorCode.ReadOnly; // asked first: nothing is renamed, on disk or here
        }

        // Every path is derived from the name, so the old ones have to be taken before it changes
        // and the new ones after.
        string oldName = instance.Name;
        string oldEnvelope = instance.EnvelopePath();
        List<string> oldSidecars = [];
        CollectSidecars(instance, oldSidecars);

        instance.SetName(newName);

        if (Mount.Exists(oldEnvelope))
        {
            Result moved = writable.Move(oldEnvelope, instance.EnvelopePath());
            if (moved.TryGetError(out ErrorCode error))
            {
                // The move failed, so the files still carry the old name and the node has to go
                // back to matching them.
                instance.SetName(oldName);
                return error;
            }
        }

        foreach (string oldPath in oldSidecars)
        {
            string suffix = SidecarSuffix(oldPath, oldEnvelope);
            _ = writable.Move(oldPath, instance.GetPath() + suffix);
        }

        group.ResortChildren();
        return Result.Ok;
    }

    /// Moves an instance to another group, keeping its name and identity: its envelope and every
    /// data-stream sidecar move to that group's folder, which is made when it has none yet. It is
    /// re-filed in the group's name order.
    ///
    /// References by identity are untouched, as with a rename. InvalidArgument when it is in that
    /// group already, AlreadyExists when the group has an instance of its name.
    public Result MoveInstance(Guid id, Group to)
    {
        ArgumentNullException.ThrowIfNull(to);

        Instance? instance = GetInstance(id);
        if (instance is null)
        {
            return ErrorCode.NotFound;
        }

        Group from = instance.OwningGroup;
        if (ReferenceEquals(from, to))
        {
            return ErrorCode.InvalidArgument;
        }

        if (to.GetInstanceIgnoringCase(instance.Name) is not null)
        {
            return ErrorCode.AlreadyExists;
        }

        if (Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        {
            string destination = to.GetPath();
            string arriving = (destination.Length != 0)
                ? $"{destination}/{instance.Name}"
                : instance.Name;
            if (writable.IsReadOnly(instance.EnvelopePath()) || writable.IsReadOnly(arriving))
            {
                return ErrorCode.ReadOnly; // out of or into a read-only place: nothing moves
            }
        }

        // Every path is derived from the group, so the old ones have to be taken before it changes
        // and the new ones after.
        string oldEnvelope = instance.EnvelopePath();
        List<string> oldSidecars = [];
        CollectSidecars(instance, oldSidecars);

        string toFolder = to.GetPath();
        if (toFolder.Length != 0 && !Mount.Exists(toFolder))
        {
            _ = writable.CreateDirectory(toFolder);
        }

        from.RemoveInstance(instance);
        instance.SetGroup(to);
        to.AddInstanceNode(instance);

        // The envelope may not exist yet: an instance created and never written.
        if (Mount.Exists(oldEnvelope))
        {
            Result moved = writable.Move(oldEnvelope, instance.EnvelopePath());
            if (moved.TryGetError(out ErrorCode error))
            {
                // The move failed, so the files are still in the old folder and the node has to go
                // back to matching them.
                to.RemoveInstance(instance);
                instance.SetGroup(from);
                from.AddInstanceNode(instance);
                return error;
            }
        }

        foreach (string oldPath in oldSidecars)
        {
            string suffix = SidecarSuffix(oldPath, oldEnvelope);
            _ = writable.Move(oldPath, instance.GetPath() + suffix);
        }

        return Result.Ok;
    }

    /// Renames a group, which is a directory move. Descendant paths are derived, so nothing
    /// beneath it needs fixing up.
    public Result RenameGroup(Group group, string newName)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (ReferenceEquals(group, m_root))
        {
            return ErrorCode.NotSupported;
        }

        if (group.Name == newName)
        {
            return Result.Ok;
        }

        Group parent = group.Parent!;
        Group? takenGroup = parent.GetGroupIgnoringCase(newName);
        if (takenGroup is not null && !ReferenceEquals(takenGroup, group))
        {
            return ErrorCode.AlreadyExists;
        }

        if (Mount is not IWritableFileSystem writable)
        {
            return ErrorCode.NotSupported;
        }

        string groupPath = group.GetPath();
        if (writable.IsFixed(groupPath))
        {
            return ErrorCode.NotSupported; // a link's group (a plugin's content) keeps its name
        }

        if (writable.IsReadOnly(groupPath))
        {
            return ErrorCode.ReadOnly;
        }

        string oldPath = group.GetPath();
        group.SetName(newName);
        string newPath = group.GetPath();

        if (Mount.Exists(oldPath))
        {
            _ = writable.Move(oldPath, newPath);
        }

        parent.ResortChildren();
        return Result.Ok;
    }

    /// Removes a group and everything under it, bottom up, then the directories themselves. A
    /// rescan must not resurrect a ghost.
    ///
    /// The group leaves the tree, so the caller's reference names a node nothing reaches any more.
    public Result DeleteGroup(Group group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (ReferenceEquals(group, m_root))
        {
            return ErrorCode.NotSupported;
        }

        // Nor a link's group (a plugin's content), nor one above it.
        string groupPath = group.GetPath();
        if (Mount is not IWritableFileSystem writable || writable.IsFixed(groupPath))
        {
            return ErrorCode.NotSupported;
        }

        if (writable.IsReadOnly(groupPath))
        {
            return ErrorCode.ReadOnly; // nothing under it is deleted
        }

        // A copy, because deleting mutates the lists being walked.
        foreach (Group child in new List<Group>(group.Groups))
        {
            _ = DeleteGroup(child);
        }

        foreach (Instance instance in new List<Instance>(group.Instances))
        {
            _ = DeleteInstance(instance.Id);
        }

        _ = writable.DeleteDirectory(group.GetPath());
        Touch();

        group.Parent?.RemoveGroup(group);
        _ = m_allGroups.Remove(group);
        return Result.Ok;
    }

    /// Copies an instance under a new name in the same group, with a fresh identity: the object
    /// round trips through its registered type so the copy is deep and re-keyed, and every sidecar
    /// is copied byte for byte.
    public Instance? CloneInstance(Guid id, string newName)
    {
        Instance? source = GetInstance(id);
        if (source is null)
        {
            return null;
        }

        Group group = source.OwningGroup;
        if (group.GetInstanceIgnoringCase(newName) is not null)
        {
            return null;
        }

        ISerializable? instance = source.ReadObject();
        if (instance is null)
        {
            return null;
        }

        Instance? copy = group.CreateInstance(newName, source.TypeName);
        if (copy is null || copy.WriteObject(instance).IsError)
        {
            return null;
        }

        CopySidecars(source, copy);
        return copy;
    }

    /// Fills an existing instance with another's object and sidecars, byte for byte. The two are
    /// expected to share an identity, which is how a cook carries a product that does not vary by
    /// platform into a per-target database without redoing the work.
    public Result CopyContentForward(Instance destination, ContentDatabase source, Guid sourceId)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(source);

        Instance? sourceInstance = source.GetInstance(sourceId);
        if (sourceInstance is null)
        {
            return ErrorCode.NotFound;
        }

        ISerializable? instance = sourceInstance.ReadObject();
        if (instance is null)
        {
            return ErrorCode.NotFound;
        }

        Result wrote = destination.WriteObject(instance);
        if (wrote.IsError)
        {
            return wrote;
        }

        CopySidecarsAcross(sourceInstance, source, destination);
        return Result.Ok;
    }

    // ---- refresh ----

    /// Brings the index in line with files that changed on disk after the scan, as a watcher
    /// reports them: mount relative paths of envelopes and of their data streams. Nothing on disk
    /// is touched.
    ///
    /// - An envelope that appeared is registered, the groups of its folder made as needed.
    /// - One that changed is read again. The same identity and type keep their record, its source
    ///   name refreshed, so code holding the record keeps a live one; another identity or type
    ///   replaces it.
    /// - One that went is dropped from the index; whoever was told of it by id finds nothing.
    /// - A data stream that changed reports its record changed; the index holds nothing of it.
    /// - An envelope present but unreadable (still being written, or broken) keeps its old record
    ///   and is reported, for a later refresh of the path to try again.
    public void Refresh(IReadOnlyList<string> paths, ContentChanges outChanges)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(outChanges);

        string suffix = "." + m_extension;

        foreach (string path in paths)
        {
            if (path.EndsWith(suffix, StringComparison.Ordinal))
            {
                RefreshEnvelope(path, path[..^suffix.Length], outChanges);
            }
            else
            {
                RefreshDataStream(path, outChanges);
            }
        }
    }

    /// The shape changed: what the groups' own edits call.
    internal void Touch() => m_revision++;

    internal Group RegisterGroup(Group? parent, string name)
    {
        Group group = new Group(this, parent, name);
        Touch();
        m_allGroups.Add(group);
        return group;
    }

    internal Instance RegisterInstance(Group group, Guid id, string name, string typeName)
    {
        Instance instance = new Instance(this, group, id, name, typeName);
        Touch();
        m_allInstances.Add(instance);
        group.AddInstanceNode(instance);

        // A duplicate identity means two envelopes claim the same guid; the first one scanned
        // keeps the index, since silently rebinding would make loads depend on directory order,
        // unless the database was told which keeps it (a project's own record over a plugin's,
        // whichever was read first).
        if (!m_byGuid.TryGetValue(id, out Instance? held))
        {
            m_byGuid[id] = instance;
        }
        else if (!ReferenceEquals(held, instance))
        {
            if (m_keepsIdentity == null || m_keepsIdentity(held.GetPath(), instance.GetPath()))
            {
                NoteDuplicate(id, held, instance);
            }
            else
            {
                NoteDuplicate(id, instance, held);
                m_byGuid[id] = instance;
            }
        }

        return instance;
    }

    /// The part of a sidecar's path after the instance name: ".stream.bin" and the like.
    private static string SidecarSuffix(string sidecarPath, string envelopePath)
    {
        // The envelope is "<path>.<ext>", so the instance path is everything before its last dot,
        // and the sidecar shares that prefix.
        int lastDot = envelopePath.LastIndexOf('.');
        int prefixLength = lastDot >= 0 ? lastDot : envelopePath.Length;
        return sidecarPath.Length <= prefixLength ? string.Empty : sidecarPath[prefixLength..];
    }

    private static void Note(List<Guid> list, Guid id)
    {
        if (!list.Contains(id))
        {
            list.Add(id);
        }
    }

    /// Records and logs two records claiming one guid (DuplicateIds): the one the index answers
    /// with and the other.
    private void NoteDuplicate(Guid id, Instance answering, Instance other)
    {
        DuplicateId duplicate = new DuplicateId
        {
            Id = id,
            Answering = answering.GetPath(),
            Other = other.GetPath(),
        };

        GlobalLogger.Log(LogLevel.Error,
            $"Content: '{duplicate.Answering}' and '{duplicate.Other}' have one guid: '{duplicate.Answering}' keeps it, and a reference to it never reaches '{duplicate.Other}' (give the other a guid of its own)");

        m_duplicates.Add(duplicate);
    }

    // ---- the scan ----

    private void Scan(Group group, string folder)
    {
        if (Mount is not IEnumerableFileSystem enumerable)
        {
            return;
        }

        List<DirEntry> entries = [];
        if (enumerable.Enumerate(folder, entries).IsError)
        {
            return;
        }

        string suffix = "." + m_extension;

        foreach (DirEntry entry in entries)
        {
            if (entry.IsDirectory)
            {
                Group child = group.AddChildGroup(entry.Name);
                Scan(child, Path.Join(folder, entry.Name));
            }
            else if (entry.Name.EndsWith(suffix, StringComparison.Ordinal))
            {
                ScanInstance(group, folder, entry.Name, suffix.Length);
            }
        }
    }

    /// Reads only the header of an envelope: identity, type, and the source file when the header
    /// names one. The object itself is left on disk until someone asks for it.
    private void ScanInstance(Group group, string folder, string fileName, int suffixLength)
    {
        string instanceName = fileName[..^suffixLength];

        IStream? stream = Mount.Open(Path.Join(folder, fileName), FileMode.Read);
        if (stream is null)
        {
            return;
        }

        try
        {
            m_scanStats.Envelopes++;

            long size = stream.Size();
            if (size > 0)
            {
                m_scanStats.BytesOpened += size;
            }

            m_onScanned?.Invoke(m_scanStats.Envelopes);

            SerializerContext context = HeaderReader(stream);

            if (!Instance.ReadHeader(context.Serializer, out Guid id, out string typeName))
            {
                return;
            }

            // An envelope written before its header named the source does not: its record learns
            // it on first asking (Instance.SourceName).
            bool named = Instance.ReadSource(context.Serializer, out string source);

            Instance instance = RegisterInstance(group, id, instanceName, typeName);
            if (named)
            {
                instance.SetSourceName(source);
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    private void RefreshEnvelope(string path, string recordPath, ContentChanges outChanges)
    {
        Instance? existing = GetInstanceByPath(recordPath);

        IStream? stream = Mount.Open(path, FileMode.Read);
        if (stream is null)
        {
            if (existing is not null)
            {
                Guid gone = existing.Id;
                ForgetInstance(existing);
                Note(outChanges.Removed, gone);
            }

            return;
        }

        Guid id = default;
        string typeName = string.Empty;
        string source = string.Empty;
        bool named = false;
        bool readable = false;

        try
        {
            SerializerContext context = HeaderReader(stream);
            if (Instance.ReadHeader(context.Serializer, out id, out typeName)
                && id != Guid.Empty)
            {
                readable = true;
                named = Instance.ReadSource(context.Serializer, out source);
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }

        if (!readable)
        {
            outChanges.Unreadable.Add(path);
            return;
        }

        if (existing is not null && existing.Id == id && existing.TypeName == typeName)
        {
            if (named)
            {
                existing.SetSourceName(source);
            }
            else
            {
                existing.ForgetSourceName();
            }

            Touch();
            Note(outChanges.Changed, id);
            return;
        }

        // A new record, or one whose identity or type changed under the same path.
        bool sameId = false;
        if (existing is not null)
        {
            Guid previous = existing.Id;
            sameId = previous == id;
            ForgetInstance(existing);
            if (!sameId)
            {
                Note(outChanges.Removed, previous);
            }
        }

        Group group = m_root;
        string name = recordPath;
        int slash = recordPath.LastIndexOf('/');
        if (slash >= 0)
        {
            foreach (string part in recordPath[..slash].Split('/'))
            {
                if (part.Length != 0)
                {
                    group = group.AddChildGroup(part);
                }
            }

            name = recordPath[(slash + 1)..];
        }

        Instance instance = RegisterInstance(group, id, name, typeName);
        if (named)
        {
            instance.SetSourceName(source);
        }

        Note(sameId ? outChanges.Changed : outChanges.Added, id);
    }

    /// A data stream's sidecar is "&lt;record path&gt;.&lt;stream&gt;.data" (text) or ".bin".
    private void RefreshDataStream(string path, ContentChanges outChanges)
    {
        string rest;
        if (path.EndsWith(Sidecars.TextSuffix, StringComparison.Ordinal))
        {
            rest = path[..^Sidecars.TextSuffix.Length];
        }
        else if (path.EndsWith(Sidecars.BinarySuffix, StringComparison.Ordinal))
        {
            rest = path[..^Sidecars.BinarySuffix.Length];
        }
        else
        {
            return;
        }

        int dot = rest.LastIndexOf('.');
        if (dot <= 0)
        {
            return;
        }

        Instance? instance = GetInstanceByPath(rest[..dot]);
        if (instance is not null && !outChanges.Added.Contains(instance.Id))
        {
            Note(outChanges.Changed, instance.Id);
        }
    }

    /// Drops a record from the index, without touching its files. Another record claiming the same
    /// identity (two envelopes with one guid) takes the index over.
    private void ForgetInstance(Instance instance)
    {
        Guid id = instance.Id;
        instance.OwningGroup.RemoveInstance(instance);
        _ = m_allInstances.Remove(instance);

        if (m_byGuid.TryGetValue(id, out Instance? indexed)
            && ReferenceEquals(indexed, instance))
        {
            _ = m_byGuid.Remove(id);
            foreach (Instance other in m_allInstances)
            {
                if (other.Id == id)
                {
                    m_byGuid[id] = other;
                    break;
                }
            }
        }
    }

    // ---- sidecars ----

    /// Every sidecar belonging to an instance, found by enumerating its folder rather than by
    /// guessing stream names: the envelope does not list them. The match is exact, so "Rock" never
    /// takes the files of a "Rock.2" beside it.
    private void CollectSidecars(Instance instance, List<string> outPaths)
    {
        if (Mount is not IEnumerableFileSystem enumerable)
        {
            return;
        }

        string folder = instance.OwningGroup.GetPath();

        List<DirEntry> entries = [];
        if (enumerable.Enumerate(folder, entries).IsError)
        {
            return;
        }

        foreach (DirEntry entry in entries)
        {
            if (entry.IsDirectory
                || !Sidecars.MatchSidecar(instance.Name, entry.Name, out _, out _))
            {
                continue;
            }

            outPaths.Add(Path.Join(folder, entry.Name));
        }
    }

    private void DeleteSidecars(Instance instance)
    {
        if (Mount is not IWritableFileSystem writable)
        {
            return;
        }

        List<string> paths = [];
        CollectSidecars(instance, paths);

        foreach (string path in paths)
        {
            _ = writable.Delete(path);
        }
    }

    private void CopySidecars(Instance source, Instance destination) =>
        CopySidecarsAcross(source, this, destination);

    private void CopySidecarsAcross(Instance source, ContentDatabase sourceDatabase,
        Instance destination)
    {
        if (Mount is not IWritableFileSystem writable)
        {
            return;
        }

        List<string> paths = [];
        sourceDatabase.CollectSidecars(source, paths);

        string sourceEnvelope = source.EnvelopePath();

        foreach (string path in paths)
        {
            IStream? stream = sourceDatabase.Mount.Open(path, FileMode.Read);
            if (stream is null)
            {
                continue;
            }

            try
            {
                int size = (int)stream.Size();
                byte[] bytes = size > 0 ? new byte[size] : [];
                if (size > 0 && stream.Read(bytes) != size)
                {
                    continue;
                }

                string suffix = SidecarSuffix(path, sourceEnvelope);
                _ = writable.Save(destination.GetPath() + suffix, bytes);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }
    }

    /// Two envelopes claiming one identity (a copied file, a bad merge, a project's record and a
    /// plugin's): the guid, the record the index answers with and the other.
    public sealed class DuplicateId
    {
        public Guid Id { get; init; }

        /// The path the index answers the guid with.
        public string Answering { get; init; } = string.Empty;

        /// The path that claims it too, which no reference reaches.
        public string Other { get; init; } = string.Empty;
    }
}
