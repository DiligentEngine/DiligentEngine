using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;

using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Projects.Tests;

/// The project registry and the manager controller: recency ordering, removal, the store round
/// trip, when each was opened and its pin, relocating, arranging and saying when, the probe, the
/// version relation, the manifest backup, and the open gates.
///
/// THE ROUND TRIPS GO THROUGH THIS ROW'S OWN REGISTRY (`EditorProjectsSerializables`) and an XML
/// settings store, where the Beef's went through `EditorSettingsStore` and `EditorSerializables`:
/// those are Editor.Core's, which is a later row. Its three cases that are ABOUT Editor.Core's
/// sections (every registered section instantiable, and the two MCP settings ones) stay with it.
public sealed class ProjectRegistryTests
{
    [Fact]
    public void TouchInsertsMostRecentFirstDedupesAndCaps()
    {
        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/projects/a", "A", "0.1.0");
        ProjectRegistry.TouchRecentProject(store, "/projects/b", "B", "0.1.0");
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();
        Assert.True((registry.Entries.Count == 2) && (registry.Entries[0].Path == "/projects/b"),
            "most recent first");

        // Re-touching A moves it to the front with a fresh snapshot, no duplicate row.
        ProjectRegistry.TouchRecentProject(store, "/projects/a", "A renamed", "0.2.0");
        Assert.Equal(2, registry.Entries.Count);
        Assert.Equal("/projects/a", registry.Entries[0].Path);
        Assert.Equal("A renamed", registry.Entries[0].Name);
        Assert.Equal("0.2.0", registry.Entries[0].EngineVersion);
        Assert.Equal("/projects/b", registry.Entries[1].Path);

        // The cap drops the OLDEST.
        for (int i = 0; i < (RecentProjectsSettings.MaxEntries + 5); i++)
        {
            ProjectRegistry.TouchRecentProject(store, $"/projects/p{i}", "P", "0.1.0");
        }

        Assert.Equal(RecentProjectsSettings.MaxEntries, registry.Entries.Count);
        Assert.Equal($"/projects/p{RecentProjectsSettings.MaxEntries + 4}",
            registry.Entries[0].Path);
        Assert.Null(registry.Find("/projects/a"));
    }

    [Fact]
    public void RemoveDeletesARowAndTheSectionRoundTripsTheStore()
    {
        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/projects/keep", "Keep", "0.1.0");
        ProjectRegistry.TouchRecentProject(store, "/projects/drop", "Drop", "0.1.0");
        Assert.True(ProjectRegistry.RemoveRecentProject(store, "/projects/drop"));
        Assert.False(ProjectRegistry.RemoveRecentProject(store, "/projects/drop"), "already gone");
        Assert.Single(store.Section<RecentProjectsSettings>().Entries);

        using Scratch scratch = new Scratch("scratch_registry_roundtrip");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        Assert.True(SaveStore(fs, store).IsOk);
        SettingsStore loaded = new SettingsStore();
        Assert.True(LoadStore(fs, loaded).IsOk);
        RecentProjectsSettings registry = loaded.Section<RecentProjectsSettings>();
        Assert.Single(registry.Entries);
        Assert.Equal("/projects/keep", registry.Entries[0].Path);
        Assert.Equal("Keep", registry.Entries[0].Name);
    }

