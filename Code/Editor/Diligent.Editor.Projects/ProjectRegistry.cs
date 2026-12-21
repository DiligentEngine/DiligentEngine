using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.VFS;

using IoPath = System.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Project;

/// The headless core of the project manager over the RecentProjects section: touch, remove, the
/// manifest probe, the engine version relation, and the manifest backup the upgrade prompt offers.
/// RecentProjects says how the manager shows the list.
public static class ProjectRegistry
{
    /// A project's path as the LIST keys on it: its separators made '/' and its components
    /// settled, so one spelling of a folder is one row.
    ///
    /// The Beef joined every path with its own PathJoin, which always wrote '/', so the list's
    /// raw string comparison was enough. This port joins some paths with System.IO.Path (the
    /// editor's project row does, where a path only goes to the file system), and on Windows
    /// that writes '\': New Project's target and the same folder named by a drop or a sample
    /// download then compared unequal and the project was listed TWICE
    /// (Editor.App.Tests found it).
    public static string RegistryKeyOf(string path) => Path.NormalizeLexically(path);

    /// Records `path` as the most recently opened project, opened now by the wall clock.
    public static void TouchRecentProject(SettingsStore store, string path, string name,
        string engineVersion) =>
        TouchRecentProject(store, path, name, engineVersion, WallClock.UnixTime);

    /// Records `path` as the most recently opened project, opened at `openedAt` (Unix seconds),
    /// inserting or moving to the front with its pin kept and a fresh display snapshot, capped at
    /// MaxEntries. Marks the section changed; the caller persists the store.
    public static void TouchRecentProject(SettingsStore store, string path, string name,
        string engineVersion, long openedAt)
    {
        ArgumentNullException.ThrowIfNull(store);
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();
        string key = RegistryKeyOf(path);
        bool favourite = false;
        for (int i = 0; i < registry.Entries.Count; i++)
        {
            if (RegistryKeyOf(registry.Entries[i].Path) == key)
            {
                favourite = registry.Entries[i].Favourite;
                registry.Entries.RemoveAt(i);
                break;
            }
        }

        registry.Entries.Insert(0, new RecentProjectEntry
        {
            // The path AS GIVEN: only the identity is by key, so a caller reads back the
            // spelling it passed.
            Path = path,
            Name = name,
            EngineVersion = engineVersion,
            LastOpened = openedAt,
            Favourite = favourite,
        });
        while (registry.Entries.Count > RecentProjectsSettings.MaxEntries)
        {
            registry.Entries.RemoveAt(registry.Entries.Count - 1);
        }

        store.MarkChanged<RecentProjectsSettings>();
    }

    /// Removes `path`, a dead or unwanted row. True when removed.
    public static bool RemoveRecentProject(SettingsStore store, string path)
    {
        ArgumentNullException.ThrowIfNull(store);
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();
        string key = RegistryKeyOf(path);
        for (int i = 0; i < registry.Entries.Count; i++)
        {
            if (RegistryKeyOf(registry.Entries[i].Path) == key)
            {
                registry.Entries.RemoveAt(i);
                store.MarkChanged<RecentProjectsSettings>();
                return true;
            }
        }

        return false;
    }

    /// Pins or unpins `path`; false when it is not in the list. Marks the section changed.
    public static bool SetRecentProjectFavourite(SettingsStore store, string path, bool favourite)
    {
        ArgumentNullException.ThrowIfNull(store);
        RecentProjectEntry? entry = store.Section<RecentProjectsSettings>().Find(path);
        if (entry == null)
        {
            return false;
        }

        entry.Favourite = favourite;
        store.MarkChanged<RecentProjectsSettings>();
        return true;
    }

    /// Points the entry at `from` at the folder the project is in now (Locate... on a missing
    /// project), keeping its place, pin and time. False when `from` is not listed, or `to` already
    /// is (that entry stays; the caller removes this one if the user wants).
    public static bool RelocateRecentProject(SettingsStore store, string from, string to)
    {
        ArgumentNullException.ThrowIfNull(store);
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();
        if (registry.Find(to) != null)
        {
            return false;
        }

        RecentProjectEntry? entry = registry.Find(from);
        if (entry == null)
        {
            return false;
        }

        entry.Path = to;
        store.MarkChanged<RecentProjectsSettings>();
        return true;
    }

