using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Render.Pipeline;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A project scaffolds, opens, and refuses what it should.
[Collection("EditorProjectContent")]
public sealed class EditorProjectTests
{
    [Fact]
    public void CreateScaffoldsAndOpenReadsItBack()
    {
        using Scratch scratch = new Scratch("scratch_editor_project");
        string dir = scratch.Path;

        Assert.True(EditorProject.Create(dir, "Demo").IsOk, "created");
        Assert.Equal(Core.ErrorCode.AlreadyExists, EditorProject.Create(dir, "Demo").Error);
        foreach (string sub in (string[])
            [
                ProjectLayout.ContentDir, ProjectLayout.SourcesDir, ProjectLayout.CookedDir,
                ProjectLayout.EditorDir, ProjectLayout.CacheDir,
            ])
        {
            Assert.True(FileSystem.DirectoryExists(IoPath.Join(dir, sub)), sub);
        }

        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        Assert.Equal("Demo", project.Name);
        Assert.Equal(dir, project.Directory);
        Assert.Equal(EngineVersion.Version, project.Settings.EngineVersion);
        Assert.NotNull(project.SourceDb);
        Assert.NotNull(project.CookedDb);
        Assert.Equal(ProjectLayout.SourceAssetExtension, project.SourceDb.Extension);
        Assert.Equal(ProjectLayout.CookedAssetExtension, project.CookedDb.Extension);
        Assert.EndsWith(ProjectLayout.SourcesDir, project.SourcesRoot(),
            StringComparison.Ordinal);
        Assert.EndsWith(ProjectLayout.CacheDir, project.CacheRoot(), StringComparison.Ordinal);

        // A new project lists no quality levels: it runs at the engine's own highest (4x MSAA).
        Assert.Empty(project.Settings.QualityLevelIds);
        Assert.Equal(0u, project.Settings.MsaaSamplesBeforeLevels);

        // A generated directory removed by a checkout comes back on open.
        _ = FileSystem.RemoveDirectoryRecursive(IoPath.Join(dir, ProjectLayout.CookedDir));
        using EditorProject? again = EditorProject.Open(dir);
        Assert.NotNull(again);
        Assert.True(FileSystem.DirectoryExists(IoPath.Join(dir, ProjectLayout.CookedDir)));

        // Settings changed and saved read back.
        again.Settings.DefaultScene = "Scenes/Main";
        Assert.True(again.SaveSettings().IsOk);
        using EditorProject? third = EditorProject.Open(dir);
        Assert.NotNull(third);
        Assert.Equal("Scenes/Main", third.Settings.DefaultScene);
    }

    [Fact]
    public void OpenRefusesADirectoryWithNoManifest()
    {
        using Scratch scratch = new Scratch("scratch_editor_project_bare");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        Assert.Null(EditorProject.Open(scratch.Path));
        Assert.False(
            FileSystem.DirectoryExists(IoPath.Join(scratch.Path, ProjectLayout.ContentDir)),
            "and nothing scaffolded on the sly");
    }

