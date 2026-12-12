using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Scenes.Resource;
using Diligent.VFS;

namespace Diligent.Editor.Project;

/// A project's export presets: the root of &lt;project&gt;/export_presets.xml.
[Serialized(3)]
public sealed partial class ExportPresetSet
{
    public List<ExportPreset> Presets = [];

    /// By name, case sensitive; null when absent.
    public ExportPreset? Find(string presetName)
    {
        foreach (ExportPreset preset in Presets)
        {
            if (preset.Name == presetName)
            {
                return preset;
            }
        }

        return null;
    }
}

/// export_presets.xml on the project root, and the built in default when a project has none.
public static class ExportPresetsFile
{
    public const string FileName = "export_presets.xml";

    /// The built in default: one preset targeting the host platform, sourcing the player from the
    /// driving tool's own build.
    public static void Defaults(ExportPresetSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        set.Presets.Clear();
        ExportPreset host = new ExportPreset
        {
            Platform = BuildLayout.HostPlatformName,
            OutputSubdir = BuildLayout.HostPlatformName,
        };
        host.Name = host.Platform + " Desktop";
        set.Presets.Add(host);
    }

    /// NotFound when absent; the caller falls back to Defaults.
    public static Result Load(IFileSystem root, ExportPresetSet set, string fileName = FileName) =>
        XmlDocumentFile.Load(root, (ISerializable)set, fileName);

    public static Result Save(IWritableFileSystem writable, ExportPresetSet presets,
        string fileName = FileName) =>
        XmlDocumentFile.Save(writable, (ISerializable)presets, fileName);
}

/// The project's explicit "Always Export" set, &lt;project&gt;/export_roots.xml, a committed sidecar:
/// instances flagged by guid, rename and move proof, and group subtrees by mount relative path.
/// Absent is the empty set, the common case; only a project with flagged assets carries the file.
[Serialized(1)]
public sealed partial class ExportRootsSet
{
    public List<Guid> Instances = [];

    public List<string> Groups = [];

    public bool IsEmpty => (Instances.Count == 0) && (Groups.Count == 0);

    public bool HasInstance(Guid id) => Instances.Contains(id);

    public bool HasGroup(string path) => Groups.Contains(path);

    /// Idempotent: returns `member`.
    public bool SetInstance(Guid id, bool member)
    {
        bool has = HasInstance(id);
        if (member && !has)
        {
            Instances.Add(id);
        }
        else if (!member && has)
        {
            _ = Instances.Remove(id);
        }

        return member;
    }

    public bool ToggleInstance(Guid id) => SetInstance(id, !HasInstance(id));

    public bool SetGroup(string path, bool member)
    {
        bool has = HasGroup(path);
        if (member && !has)
        {
            Groups.Add(path);
        }
        else if (!member && has)
        {
            _ = Groups.Remove(path);
        }

        return member;
    }

    public bool ToggleGroup(string path) => SetGroup(path, !HasGroup(path));
}

/// export_roots.xml on the project root, and the group walks the roots seed from.
public static class ExportRootsFile
{
    public const string FileName = "export_roots.xml";

    public static Result Load(IFileSystem root, ExportRootsSet roots, string fileName = FileName) =>
        XmlDocumentFile.Load(root, (ISerializable)roots, fileName);

    public static Result Save(IWritableFileSystem writable, ExportRootsSet roots,
        string fileName = FileName) =>
        XmlDocumentFile.Save(writable, (ISerializable)roots, fileName);

    /// A group by its slash joined path; the root for an empty path, null when a segment is
    /// missing.
    public static Group? FindGroupByPath(ContentDatabase database, string path)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(path);
        Group? group = database.RootGroup;
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0)
            {
                continue;
            }

            group = group?.GetGroup(part);
            if (group == null)
            {
                return null;
            }
        }

        return group;
    }

    /// Every instance under the group subtree, not its siblings.
    public static void CollectGroupInstances(ContentDatabase database, string groupPath,
        List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);
        Group? start = FindGroupByPath(database, groupPath);
        if (start == null)
        {
            return;
        }

        Stack<Group> pending = new Stack<Group>();
        pending.Push(start);
        while (pending.Count > 0)
        {
            Group group = pending.Pop();
            foreach (Instance instance in group.Instances)
            {
                outIds.Add(instance.Id);
            }

            foreach (Group child in group.Groups)
            {
                pending.Push(child);
            }
        }
    }
}

/// The per user project registry, a section of the user level settings store, deliberately OUTSIDE
/// any engine install or project directory: every editor version on the machine lists the same
/// projects, and a launcher can read the same file. Ordering IS recency, most recent first; each
/// entry also keeps when it was last opened (Unix seconds, which the manager shows as "2 hours
/// ago") and whether the user pinned it.
[Serialized(1)]
public sealed partial class RecentProjectsSettings
{
    public const int MaxEntries = 20;

    public List<RecentProjectEntry> Entries = [];

    /// The launcher shows the projects as a grid of their pictures, else as a list.
    [Appended]
    public bool GridView;

    /// The list's order: by name, else by when each was last opened.
    [Appended]
    public bool SortByName;

    /// The folder the last project was made or downloaded in, where the next one starts.
    [Appended]
    public string LastLocation = string.Empty;

    public RecentProjectEntry? Find(string path)
    {
        // By the key the list is written with, not the raw string: a path joined with
        // System.IO.Path spells its separators '\' on Windows where the engine's own join
        // writes '/', and one folder must be one row either way (see
        // ProjectRegistry.RegistryKeyOf).
        string key = ProjectRegistry.RegistryKeyOf(path);
        foreach (RecentProjectEntry entry in Entries)
        {
            if (ProjectRegistry.RegistryKeyOf(entry.Path) == key)
            {
                return entry;
            }
        }

        return null;
    }
}

/// One captured log line: full fidelity text, the category the message prefixed itself with, and a
/// monotonic sequence a consumer polls from.
public sealed class EditorLogEntry
{
    public LogLevel Level = LogLevel.Information;

    /// The "Prefix" of a "Prefix: message" line, the engine's convention for naming the subsystem
    /// that spoke; empty when the line had none.
    public string Category = string.Empty;

    public string Message = string.Empty;

    /// 1 based across the run, never reused.
    public ulong Sequence;

    /// When it was written, since the buffer was made (the editor's start).
    public TimeSpan Time;

    /// What the log call attached; recognizers add more when the line is read. Its offsets are in
    /// Message, after the category.
    public List<LogReference> References { get; } = [];

    public void CopyTo(EditorLogEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);
        other.Level = Level;
        other.Category = Category;
        other.Message = Message;
        other.Sequence = Sequence;
        other.Time = Time;
        other.References.Clear();
        foreach (LogReference reference in References)
        {
            other.References.Add(reference.Clone());
        }
    }
}

/// The content database type names of the two scene documents, as an instance carries them.
public static class McpDocumentNames
{
    public static readonly string SceneDocumentName = typeof(SceneDocument).FullName!;

    public static readonly string PrefabDocumentName = typeof(PrefabDocument).FullName!;
}
