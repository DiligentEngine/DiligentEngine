using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Project;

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

    /// `other`'s list and layout, its entries shared (the other store is let go after).
    public void CopyFrom(RecentProjectsSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Entries.Clear();
        Entries.AddRange(other.Entries);
        GridView = other.GridView;
        SortByName = other.SortByName;
        LastLocation = other.LastLocation;
    }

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

/// One known project. Path is the project DIRECTORY as the user opened it, the identity key,
/// compared verbatim; the name and engine version are the last seen manifest snapshot. When it was
/// last opened and its pin came later, so an older store reads them as their defaults.
[Serialized(1)]
public sealed partial class RecentProjectEntry
{
    public string Path = string.Empty;

    public string Name = string.Empty;

    public string EngineVersion = string.Empty;

    /// Unix seconds; 0 for an entry from before the editor kept it.
    [Appended]
    public long LastOpened;

    /// Pinned: listed before the rest, whatever the order.
    [Appended]
    public bool Favourite;
}