    /// Reads a project's manifest WITHOUT opening the project: no databases, no scaffolding.
    /// NotFound when there is no manifest at `directory`.
    public static Result ProbeProject(string directory, ProjectSettings settings)
    {
        if (!FileSystem.DirectoryExists(directory))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        return ProjectManifest.Load(new NativeFileSystem(directory), settings);
    }

    /// "major.minor.patch", all three numeric, into `parts`; false (and noughts) for anything else.
    public static bool ParseEngineVersion(string? text, out uint[] parts)
    {
        parts = [0, 0, 0];
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        int part = 0;
        bool anyDigit = false;
        foreach (char c in text)
        {
            if (char.IsAsciiDigit(c))
            {
                parts[part] = (parts[part] * 10) + (uint)(c - '0');
                anyDigit = true;
            }
            else if ((c == '.') && (part < 2) && anyDigit)
            {
                part++;
                anyDigit = false;
            }
            else
            {
                parts = [0, 0, 0];
                return false;
            }
        }

        if ((part != 2) || !anyDigit)
        {
            parts = [0, 0, 0];
            return false;
        }

        return true;
    }

    /// "major.minor.patch", all three numeric, against this engine's constants.
    public static EngineVersionRelation CompareProjectEngineVersion(string projectVersion) =>
        CompareEngineVersions(projectVersion, EngineVersion.Version);

    /// A project stamped `projectVersion` against the engine `engineVersion` it would open in,
    /// both "major.minor.patch": Unstamped when the project's stamp does not read. An engine
    /// version that does not read is the caller's mistake (ArgumentException).
    public static EngineVersionRelation CompareEngineVersions(string projectVersion,
        string engineVersion)
    {
        if (!ParseEngineVersion(engineVersion, out uint[] engine))
        {
            throw new ArgumentException($"'{engineVersion}' is no engine version",
                nameof(engineVersion));
        }

        if (!ParseEngineVersion(projectVersion, out uint[] parts))
        {
            return EngineVersionRelation.Unstamped;
        }

        for (int i = 0; i < 3; i++)
        {
            if (parts[i] < engine[i])
            {
                return EngineVersionRelation.ProjectOlder;
            }

            if (parts[i] > engine[i])
            {
                return EngineVersionRelation.ProjectNewer;
            }
        }

        return EngineVersionRelation.Same;
    }

    /// Backs the manifest up before an engine upgrade rewrites it: Project.xml copied to
    /// "Project.xml.&lt;stampedVersion&gt;.bak" beside it, "unstamped" for a manifest predating the
    /// stamp, overwriting an older backup for the SAME version. Content assets are not copied: they
    /// migrate through their own versioned serializers, and whole tree safety is version control's
    /// job.
    public static Result BackupProjectManifest(string directory, out string backupPath)
    {
        backupPath = string.Empty;
        ProjectSettings probed = new ProjectSettings();
        Result found = ProbeProject(directory, probed);
        if (found.IsError)
        {
            return found;
        }

        string manifest = IoPath.Join(directory, ProjectLayout.ManifestFile);
        string stamp = (probed.EngineVersion.Length == 0) ? "unstamped" : probed.EngineVersion;
        backupPath = $"{manifest}.{stamp}.bak";
        List<byte> bytes = [];
        Result read = FileSystem.ReadFile(manifest, bytes);
        if (read.IsError)
        {
            return read;
        }

        return FileSystem.WriteFile(backupPath, bytes.ToArray());
    }
}

/// The manager's view of the recent list: its order, and its words for when and where.
public static class RecentProjects
{
    private static readonly string[] Months =
    [
        "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec",
    ];

    /// The entries the manager lists, in its order, into `outEntries` (BORROWED from `registry`,
    /// valid until it changes): those matching `query` (in the name or the folder, any case; empty
    /// matches all), pinned ones first, then by name or by recency (the list's own order).
    public static void Arrange(RecentProjectsSettings registry, string query, bool byName,
        List<RecentProjectEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(outEntries);
        outEntries.Clear();
        foreach (RecentProjectEntry entry in registry.Entries)
        {
            if ((query.Length == 0)
                || entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.Path.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                outEntries.Add(entry);
            }
        }

        // An insertion sort: stable, so the list's own order (recency) breaks every tie, which
        // List.Sort would not keep; the list is at most MaxEntries long.
        for (int i = 1; i < outEntries.Count; i++)
        {
            RecentProjectEntry entry = outEntries[i];
            int at = i;
            while ((at > 0) && Before(entry, outEntries[at - 1], byName))
            {
                outEntries[at] = outEntries[at - 1];
                at--;
            }

            outEntries[at] = entry;
        }
    }