    [Fact]
    public void AnEntryKeepsWhenItWasOpenedAndItsPinAndTheListItsOrderAndLastLocation()
    {
        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/projects/a", "A", "0.1.0", 1000);
        Assert.True(ProjectRegistry.SetRecentProjectFavourite(store, "/projects/a", true));
        Assert.False(ProjectRegistry.SetRecentProjectFavourite(store, "/projects/none", true));

        // Opened again: the pin stays.
        ProjectRegistry.TouchRecentProject(store, "/projects/a", "A", "0.1.0", 2000);
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();
        Assert.Single(registry.Entries);
        Assert.Equal(2000, registry.Entries[0].LastOpened);
        Assert.True(registry.Entries[0].Favourite);
        registry.SortByName = true;
        registry.LastLocation = "/home/me/Games";

        // Opened without a time: now, by the wall clock.
        long before = WallClock.UnixTime;
        ProjectRegistry.TouchRecentProject(store, "/projects/b", "B", "0.1.0");
        Assert.True(registry.Find("/projects/b")!.LastOpened >= before);

        // They round trip the store.
        using Scratch scratch = new Scratch("scratch_registry_fields");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        Assert.True(SaveStore(fs, store).IsOk);
        SettingsStore loaded = new SettingsStore();
        Assert.True(LoadStore(fs, loaded).IsOk);
        RecentProjectsSettings back = loaded.Section<RecentProjectsSettings>();
        RecentProjectEntry? a = back.Find("/projects/a");
        Assert.NotNull(a);
        Assert.Equal(2000, a.LastOpened);
        Assert.True(a.Favourite);
        Assert.False(back.Find("/projects/b")!.Favourite);
        Assert.True(back.SortByName);
        Assert.Equal("/home/me/Games", back.LastLocation);

        // A store written before these fields existed still loads, each at its default.
        string file = IoPath.Join(scratch.Path, StoreFile);
        string text = File.ReadAllText(file, Encoding.UTF8);
        StringBuilder older = new StringBuilder();
        foreach (string line in text.Split('\n'))
        {
            if (line.Contains("\"lastOpened\"", StringComparison.Ordinal)
                || line.Contains("\"favourite\"", StringComparison.Ordinal)
                || line.Contains("\"sortByName\"", StringComparison.Ordinal)
                || line.Contains("\"lastLocation\"", StringComparison.Ordinal)
                || line.Contains("lastOpened=", StringComparison.Ordinal)
                || line.Contains("favourite=", StringComparison.Ordinal)
                || line.Contains("sortByName=", StringComparison.Ordinal)
                || line.Contains("lastLocation=", StringComparison.Ordinal))
            {
                continue;
            }

            _ = older.Append(line).Append('\n');
        }

        Assert.True(older.Length < text.Length, "the new fields were in it");
        File.WriteAllText(file, older.ToString());
        SettingsStore olderStore = new SettingsStore();
        Assert.True(LoadStore(fs, olderStore).IsOk);
        RecentProjectsSettings olderRegistry = olderStore.Section<RecentProjectsSettings>();
        Assert.Equal(2, olderRegistry.Entries.Count);
        Assert.Equal(0, olderRegistry.Find("/projects/a")!.LastOpened);
        Assert.False(olderRegistry.Find("/projects/a")!.Favourite);
        Assert.False(olderRegistry.SortByName);
        Assert.Empty(olderRegistry.LastLocation);
    }

    [Fact]
    public void AMissingProjectIsRelocatedInPlaceAndArrangingPinsSortsAndSearches()
    {
        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/games/zeta", "Zeta", "0.1.0", 10);
        ProjectRegistry.TouchRecentProject(store, "/old/Alpha", "alpha", "0.1.0", 20);
        ProjectRegistry.TouchRecentProject(store, "/games/Mid", "Mid", "0.1.0", 30);
        RecentProjectsSettings registry = store.Section<RecentProjectsSettings>();

        // Locate...: the entry takes the new folder and keeps its place; a folder already listed is
        // refused.
        Assert.True(ProjectRegistry.RelocateRecentProject(store, "/old/Alpha", "/games/Alpha"));
        Assert.Equal("/games/Alpha", registry.Entries[1].Path);
        Assert.Equal(20, registry.Entries[1].LastOpened);
        Assert.False(ProjectRegistry.RelocateRecentProject(store, "/games/Alpha", "/games/zeta"));
        Assert.False(ProjectRegistry.RelocateRecentProject(store, "/nowhere", "/games/new"));

        // By recency (the list's order), by name in any case, and a pinned one first in both.
        Assert.Equal("Mid alpha Zeta ", Arranged(registry, string.Empty, false));
        Assert.Equal("alpha Mid Zeta ", Arranged(registry, string.Empty, true));
        Assert.True(ProjectRegistry.SetRecentProjectFavourite(store, "/games/zeta", true));
        Assert.Equal("Zeta Mid alpha ", Arranged(registry, string.Empty, false));
        Assert.Equal("Zeta alpha Mid ", Arranged(registry, string.Empty, true));

        // Search looks at the name and the folder, in any case.
        Assert.Equal("alpha ", Arranged(registry, "ALP", false));
        Assert.Equal("Mid ", Arranged(registry, "games/m", false));
        Assert.Empty(Arranged(registry, "nothing", false));
    }