    [Fact]
    public void AnUnreadableManifestLogsAnErrorAndAMissingOneStaysSilent()
    {
        CaptureLogger capture = new CaptureLogger();
        GlobalLogger.Init(capture);
        try
        {
            // Absent: the scaffold path, no noise.
            using Scratch missing = new Scratch("scratch_editor_project_silent");
            Assert.Null(EditorProject.Open(missing.Path));
            Assert.Equal(0, capture.Errors);

            // Present but unparseable, a pre versioning format say: loud, since a shell only shows
            // a status line and the log line is the signal.
            using Scratch scratch = new Scratch("scratch_editor_project_corrupt");
            Assert.True(FileSystem.CreateDirectory(scratch.Path));
            File.WriteAllText(IoPath.Join(scratch.Path, ProjectLayout.ManifestFile),
                "<root><string name=\"name\">P</string></root>");
            Assert.Null(EditorProject.Open(scratch.Path));
            Assert.Equal(1, capture.Errors);
            Assert.Contains(ProjectLayout.ManifestFile, capture.Last, StringComparison.Ordinal);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    [Fact]
    public void SettingsGuidsPersistThroughSaveSettings()
    {
        using Scratch scratch = new Scratch("scratch_editor_project_save");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);

        Guid sceneId = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");
        Guid loadingId = Guid.Parse("6ba7b811-9dad-11d1-80b4-00c04fd430c8");
        Guid mapId = Guid.Parse("6ba7b812-9dad-11d1-80b4-00c04fd430c8");
        Guid fontId = Guid.Parse("6ba7b813-9dad-11d1-80b4-00c04fd430c8");
        Guid behaviorId = Guid.Parse("6ba7b814-9dad-11d1-80b4-00c04fd430c8");
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.Equal(Guid.Empty, project.Settings.RunBehaviorId);
            project.Settings.DefaultScene = "scenes/main";
            project.Settings.DefaultSceneId = sceneId;
            project.Settings.GuiLoadingDocumentId = loadingId;
            project.Settings.DefaultInputMapId = mapId;
            project.Settings.DefaultUiFontId = fontId;
            project.Settings.RunBehaviorId = behaviorId;
            Assert.True(project.SaveSettings().IsOk);
        }

        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.Equal("scenes/main", project.Settings.DefaultScene);

            // Every guid field comes back: a per field settings move that DROPS one is silent data
            // loss, which is what this guards.
            Assert.Equal(sceneId, project.Settings.DefaultSceneId);
            Assert.Equal(loadingId, project.Settings.GuiLoadingDocumentId);
            Assert.Equal(mapId, project.Settings.DefaultInputMapId);
            Assert.Equal(fontId, project.Settings.DefaultUiFontId);
            Assert.Equal(behaviorId, project.Settings.RunBehaviorId);
        }
    }

    [Fact]
    public void TheSourceDbIsXmlAndTheCookedDbIsBinaryAndBothRoundTrip()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_project_dbs");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);

        string typeName = typeof(TestMaterial).FullName!;
        Guid sourceId;
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Instance? source = project.SourceDb.RootGroup.CreateGroup("materials")?
                .CreateInstance("steel", typeName);
            Assert.NotNull(source);
            sourceId = source.Id;
            TestMaterial material = new TestMaterial { Shininess = 7 };
            Assert.True(source.WriteObject(material).IsOk);
            Instance? cooked = project.CookedDb.RootGroup.CreateGroup("materials")?
                .CreateInstance("steel", typeName);
            Assert.NotNull(cooked);
            Assert.True(cooked.WriteObject(material).IsOk);
        }

        // The envelope extensions follow the split: source readable XML, cooked binary.
        string sourceFile = IoPath.Join(dir, ProjectLayout.ContentDir, "materials",
            $"steel.{ProjectLayout.SourceAssetExtension}");
        Assert.True(FileSystem.FileExists(sourceFile));
        Assert.True(FileSystem.FileExists(IoPath.Join(dir, ProjectLayout.CookedDir, "materials",
            $"steel.{ProjectLayout.CookedAssetExtension}")));
        Assert.Contains("<", File.ReadAllText(sourceFile, Encoding.UTF8),
            StringComparison.Ordinal);
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            ISerializable? loaded = project.SourceDb.ReadObject(sourceId);
            Assert.NotNull(loaded);
            Assert.Equal(7, ((TestMaterial)loaded).Shininess);
        }
    }

    /// The open's source scan reads each asset's header alone, so a payload cut off after the
    /// header is still found, and it reports how many it has read as it reads them.
    [Fact]
    public void TheOpensSourceScanReadsHeadersAloneAndReportsItsCount()
    {
        EditorProjectTestSerializables.RegisterAll();
        using Scratch scratch = new Scratch("scratch_editor_project_scan");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string typeName = typeof(TestMaterial).FullName!;
        Guid[] ids = new Guid[2];
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Group group = project.SourceDb.RootGroup.CreateGroup("materials");
            for (int i = 0; i < 2; i++)
            {
                Instance? material = group.CreateInstance($"m{i}", typeName);
                Assert.NotNull(material);
                ids[i] = material.Id;
                Assert.True(material.WriteObject(new TestMaterial()).IsOk);
            }
        }

        // A payload cut off after the header: the scan never reaches it, so the asset is found.
        string path = IoPath.Join(dir, ProjectLayout.ContentDir, "materials",
            $"m1.{ProjectLayout.SourceAssetExtension}");
        string text = File.ReadAllText(path, Encoding.UTF8);
        int payload = text.IndexOf("<object name=\"payload\"", StringComparison.Ordinal);
        Assert.True(payload > 0, text);
        File.WriteAllText(path, text[..payload] + "<object name=\"payload\"><cut");

        int told = 0;
        using EditorProject? reopened = EditorProject.Open(dir, count => told = count);
        Assert.NotNull(reopened);
        Assert.True((told == reopened.SourceDb.LastScanStats.Envelopes) && (told >= 2));
        Assert.NotNull(reopened.SourceDb.GetInstance(ids[0]));
        Assert.NotNull(reopened.SourceDb.GetInstance(ids[1]));
    }

    /// A manifest written under another data version is refused: Open fails rather than guessing a
    /// layout, and the project is re-saved by the build that wrote it.
    [Fact]
    public void AStaleVersionManifestIsRefused()
    {
        using Scratch scratch = new Scratch("scratch_editor_project_stale");
        Assert.True(EditorProject.Create(scratch.Path, "P").IsOk);
        string path = IoPath.Join(scratch.Path, ProjectLayout.ManifestFile);
        string text = File.ReadAllText(path, Encoding.UTF8);
        const string Marker = "<u32 name=\"version\">";
        int at = text.IndexOf(Marker, StringComparison.Ordinal);
        Assert.True(at >= 0, "the version envelope is in the manifest");
        int close = text.IndexOf('<', at + Marker.Length);
        File.WriteAllText(path,
            string.Concat(text.AsSpan(0, at + Marker.Length), "1", text.AsSpan(close)));

        GlobalLogger.Init(new CaptureLogger());
        try
        {
            Assert.Null(EditorProject.Open(scratch.Path));
        }
        finally
        {
            GlobalLogger.Shutdown();
        }
    }

    /// A project saved before the quality levels carried its MSAA count: it opens with its first
    /// quality level, Quality/Default at that count with every effect as before, listed and the
    /// default, and the manifest saved without the count; once.
    [Fact]
    public void AnOlderProjectsMsaaCountBecomesItsFirstQualityLevel()
    {
        using Scratch scratch = new Scratch("scratch_editor_project_levels");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "P").IsOk);
        string path = IoPath.Join(dir, ProjectLayout.ManifestFile);
        string text = File.ReadAllText(path, Encoding.UTF8);
        const string Current = "<u32 name=\"version\">18</u32>";
        Assert.Contains(Current, text, StringComparison.Ordinal);
        text = text.Replace(Current, "<u32 name=\"version\">10</u32>", StringComparison.Ordinal);

        // After the settings' fields, where a reader still to come finds it: their object closes
        // last, before the root.
        int end = text.IndexOf("</object>", StringComparison.Ordinal);
        for (int next = end; next >= 0;)
        {
            end = next;
            next = text.IndexOf("</object>", next + 1, StringComparison.Ordinal);
        }

        Assert.True(end >= 0, text);
        File.WriteAllText(path, text.Insert(end, "<u32 name=\"renderMsaaSamples\">2</u32>"));

        RenderPipeline.RegisterAll();
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            ProjectSettings settings = project.Settings;
            Assert.Single(settings.QualityLevelIds);
            Assert.Equal(settings.QualityLevelIds[0], settings.DefaultQualityId);
            Group? group = project.SourceDb.RootGroup.GetGroup("Quality");
            Assert.NotNull(group);
            Instance? level = group.GetInstance("Default");
            Assert.NotNull(level);
            Assert.Equal(settings.DefaultQualityId, level.Id);
            Assert.Equal(typeof(RenderQualityAsset).FullName, level.TypeName);
            RenderQualityAsset? asset = level.ReadObject() as RenderQualityAsset;
            Assert.NotNull(asset);
            Assert.Equal("Default", asset.Values.Label);
            Assert.Equal(2u, asset.Values.MsaaSamples);
            Assert.Equal(QualityTier.High, asset.Values.AmbientOcclusion);
        }

        string saved = File.ReadAllText(path, Encoding.UTF8);
        Assert.Contains(Current, saved, StringComparison.Ordinal);
        Assert.DoesNotContain("renderMsaaSamples", saved, StringComparison.Ordinal);
        {
            using EditorProject? again = EditorProject.Open(dir);
            Assert.NotNull(again);
            Assert.Single(again.Settings.QualityLevelIds);

            // The menus' list: each level by its asset's path, one whose asset is gone by its id.
            Guid gone = Guid.Parse("51525354-5556-5758-595a-5b0000000000");
            again.Settings.QualityLevelIds.Add(gone);
            List<ProjectQualityLevel> levels = [];
            again.QualityLevels(levels);
            Assert.Equal(2, levels.Count);
            Assert.Equal(again.Settings.DefaultQualityId, levels[0].Id);
            Assert.Equal("Quality/Default", levels[0].Name);
            Assert.Equal(gone, levels[1].Id);
            Assert.Equal(gone.ToString(), levels[1].Name);
        }
    }

    [Fact]
    public void TheExportRootsLoadOnOpenAndSave()
    {
        using Scratch scratch = new Scratch("scratch_editor_project_roots");
        string dir = scratch.Path;
        Assert.True(EditorProject.Create(dir, "R").IsOk);
        Guid flagged = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.True(project.ExportRoots.IsEmpty, "absent is the empty set");
            _ = project.ExportRoots.SetInstance(flagged, true);
            _ = project.ExportRoots.SetGroup("levels", true);
            Assert.True(project.SaveExportRoots().IsOk);
        }

        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.True(project.ExportRoots.HasInstance(flagged));
            Assert.True(project.ExportRoots.HasGroup("levels"));
        }
    }

    /// A logger that keeps what it was told, for asserting on what a failure said.
    private sealed class CaptureLogger : ILogger
    {
        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Trace;

        public string Name => "capture";

        public int Errors { get; private set; }

        public string Last { get; private set; } = string.Empty;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
        {
            if (logLevel != LogLevel.Error)
            {
                return;
            }

            Errors++;
            Last = message.ToString();
        }
    }

    /// A scratch folder under the working directory, gone at the end of the case.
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