    /// When a project was last opened, said for a person at `now`: "Just now", "5 minutes ago",
    /// "3 hours ago", "Yesterday", "4 days ago", "2 weeks ago", then the date ("19 Oct 2026").
    /// Nothing for an entry that never kept one (0). `offset` is the local time zone's
    /// (WallClock.GetLocalTimeOffset), so a date is the user's own.
    public static void DescribeLastOpened(long openedAt, long now, long offset, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (openedAt <= 0)
        {
            return;
        }

        long ago = (now > openedAt) ? (now - openedAt) : 0;
        if (ago < 60)
        {
            _ = text.Append("Just now");
            return;
        }

        if (ago < 3600)
        {
            Count(ago / 60, "minute", text);
            return;
        }

        // From here by calendar days, so "Yesterday" is the day before today, not 24 hours ago.
        long days = ((now + offset) / 86400) - ((openedAt + offset) / 86400);
        if (days == 0)
        {
            Count(ago / 3600, "hour", text);
        }
        else if (days == 1)
        {
            _ = text.Append("Yesterday");
        }
        else if (days < 14)
        {
            Count(days, "day", text);
        }
        else if (days < 35)
        {
            Count(days / 7, "week", text);
        }
        else
        {
            CivilTime date = WallClock.CivilTimeOf(openedAt + offset);
            _ = text.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} {2}", date.Day,
                Months[date.Month - 1], date.Year);
        }
    }

    /// The exact local time `openedAt` names, for a tooltip: "31 Oct 2026, 18:42". Nothing for 0.
    public static void DescribeTime(long openedAt, long offset, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (openedAt <= 0)
        {
            return;
        }

        CivilTime t = WallClock.CivilTimeOf(openedAt + offset);
        _ = text.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} {2}, {3:00}:{4:00}", t.Day,
            Months[t.Month - 1], t.Year, t.Hour, t.Minute);
    }

    /// A folder as the manager shows it: under `home`, the home written as "~"
    /// ("~/Games/Snowline"); anywhere else, or with no home, as it is. Only a whole folder name
    /// matches, so "/home/rob" does not shorten "/home/robert".
    public static void ShortenHomePath(string path, string home, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(text);
        string root = home;
        while ((root.Length > 1) && ((root[^1] == '/') || (root[^1] == '\\')))
        {
            root = root[..^1];
        }

        if ((root.Length == 0) || !path.StartsWith(root, StringComparison.Ordinal))
        {
            _ = text.Append(path);
            return;
        }

        if (path.Length == root.Length)
        {
            _ = text.Append('~');
            return;
        }

        char next = path[root.Length];
        if ((next != '/') && (next != '\\'))
        {
            _ = text.Append(path);
            return;
        }

        _ = text.Append('~');
        _ = text.Append(path.AsSpan(root.Length));
    }

    /// Pinned first, then by name when asked.
    private static bool Before(RecentProjectEntry a, RecentProjectEntry b, bool byName)
    {
        if (a.Favourite != b.Favourite)
        {
            return a.Favourite;
        }

        return byName && (CompareNames(a.Name, b.Name) < 0);
    }

    /// ASCII letters in any case, then the shorter first.
    private static int CompareNames(string a, string b)
    {
        for (int i = 0; (i < a.Length) && (i < b.Length); i++)
        {
            char x = char.ToLowerInvariant(a[i]);
            char y = char.ToLowerInvariant(b[i]);
            if (x != y)
            {
                return (x < y) ? -1 : 1;
            }
        }

        return a.Length.CompareTo(b.Length);
    }

    /// "1 minute ago", "3 hours ago".
    private static void Count(long n, string unit, StringBuilder text) =>
        text.AppendFormat(CultureInfo.InvariantCulture, "{0} {1}{2} ago", n, unit,
            (n == 1) ? string.Empty : "s");
}