    [Fact]
    public void WhenAProjectWasOpenedIsSaidForAPersonByTheLocalCalendar()
    {
        // 2026-11-01 13:22 UTC.
        const long Now = 1793539320L;
        Assert.Empty(Described(0, Now, 0));
        Assert.Equal("Just now", Described(Now - 20, Now, 0));
        Assert.Equal("1 minute ago", Described(Now - 60, Now, 0));
        Assert.Equal("45 minutes ago", Described(Now - (45 * 60), Now, 0));
        Assert.Equal("3 hours ago", Described(Now - (3 * 3600), Now, 0));
        Assert.Equal("Yesterday", Described(Now - (14 * 3600), Now, 0));
        Assert.Equal("3 days ago", Described(Now - (3 * 86400), Now, 0));
        Assert.Equal("2 weeks ago", Described(Now - (20 * 86400), Now, 0));
        Assert.Equal("2 Sep 2026", Described(Now - (60 * 86400), Now, 0));

        // The day turns at local midnight: 14 hours ago is today where it is 10 hours later.
        Assert.Equal("14 hours ago", Described(Now - (14 * 3600), Now, 10 * 3600));

        Assert.Empty(DescribedTime(0, 0));
        Assert.Equal("1 Nov 2026, 13:22", DescribedTime(Now, 0));
        Assert.Equal("1 Nov 2026, 00:02", DescribedTime(Now - (13 * 3600) - (20 * 60), 0));
        Assert.Equal("31 Oct 2026, 23:22", DescribedTime(Now, -14 * 3600));
    }

    [Fact]
    public void AFolderUnderTheHomeShowsAsTildeAWholeFolderNameOnly()
    {
        Assert.Equal("~/Games/Snowline", Shortened("/home/rob/Games/Snowline", "/home/rob"));
        Assert.Equal("~/Games", Shortened("/home/rob/Games", "/home/rob/"));
        Assert.Equal("~", Shortened("/home/rob", "/home/rob"));
        Assert.Equal("/home/robert/Games", Shortened("/home/robert/Games", "/home/rob"));
        Assert.Equal("/media/usb/Jam", Shortened("/media/usb/Jam", "/home/rob"));
        Assert.Equal("~\\Games", Shortened("C:\\Users\\rob\\Games", "C:\\Users\\rob"));
        Assert.Equal("/home/rob/Games", Shortened("/home/rob/Games", string.Empty));
    }

    [Fact]
    public void AProjectsFolderIsItsNameMadeSafeForAFileSystem()
    {
        Assert.Equal("Harbour", ProjectManagerController.FolderNameFor("Harbour"));
        Assert.Equal("My-Great-Game", ProjectManagerController.FolderNameFor("My Great Game"));
        Assert.Equal("Bobs-Game-Part-2",
            ProjectManagerController.FolderNameFor("Bob's Game: Part 2!"));
        Assert.Equal("abcdefghi",
            ProjectManagerController.FolderNameFor("a/b\\c*d?e\"f<g>h|i"));
        Assert.Equal("spaced-out", ProjectManagerController.FolderNameFor("  spaced  -  out  "));
        Assert.Equal("hidden", ProjectManagerController.FolderNameFor("..hidden."));
        Assert.Equal("v1.2_final", ProjectManagerController.FolderNameFor("v1.2_final"));

        // Letters past ASCII stay.
        Assert.Equal("Caf\u00e9-\u65e5\u672c",
            ProjectManagerController.FolderNameFor("Caf\u00e9 \u65e5\u672c"));
        Assert.Empty(ProjectManagerController.FolderNameFor("???"));
        Assert.Equal("con-Project", ProjectManagerController.FolderNameFor("con"));
        Assert.Equal("COM3-Project", ProjectManagerController.FolderNameFor("COM3"));
        Assert.Equal("Console", ProjectManagerController.FolderNameFor("Console"));
    }

