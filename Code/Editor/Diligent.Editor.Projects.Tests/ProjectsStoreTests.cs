using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Projects.Tests;

/// The recent projects in a file of their own: taken once from the editor's store, kept after;
/// a list with no store anywhere starts empty and is written; a file that does not read is refused,
/// not replaced.
public sealed class ProjectsStoreTests
{
    [Fact]
    public void TheFirstLoadTakesTheListFromTheEditorsStoreOnceAndKeepsItAfter()
    {
        string root = Scratch("scratch_projects_store_migrate");
        string editor = CorePath.Join(root, ProjectsStore.EditorSettingsFileName);
        SettingsStore old = new SettingsStore();
        ProjectRegistry.TouchRecentProject(old, "/projects/harbour", "Harbour", "0.1.0", 1000);
        old.Section<RecentProjectsSettings>().LastLocation = "/home/me/Games";
        WriteStore(editor, old);

        ProjectsStore file = new ProjectsStore(CorePath.Join(root, ProjectsStore.FileName), editor);
        SettingsStore loaded = new SettingsStore();
        Assert.True(file.Load(loaded).IsOk);
        Assert.True(file.Migrated);
        Assert.True(FileSystem.FileExists(file.Path));
        RecentProjectsSettings list = loaded.Section<RecentProjectsSettings>();
        Assert.Single(list.Entries);
        Assert.Equal("Harbour", list.Entries[0].Name);
        Assert.Equal("/home/me/Games", list.LastLocation);

        // The editor's store changes after: projects.xml is what is read now.
        ProjectRegistry.TouchRecentProject(old, "/projects/meadow", "Meadow", "0.1.0", 2000);
        WriteStore(editor, old);
        SettingsStore again = new SettingsStore();
        Assert.True(file.Load(again).IsOk);
        Assert.False(file.Migrated);
        Assert.Single(again.Section<RecentProjectsSettings>().Entries);
    }

    [Fact]
    public void WithNoStoreAnywhereTheListStartsEmptyAndIsWritten()
    {
        string root = Scratch("scratch_projects_store_empty");
        ProjectsStore file = new ProjectsStore(CorePath.Join(CorePath.Join(root, "Sub"), ProjectsStore.FileName),
            CorePath.Join(root, ProjectsStore.EditorSettingsFileName));
        SettingsStore loaded = new SettingsStore();
        Assert.True(file.Load(loaded).IsOk);
        Assert.False(file.Migrated);
        Assert.True(FileSystem.FileExists(file.Path));
        Assert.Empty(loaded.Section<RecentProjectsSettings>().Entries);

        ProjectRegistry.TouchRecentProject(loaded, "/projects/a", "A", "0.1.0", 1000);
        Assert.True(file.Save(loaded).IsOk);
        SettingsStore back = new SettingsStore();
        Assert.True(file.Load(back).IsOk);
        Assert.Equal("A", back.Section<RecentProjectsSettings>().Entries[0].Name);
    }

    [Fact]
    public void AFileThatDoesNotReadIsRefusedNotReplaced()
    {
        string root = Scratch("scratch_projects_store_unreadable");
        string path = CorePath.Join(root, ProjectsStore.FileName);
        byte[] junk = Encoding.UTF8.GetBytes("<root><not a store");
        Assert.True(FileSystem.WriteFile(path, junk).IsOk);

        ProjectsStore file = new ProjectsStore(path, string.Empty);
        Assert.True(file.Load(new SettingsStore()).IsError);
        List<byte> after = [];
        Assert.True(FileSystem.ReadFile(path, after).IsOk);
        Assert.Equal(junk, after.ToArray());
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }

    /// One section of the editor's store read by itself: the export preferences the launcher's
    /// Setup reads, with the store's other sections passed over.
    [Fact]
    public void ASectionOfTheEditorsStoreReadsByItself()
    {
        string root = Scratch("scratch_projects_store_section");
        string editor = CorePath.Join(root, ProjectsStore.EditorSettingsFileName);
        Assert.Null(ProjectsStore.EditorSection<EditorExportSettings>(editor));

        SettingsStore store = new SettingsStore();
        ProjectRegistry.TouchRecentProject(store, "/projects/harbour", "Harbour", "0.1.0", 1000);
        store.Section<EditorExportSettings>().AndroidSdk = "/opt/android";
        WriteStore(editor, store);
        EditorExportSettings? export =
            ProjectsStore.EditorSection<EditorExportSettings>(editor);
        Assert.NotNull(export);
        Assert.Equal("/opt/android", export.AndroidSdk);

        // A store saved while the section was the editor core's still reads it.
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(editor, bytes).IsOk);
        string text = Encoding.UTF8.GetString([.. bytes]);
        Assert.Contains("Diligent.Editor.Project.EditorExportSettings", text, StringComparison.Ordinal);
        string former = text.Replace("Diligent.Editor.Project.EditorExportSettings",
            "Diligent.Editor.Core.EditorExportSettings", StringComparison.Ordinal);
        Assert.True(FileSystem.WriteFile(editor, Encoding.UTF8.GetBytes(former)).IsOk);
        export = ProjectsStore.EditorSection<EditorExportSettings>(editor);
        Assert.NotNull(export);
        Assert.Equal("/opt/android", export.AndroidSdk);
    }

    private static void WriteStore(string path, SettingsStore store)
    {
        Diligent.Core.IO.MemoryStream buffer = new Diligent.Core.IO.MemoryStream();
        Assert.True(store.Save(buffer, XmlSerializerFactory()).IsOk);
        Assert.True(FileSystem.WriteFile(path, buffer.Bytes).IsOk);
    }
}
