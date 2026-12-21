using System;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;

using IoPath = System.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Project;

/// The project manager's headless decision layer between the manager UI and the registry and
/// manifest primitives: the UI renders what this decides, nothing here touches a view, so the open
/// gate and the prompt copy are testable. The future home of project templates.
///
/// THREE OF ITS METHODS ARE STATIC where the Beef's were instance members: DecideOpen, Create and
/// BackupManifest read no store, and CA1822 says so. They keep their place here rather than moving
/// to the registry, because what they are is the manager's decisions and the UI calls them through
/// the controller.
public sealed class ProjectManagerController
{
    private readonly SettingsStore m_store;

    /// The store is BORROWED.
    public ProjectManagerController(SettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        m_store = store;
    }

    public SettingsStore Store => m_store;

    /// The list's order, by name or by when each was last opened.
    public bool SortByName => m_store.Section<RecentProjectsSettings>().SortByName;

    /// Where the last project was made or downloaded: where New Project's location starts.
    public string LastLocation => m_store.Section<RecentProjectsSettings>().LastLocation;

    /// Lazily creates the section.
    public RecentProjectsSettings Entries => m_store.Section<RecentProjectsSettings>();

    /// Whether the launcher shows a grid of the projects' pictures (else a list); kept in the store
    /// with the recent projects (the caller saves it, as after Remove).
    public bool GridView => m_store.Section<RecentProjectsSettings>().GridView;

    /// Whether opening through `gate`, once the user agrees, stamps the project with this engine: an
    /// older engine's project is upgraded (backed up first or not, as asked); a newer engine's is
    /// opened as it is, keeping its stamp, so the newer engine still knows it as its own; one of
    /// this engine's needs nothing.
    public static bool RestampsOnOpen(ProjectOpenGate gate) =>
        gate == ProjectOpenGate.PromptOlderBackup;

    /// The folder a project named `name` gets: spaces become '-'; letters, digits, '-', '_', '.'
    /// and anything past ASCII (accented letters, other scripts) stay; other characters, those a
    /// file system refuses and those awkward in a path ("'", '!', '&amp;', '#'), go. Runs of '-'
    /// become one, '-' and '.' at either end go, and a name Windows reserves (CON, NUL, COM1) gets
    /// "-Project". Empty when nothing usable is left ("???").
    public static string FolderNameFor(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        StringBuilder folder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            bool keep = char.IsAsciiLetterOrDigit(c) || (c == '_') || (c == '.') || (c >= 0x80);
            if (keep)
            {
                _ = folder.Append(c);
            }
            else if (((c == ' ') || (c == '-') || (c == '\t')) && (folder.Length > 0)
                && (folder[^1] != '-'))
            {
                _ = folder.Append('-');
            }
        }

        string trimmed = folder.ToString().Trim('-', '.');