    [Fact]
    public void NewProjectsCheckNamesWhereItGoesAndRefusesWhatCannotBeMade()
    {
        using Scratch scratch = new Scratch("scratch_new_project_check");
        string root = scratch.Path;
        Assert.True(FileSystem.CreateDirectory(root));
        string taken = IoPath.Join(root, "Taken");
        Assert.True(FileSystem.CreateDirectory(taken));
        File.WriteAllText(IoPath.Join(taken, "notes.txt"), string.Empty);
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(root, "Empty")));
        Assert.True(ProjectScaffold.Create(IoPath.Join(root, "Made"), "Made").IsOk);
        NewProjectCheck c = new NewProjectCheck();

        // Green: a new folder of its name in a folder that exists.
        ProjectManagerController.CheckNewProject("Harbour", root, true, root, c);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        Assert.Equal(IoPath.Join(root, "Harbour"), c.Target);
        Assert.Equal("Creates ~/Harbour, and opens it.", Slashed(c.Message));

        // Without its own folder, an empty folder takes the project.
        Check(root, "Harbour", "Empty", false, c);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        Assert.Equal(IoPath.Join(root, "Empty"), c.Target);
        Assert.Equal("Creates Harbour in ~/Empty, and opens it.", Slashed(c.Message));

        // A sample's download says what it does instead.
        ProjectManagerController.CheckNewProject("Snowline", root, true, root, c,
            NewProjectAction.Download);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        Assert.Equal("Downloads into ~/Snowline.", Slashed(c.Message));
        Check(root, "Snowline", "Empty", false, c);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        ProjectManagerController.CheckNewProject("Snowline", IoPath.Join(root, "Empty"), false,
            root, c, NewProjectAction.Download);
        Assert.Equal("Downloads Snowline into ~/Empty.", Slashed(c.Message));

        // Red: what cannot be made, and Create waits.
        ProjectManagerController.CheckNewProject("  ", root, true, string.Empty, c);
        Assert.Equal("Give the project a name.", c.Message);
        ProjectManagerController.CheckNewProject("???", root, true, string.Empty, c);
        Assert.Equal(NewProjectCheckLevel.Error, c.Level);
        Assert.Equal("The name needs a letter or a digit for its folder.", c.Message);

        // Without a folder of its own, the name is the project's alone: anything goes.
        Check(root, "???", "Empty", false, c);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        ProjectManagerController.CheckNewProject("Harbour", " ", true, string.Empty, c);
        Assert.Equal("Choose the folder it is made in.", c.Message);
        Check(root, "Taken", string.Empty, true, c);
        Assert.Equal(NewProjectCheckLevel.Error, c.Level);
        Assert.Equal("~/Taken already exists and has files in it. Choose another name or folder.",
            Slashed(c.Message));
        Check(root, "Harbour", "Taken", false, c);
        Assert.Equal(
            "~/Taken already has files in it. A project needs an empty folder: turn on the folder option, or choose an empty one.",
            Slashed(c.Message));
        Check(root, "Made", string.Empty, true, c);
        Assert.Equal("~/Made is a project already: Open Folder opens it.", Slashed(c.Message));
        Check(root, "Harbour", "Taken/notes.txt", true, c);
        Assert.Equal("~/Taken/notes.txt is a file, not a folder.", Slashed(c.Message));

        // Amber: it goes ahead, but says what it will do.
        Check(root, "Harbour", "Later/Games", true, c);
        Assert.Equal(NewProjectCheckLevel.Warning, c.Level);
        Assert.Equal(
            "~/Later/Games does not exist yet; it will be made, then Harbour inside it.",
            Slashed(c.Message));
        Check(root, "Harbour", "Later", false, c);
        Assert.Equal(
            "~/Later does not exist yet; it will be made, and the project made in it.",
            Slashed(c.Message));

        // Green with a folder made safe from the name, which the project keeps as typed (trimmed).
        Check(root, " Bob's Game: Part 2! ", string.Empty, true, c);
        Assert.Equal(NewProjectCheckLevel.Ok, c.Level);
        Assert.Equal("Bob's Game: Part 2!", c.Name);
        Assert.Equal(IoPath.Join(root, "Bobs-Game-Part-2"), c.Target);
        Assert.Equal("Creates ~/Bobs-Game-Part-2, and opens it.", Slashed(c.Message));
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(root, "Later")),
            "checking makes nothing");
    }

    [Fact]
    public void ProbeReadsTheManifestWithoutOpeningAndNotFoundForNonProjects()
    {
        using Scratch scratch = new Scratch("scratch_registry_probe");
        ProjectSettings probed = new ProjectSettings();
        Assert.Equal(ErrorCode.NotFound,
            ProjectRegistry.ProbeProject(scratch.Path, probed).Error);
        Assert.True(ProjectScaffold.Create(scratch.Path, "Probe Me").IsOk);
        Assert.True(ProjectRegistry.ProbeProject(scratch.Path, probed).IsOk);
        Assert.Equal("Probe Me", probed.Name);
        Assert.Equal(EngineVersion.Version, probed.EngineVersion);
    }

    [Fact]
    public void TheEngineVersionRelation()
    {
        // Relative stamps from the constants, so the test stays true when the engine bumps.
        Assert.Equal(EngineVersionRelation.Same,
            ProjectRegistry.CompareProjectEngineVersion(EngineVersion.Version));
        Assert.Equal(EngineVersionRelation.Same,
            ProjectRegistry.CompareProjectEngineVersion(
                $"{EngineVersion.Major}.{EngineVersion.Minor}.{EngineVersion.Patch}"));
        Assert.Equal(EngineVersionRelation.ProjectNewer,
            ProjectRegistry.CompareProjectEngineVersion($"{EngineVersion.Major + 1}.0.0"));
        Assert.Equal(EngineVersionRelation.ProjectNewer,
            ProjectRegistry.CompareProjectEngineVersion(
                $"{EngineVersion.Major}.{EngineVersion.Minor}.{EngineVersion.Patch + 1}"));
        Assert.Equal(EngineVersionRelation.ProjectOlder,
            ProjectRegistry.CompareProjectEngineVersion("0.0.9"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareProjectEngineVersion(string.Empty));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareProjectEngineVersion("abc"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareProjectEngineVersion("1.2"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareProjectEngineVersion("1..2"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareProjectEngineVersion("1.2.3.4"));
    }

    [Fact]
    public void AStampAgainstTheEngineItOpensInNotThisProgramsOwn()
    {
        Assert.Equal(EngineVersionRelation.Same,
            ProjectRegistry.CompareEngineVersions("0.3.1", "0.3.1"));
        Assert.Equal(EngineVersionRelation.ProjectOlder,
            ProjectRegistry.CompareEngineVersions("0.3.0", "0.3.1"));
        Assert.Equal(EngineVersionRelation.ProjectNewer,
            ProjectRegistry.CompareEngineVersions("1.0.0", "0.9.9"));
        Assert.Equal(EngineVersionRelation.Unstamped,
            ProjectRegistry.CompareEngineVersions("1.2", "0.3.1"));
        _ = Assert.Throws<ArgumentException>(
            () => ProjectRegistry.CompareEngineVersions("0.3.1", "dev"));

        // The gate for another editor: the project's stamp as it is, and the editor's version
        // decide; this engine's does not enter.
        using Scratch scratch = new Scratch("scratch_manager_gate_for");
        string dir = scratch.Path;
        Assert.True(ProjectManagerController.Create(dir, "Gate For").IsOk);
        ProjectOpenDecision decision = new ProjectOpenDecision();
        ProjectManagerController.DecideOpen(dir, decision, EngineVersion.Version);
        Assert.Equal(ProjectOpenGate.OpenDirectly, decision.Gate);
        ProjectManagerController.DecideOpen(dir, decision, $"{EngineVersion.Major + 1}.0.0");
        Assert.Equal(ProjectOpenGate.PromptOlderBackup, decision.Gate);
        Assert.Contains($"{EngineVersion.Major + 1}.0.0", decision.PromptBody,
            StringComparison.Ordinal);
        ProjectManagerController.DecideOpen(dir, decision, "0.0.1");
        Assert.Equal(ProjectOpenGate.PromptNewerEngine, decision.Gate);
        Assert.Contains("0.0.1", decision.PromptBody, StringComparison.Ordinal);
    }

    [Fact]
    public void TheManifestBackupCopiesProjectXmlBesideItself()
    {
        using Scratch scratch = new Scratch("scratch_registry_backup");
        Assert.True(ProjectScaffold.Create(scratch.Path, "Backup Me").IsOk);
        Assert.True(ProjectRegistry.BackupProjectManifest(scratch.Path, out string backup).IsOk);
        Assert.True(FileSystem.FileExists(backup));
        Assert.EndsWith($".{EngineVersion.Version}.bak", backup, StringComparison.Ordinal);
        ProjectSettings probed = new ProjectSettings();
        Assert.True(ProjectRegistry.ProbeProject(scratch.Path, probed).IsOk,
            "the original is untouched");
        using Scratch none = new Scratch("scratch_registry_no_such_dir");
        Assert.True(ProjectRegistry.BackupProjectManifest(none.Path, out _).IsError);
    }

    [Fact]
    public void TheControllerGatesOpensComposesPromptsAndPassesThroughToTheRegistry()
    {
        SettingsStore store = new SettingsStore();
        ProjectManagerController controller = new ProjectManagerController(store);
        ProjectOpenDecision decision = new ProjectOpenDecision();
        using Scratch missing = new Scratch("scratch_manager_no_such_dir");
        ProjectManagerController.DecideOpen(missing.Path, decision);
        Assert.Equal(ProjectOpenGate.NotAProject, decision.Gate);

        // A freshly scaffolded project is stamped with THIS engine: opens directly.
        using Scratch scratch = new Scratch("scratch_manager_gate");
        string dir = scratch.Path;
        Assert.True(ProjectManagerController.Create(dir, "Gate Test").IsOk);
        ProjectManagerController.DecideOpen(dir, decision);
        Assert.Equal(ProjectOpenGate.OpenDirectly, decision.Gate);
        Assert.Equal("Gate Test", decision.Probed.Name);

        // The manifest rewritten with a NEWER stamp by a raw text edit: Save re-stamps to the
        // current engine by design, so it cannot write a foreign version.
        string manifest = IoPath.Join(dir, ProjectLayout.ManifestFile);
        string text = File.ReadAllText(manifest, Encoding.UTF8);
        Assert.Contains(EngineVersion.Version, text, StringComparison.Ordinal);
        File.WriteAllText(manifest,
            text.Replace(EngineVersion.Version, "99.0.0", StringComparison.Ordinal));
        ProjectManagerController.DecideOpen(dir, decision);
        Assert.Equal(ProjectOpenGate.PromptNewerEngine, decision.Gate);

        // Opened anyway, a newer engine's project keeps its stamp; only an older one's is upgraded.
        Assert.False(ProjectManagerController.RestampsOnOpen(decision.Gate));
        Assert.True(
            ProjectManagerController.RestampsOnOpen(ProjectOpenGate.PromptOlderBackup));
        Assert.False(ProjectManagerController.RestampsOnOpen(ProjectOpenGate.OpenDirectly));
        Assert.Contains("99.0.0", decision.PromptBody, StringComparison.Ordinal);
        Assert.Contains(EngineVersion.Version, decision.PromptBody, StringComparison.Ordinal);

        // An older stamp offers the backup.
        File.WriteAllText(manifest,
            File.ReadAllText(manifest, Encoding.UTF8)
                .Replace("99.0.0", "0.0.1", StringComparison.Ordinal));
        ProjectManagerController.DecideOpen(dir, decision);
        Assert.Equal(ProjectOpenGate.PromptOlderBackup, decision.Gate);
        Assert.Contains("0.0.1", decision.PromptBody, StringComparison.Ordinal);

        controller.NoteOpened(dir, "Gate Test", "0.1.0");
        Assert.Single(controller.Entries.Entries);
        Assert.True(controller.SetFavourite(dir, true));
        Assert.True(controller.Entries.Entries[0].Favourite);
        controller.SetSortByName(true);
        Assert.True(controller.SortByName);
        controller.SetLastLocation("/home/me/Games");
        Assert.Equal("/home/me/Games", controller.LastLocation);
        controller.SetGridView(true);
        Assert.True(controller.GridView);
        Assert.True(controller.Remove(dir));
        Assert.Empty(controller.Entries.Entries);

        // Locate... takes only a folder holding a project, and refreshes the entry from it; Remove
        // missing takes off the list every entry whose folder holds none, and touches no files.
        controller.NoteOpened("scratch_manager_gone", "Old name", "0.0.1");
        controller.NoteOpened("scratch_manager_gone_too", "Gone", "0.0.1");
        controller.NoteOpened(dir, "Gate Test", "0.1.0");
        Assert.False(controller.Relocate("scratch_manager_gone", missing.Path));
        Assert.False(controller.Relocate("scratch_manager_gone", dir), "listed already");
        Assert.True(controller.Remove(dir));
        Assert.True(controller.Relocate("scratch_manager_gone", dir));
        RecentProjectEntry? moved = controller.Entries.Find(dir);
        Assert.NotNull(moved);
        Assert.Equal("Gate Test", moved.Name);
        Assert.Equal(1, controller.RemoveMissing());
        Assert.Single(controller.Entries.Entries);
        Assert.Equal(dir, controller.Entries.Entries[0].Path);
        Assert.True(FileSystem.DirectoryExists(dir));
    }

    /// Every type this row registers is instantiable: a section the store cannot make aborts every
    /// later load at it and drops the sections after, which is the empty project list incident.
    [Fact]
    public void EveryRegisteredSectionTypeIsInstantiable()
    {
        SerializableRegistry registry = new SerializableRegistry();
        EditorProjectsSerializables.Register(registry);
        List<ulong> ids = [];
        registry.CopyIds(ids);
        Assert.NotEmpty(ids);
        foreach (ulong id in ids)
        {
            Assert.NotNull(registry.Create(id));
        }

        foreach (Type type in (Type[])
            [typeof(RecentProjectsSettings), typeof(RecentProjectEntry)])
        {
            Assert.True(registry.IsRegistered(TypeId.Of(type.FullName!)), type.Name);
        }
    }

    /// New Project's check of `name` in `inFolder` (under `root`; empty: the root itself), its
    /// folders shown under `root` as ~.
    private static void Check(string root, string name, string inFolder, bool ownFolder,
        NewProjectCheck outCheck)
    {
        string location = (inFolder.Length == 0) ? root : IoPath.Join(root, inFolder);
        ProjectManagerController.CheckNewProject(name, location, ownFolder, root, outCheck);
    }

    /// The arranged names for `query` and `byName`, each followed by a space.
    private static string Arranged(RecentProjectsSettings registry, string query, bool byName)
    {
        List<RecentProjectEntry> list = [];
        RecentProjects.Arrange(registry, query, byName, list);
        StringBuilder text = new StringBuilder();
        foreach (RecentProjectEntry entry in list)
        {
            _ = text.Append(entry.Name).Append(' ');
        }

        return text.ToString();
    }

    private static string Described(long openedAt, long now, long offset)
    {
        StringBuilder text = new StringBuilder();
        RecentProjects.DescribeLastOpened(openedAt, now, offset, text);
        return text.ToString();
    }

    private static string DescribedTime(long openedAt, long offset)
    {
        StringBuilder text = new StringBuilder();
        RecentProjects.DescribeTime(openedAt, offset, text);
        return text.ToString();
    }

    private static string Shortened(string path, string home)
    {
        StringBuilder text = new StringBuilder();
        RecentProjects.ShortenHomePath(path, home, text);
        return text.ToString();
    }

    /// A message with its separators as the Beef's were, so one assertion reads on either host.
    private static string Slashed(string message) => message.Replace('\\', '/');

    /// A scratch folder under the working directory, gone at the end of the case.
    /// The file the round trips write the store to.
    private const string StoreFile = "settings.xml";

    /// Writes `store` to `root`'s StoreFile as XML.
    private static Result SaveStore(NativeFileSystem root, SettingsStore store)
    {
        Diligent.Core.IO.MemoryStream buffer = new Diligent.Core.IO.MemoryStream();
        Result saved = store.Save(buffer, XmlSerializerFactory());
        return saved.IsError ? saved : root.Save(StoreFile, buffer.Bytes);
    }

    /// Reads `root`'s StoreFile into `store` against this library's registry alone, so a section it
    /// does not register would be kept verbatim rather than read.
    private static Result LoadStore(NativeFileSystem root, SettingsStore store)
    {
        IStream? stream = root.Open(StoreFile, Diligent.Core.IO.FileMode.Read);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        SerializableRegistry registry = new SerializableRegistry();
        EditorProjectsSerializables.Register(registry);
        Result loaded = store.Load(stream, XmlSerializerFactory(), registry);
        (stream as IDisposable)?.Dispose();
        return loaded;
    }

    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
