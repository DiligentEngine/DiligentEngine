using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Editor.Project;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core.Tests;

/// The user level settings file: a section round trips through it, a damaged file is set aside
/// before anything saves over it, and one that cannot be set aside is never saved over. The editor
/// level export settings are the section these cases carry, and the Android export's tools read the
/// environment they name.
///
/// THESE FOUR CASES CAME FROM THE BEEF'S `ExportTemplateTests` AND `ExportAndroidTests`, which this
/// port split across the two halves: the preset and export driver cases are Editor.Project's, and
/// these, over `EditorSettingsStore` and `EditorExportSettings`, belong to this half's types.
public sealed class EditorSettingsStoreTests
{
    [Fact]
    public void EditorExportSettingsRoundTripsThroughTheStore()
    {
        EditorSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_export_settings");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        SettingsStore store = new SettingsStore();
        EditorExportSettings export = store.Section<EditorExportSettings>();
        export.AndroidSdk = "/opt/android-sdk";
        export.JavaHome = "/opt/jdk";

        // The templates' folder is retired: never written, so it does not come back.
        export.TemplatesRoot = "/shared/templates";
        Assert.True(EditorSettingsStore.Save(fs, store).IsOk);
        SettingsStore loaded = new SettingsStore();
        Assert.True(EditorSettingsStore.Load(fs, loaded).IsOk);
        EditorExportSettings read = loaded.Find<EditorExportSettings>()!;
        Assert.Equal("/opt/android-sdk", read.AndroidSdk);
        Assert.Equal("/opt/jdk", read.JavaHome);
        Assert.Empty(read.TemplatesRoot);
    }

    /// The main window's place, a negative position (a screen left of the primary) among it.
    [Fact]
    public void TheMainWindowsPlaceRoundTripsThroughTheStore()
    {
        EditorSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_window_settings");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        SettingsStore store = new SettingsStore();
        EditorWindowSettings window = store.Section<EditorWindowSettings>();
        window.X = -1800;
        window.Y = 40;
        window.Width = 1500;
        window.Height = 850;
        window.Positioned = true;
        window.Maximized = true;
        Assert.True(EditorSettingsStore.Save(fs, store).IsOk);
        SettingsStore loaded = new SettingsStore();
        Assert.True(EditorSettingsStore.Load(fs, loaded).IsOk);
        EditorWindowSettings read = loaded.Find<EditorWindowSettings>()!;
        Assert.Equal(-1800, read.X);
        Assert.Equal(40, read.Y);
        Assert.Equal(1500u, read.Width);
        Assert.Equal(850u, read.Height);
        Assert.True(read.Positioned);
        Assert.True(read.Maximized);
    }

    [Fact]
    public void UnreadableEditorSettingsAreSetAsideBeforeAnythingSavesOverThem()
    {
        EditorSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_settings_damaged");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        Assert.True(fs.Save(EditorSettingsStore.FileName,
            Encoding.UTF8.GetBytes("<settings><sections")).IsOk);

        SettingsStore store = new SettingsStore();
        Result loaded = EditorSettingsStore.Load(fs, store);
        Assert.True(loaded.IsError);
        Assert.NotEqual(ErrorCode.NotFound, loaded.Error);
        Assert.False(fs.Exists(EditorSettingsStore.FileName));
        Assert.True(fs.Exists(EditorSettingsStore.FileName + ".unreadable"));
    }

    /// A load that could not set an unreadable file aside left it in place, and the next save
    /// replaced it with the defaults: the recent projects and every other section it held, gone.
    [Fact]
    public void ASettingsFileThatDoesNotReadIsNotSavedOver()
    {
        EditorSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_settings_unreadable");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        const string Junk = "<not settings";
        Assert.True(fs.Save(EditorSettingsStore.FileName, Encoding.UTF8.GetBytes(Junk)).IsOk);
        SettingsStore store = new SettingsStore();
        Assert.Equal(ErrorCode.AlreadyExists, EditorSettingsStore.Save(fs, store).Error);
        List<byte> kept = [];
        Assert.True(FileSystem.ReadFile(IoPath.Join(scratch.Path, EditorSettingsStore.FileName),
            kept).IsOk);
        Assert.Equal(Junk.Length, kept.Count);
    }

    /// The editor's Android SDK and JDK stand in for the environment's while set; cleared, what the
    /// process started with comes back, and none started gives none.
    [Fact]
    public void TheEditorsAndroidSdkAndJdkStandInForTheEnvironmentsWhileSet()
    {
        ExportToolEnvironment was = new ExportToolEnvironment();
        was.ReadCurrent();
        EditorExportSettings none = new EditorExportSettings();
        try
        {
            ExportToolEnvironment started = new ExportToolEnvironment
            {
                AndroidHome = "/started/sdk",
                HadAndroidHome = true,
            };
            EditorExportSettings settings = new EditorExportSettings
            {
                AndroidSdk = "/chosen/sdk",
                JavaHome = "/chosen/jdk",
            };
            started.Apply(settings);
            ExportToolEnvironment now = new ExportToolEnvironment();
            now.ReadCurrent();
            Assert.Equal("/chosen/sdk", now.AndroidHome);
            Assert.Equal("/chosen/jdk", now.JavaHome);
            settings.AndroidSdk = string.Empty;
            settings.JavaHome = string.Empty;
            started.Apply(settings);
            now.ReadCurrent();
            Assert.Equal("/started/sdk", now.AndroidHome);
            Assert.True(!now.HadJavaHome || (now.JavaHome.Length == 0));
        }
        finally
        {
            // Put back as the case found them.
            was.Apply(none);
        }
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