        // CON, PRN, AUX, NUL, COM1 to COM9 and LPT1 to LPT9, before any extension, any case.
        string stem = trimmed;
        int dot = stem.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            stem = stem[..dot];
        }

        bool numbered = (stem.Length == 4)
            && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
            && (stem[3] >= '1') && (stem[3] <= '9');
        bool reserved = numbered
            || stem.Equals("CON", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("PRN", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("AUX", StringComparison.OrdinalIgnoreCase)
            || stem.Equals("NUL", StringComparison.OrdinalIgnoreCase);
        return reserved ? (trimmed + "-Project") : trimmed;
    }

    /// New Project's check for a project named `name` made in `location`, in a folder named after it
    /// there (FolderNameFor) when `ownFolder` is set, else in `location` itself, into `outCheck`.
    /// Red, Create waiting: no name, a name with nothing a folder can be named by, no location, a
    /// location that is a file, a target that is a project already or holds files. Amber: the
    /// location does not exist yet (it is made). Else green. Folders in the message show under
    /// `home` as ~. A sample's download dialog asks the same with `action` Download, and the green
    /// line says so. It touches nothing on disk, so the dialog runs it on every keystroke.
    public static void CheckNewProject(string name, string location, bool ownFolder, string home,
        NewProjectCheck outCheck, NewProjectAction action = NewProjectAction.Create)
    {
        ArgumentNullException.ThrowIfNull(outCheck);
        outCheck.Level = NewProjectCheckLevel.Error;
        outCheck.Message = string.Empty;
        outCheck.Target = string.Empty;
        string trimmed = (name ?? string.Empty).Trim(' ');
        outCheck.Name = trimmed;
        if (trimmed.Length == 0)
        {
            outCheck.Message = "Give the project a name.";
            return;
        }

        string safeName = FolderNameFor(trimmed);
        if (ownFolder && (safeName.Length == 0))
        {
            outCheck.Message = "The name needs a letter or a digit for its folder.";
            return;
        }

        string folder = (location ?? string.Empty).Trim(' ');
        if (folder.Length == 0)
        {
            outCheck.Message = "Choose the folder it is made in.";
            return;
        }

        string shownWhere = Shortened(folder, home);
        if (!FileSystem.DirectoryExists(folder) && FileSystem.FileExists(folder))
        {
            outCheck.Message = string.Format(CultureInfo.InvariantCulture,
                "{0} is a file, not a folder.", shownWhere);
            return;
        }

        outCheck.Target = ownFolder ? IoPath.Join(folder, safeName) : folder;
        string shownTarget = Shortened(outCheck.Target, home);
        if (FileSystem.FileExists(IoPath.Join(outCheck.Target, ProjectLayout.ManifestFile)))
        {
            outCheck.Message = string.Format(CultureInfo.InvariantCulture,
                "{0} is a project already: Open Folder opens it.", shownTarget);
            return;
        }

        if (!FileSystem.DirectoryExists(outCheck.Target) && FileSystem.FileExists(outCheck.Target))
        {
            outCheck.Message = string.Format(CultureInfo.InvariantCulture,
                "{0} is a file, not a folder.", shownTarget);
            return;
        }

        if (HoldsAnything(outCheck.Target))
        {
            outCheck.Message = ownFolder
                ? string.Format(CultureInfo.InvariantCulture,
                    "{0} already exists and has files in it. Choose another name or folder.",
                    shownTarget)
                : string.Format(CultureInfo.InvariantCulture,
                    "{0} already has files in it. A project needs an empty folder: turn on the folder option, or choose an empty one.",
                    shownTarget);
            return;
        }

        outCheck.Level = NewProjectCheckLevel.Warning;
        if (!FileSystem.DirectoryExists(folder))
        {
            outCheck.Message = ownFolder
                ? string.Format(CultureInfo.InvariantCulture,
                    "{0} does not exist yet; it will be made, then {1} inside it.", shownWhere,
                    safeName)
                : string.Format(CultureInfo.InvariantCulture,
                    "{0} does not exist yet; it will be made, and the project made in it.",
                    shownWhere);
            return;
        }

        outCheck.Level = NewProjectCheckLevel.Ok;
        if (action == NewProjectAction.Download)
        {
            outCheck.Message = ownFolder
                ? string.Format(CultureInfo.InvariantCulture, "Downloads into {0}.", shownTarget)
                : string.Format(CultureInfo.InvariantCulture, "Downloads {0} into {1}.", trimmed,
                    shownTarget);
        }
        else
        {
            outCheck.Message = ownFolder
                ? string.Format(CultureInfo.InvariantCulture, "Creates {0}, and opens it.",
                    shownTarget)
                : string.Format(CultureInfo.InvariantCulture, "Creates {0} in {1}, and opens it.",
                    trimmed, shownTarget);
        }
    }

    /// Probes, classifies and composes the prompt copy for `directory` into `decision`. A pure
    /// decision: the caller shows the dialogs for the prompt gates and calls the open path it owns.
    public static void DecideOpen(string directory, ProjectOpenDecision decision) =>
        DecideOpen(directory, decision, EngineVersion.Version);

    /// DecideOpen for the project opening in the editor of engine `engineVersion`
    /// ("major.minor.patch"), which need not be this program's.
    public static void DecideOpen(string directory, ProjectOpenDecision decision,
        string engineVersion)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(engineVersion);
        decision.Gate = ProjectOpenGate.NotAProject;
        decision.PromptTitle = string.Empty;
        decision.PromptBody = string.Empty;
        if (ProjectRegistry.ProbeProject(directory, decision.Probed).IsError)
        {
            return;
        }

        EngineVersionRelation relation =
            ProjectRegistry.CompareEngineVersions(decision.Probed.EngineVersion, engineVersion);
        if (relation == EngineVersionRelation.Same)
        {
            decision.Gate = ProjectOpenGate.OpenDirectly;
            return;
        }

        string stamped = (decision.Probed.EngineVersion.Length == 0)
            ? "an unknown version"
            : decision.Probed.EngineVersion;
        if (relation == EngineVersionRelation.ProjectNewer)
        {
            decision.Gate = ProjectOpenGate.PromptNewerEngine;
            decision.PromptTitle = "Project from a newer engine";
            decision.PromptBody = string.Format(CultureInfo.InvariantCulture,
                "This project was last saved by engine {0} - NEWER than the editor it opens in ({1}). Opening may lose or misread data. Open it with the newer engine instead if you can.",
                stamped, engineVersion);
            return;
        }

        decision.Gate = ProjectOpenGate.PromptOlderBackup;
        decision.PromptTitle = "Open with this engine version?";
        decision.PromptBody = string.Format(CultureInfo.InvariantCulture,
            "This project was last saved by engine {0}; the editor it opens in is {1}. Back up Project.xml before opening? (Content migrates as assets re-save; use version control for whole-project safety.)",
            stamped, engineVersion);
    }

    /// Scaffolds a new project at `directory`; the caller opens on success. Later a template selects
    /// the scaffold instead of the bare layout.
    public static Result Create(string directory, string name) =>
        ProjectScaffold.Create(directory, name);

    /// The pre-upgrade manifest backup.
    public static Result BackupManifest(string directory, out string backupPath) =>
        ProjectRegistry.BackupProjectManifest(directory, out backupPath);

    /// Records a successful open, most recent first with a fresh snapshot; the caller persists the
    /// store afterwards.
    public void NoteOpened(string directory, string name, string engineVersion) =>
        ProjectRegistry.TouchRecentProject(m_store, directory, name, engineVersion);

    public bool Remove(string directory) =>
        ProjectRegistry.RemoveRecentProject(m_store, directory);

    /// Pins or unpins a project (pinned ones are listed first); false when it is not listed.
    public bool SetFavourite(string directory, bool favourite) =>
        ProjectRegistry.SetRecentProjectFavourite(m_store, directory, favourite);

    /// Points a missing project's entry at the folder it is in now, refreshed from its manifest;
    /// false when `to` holds no project, or is listed already.
    public bool Relocate(string from, string to)
    {
        ProjectSettings probed = new ProjectSettings();
        if (ProjectRegistry.ProbeProject(to, probed).IsError
            || !ProjectRegistry.RelocateRecentProject(m_store, from, to))
        {
            return false;
        }

        TouchSnapshot(to, probed);
        return true;
    }

    /// Removes every project whose folder no longer holds it; how many went. Files are never
    /// touched: only the list changes.
    public int RemoveMissing()
    {
        RecentProjectsSettings registry = m_store.Section<RecentProjectsSettings>();
        int removed = 0;
        for (int i = registry.Entries.Count - 1; i >= 0; i--)
        {
            ProjectSettings probed = new ProjectSettings();
            if (ProjectRegistry.ProbeProject(registry.Entries[i].Path, probed).IsError)
            {
                registry.Entries.RemoveAt(i);
                removed++;
            }
        }

        if (removed > 0)
        {
            m_store.MarkChanged<RecentProjectsSettings>();
        }

        return removed;
    }

    public void SetSortByName(bool byName)
    {
        m_store.Section<RecentProjectsSettings>().SortByName = byName;
        m_store.MarkChanged<RecentProjectsSettings>();
    }

    public void SetLastLocation(string folder)
    {
        m_store.Section<RecentProjectsSettings>().LastLocation = folder;
        m_store.MarkChanged<RecentProjectsSettings>();
    }

    public void SetGridView(bool grid)
    {
        m_store.Section<RecentProjectsSettings>().GridView = grid;
        m_store.MarkChanged<RecentProjectsSettings>();
    }

    private static string Shortened(string path, string home)
    {
        StringBuilder text = new StringBuilder();
        RecentProjects.ShortenHomePath(path, home ?? string.Empty, text);
        return text.ToString();
    }

    /// Whether a folder holds any file or folder (false when it does not exist).
    private static bool HoldsAnything(string directory)
    {
        bool any = false;
        _ = FileSystem.ListDirectory(directory, (name, isDirectory) => any = true);
        return any;
    }

    /// Refreshes an entry's name and version from its manifest, keeping its place and time.
    private void TouchSnapshot(string directory, ProjectSettings probed)
    {
        RecentProjectEntry? entry = m_store.Section<RecentProjectsSettings>().Find(directory);
        if (entry == null)
        {
            return;
        }

        entry.Name = probed.Name;
        entry.EngineVersion = probed.EngineVersion;
    }
}
