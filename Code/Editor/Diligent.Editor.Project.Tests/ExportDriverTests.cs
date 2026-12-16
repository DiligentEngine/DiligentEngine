using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Settings;
using Diligent.Shaders;
using Diligent.VFS;
using Diligent.VFS.Pak;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A plugin's settings naming an asset, as the audio's name its bus layout.
public sealed class ChimeSettings : ISerializable
{
    [Setting("Tone", "MeshAsset", "(none)", "Chime")]
    public Guid ToneId;

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        Serializing.SerializeValue(ar, "toneId", ref ToneId);
    }
}

/// The chime plugin's part, which reads its settings as it loads.
public sealed class ChimePart : PluginPart
{
    public ChimeSettings? Settings;

    public override string PluginId => "chime";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Settings = context.Settings<ChimeSettings>();
    }

    public override void Unload(PluginContext context) => Settings = null;
}

/// A Tooling part that adds an export hook through the service its host offers.
public sealed class HookingPart : PluginPart
{
    public override string PluginId => "hooked";

    public override PluginPartKind Kind => PluginPartKind.Tooling;

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ExportPluginServices? hooks = context.Find<ExportPluginServices>();
        _ = hooks?.AddHook("hooked", Always);
    }

    private static bool Always(ExportHookContext context, out string why)
    {
        why = string.Empty;
        return true;
    }
}

/// The export driver: a project into a dist the player loads back, the closure pruned and reported
/// or not, the roots seeded, the variants per platform, the player and sidecars staged from the
/// resolved template with the shader pack, symbols when opted in, a foreign engine version warning
/// but exporting, and the names.
///
/// TWO OF THE BEEF'S CASES ARE THE SCRIPTING'S and are not here: a script in a language the project
/// does not enable on the platform being refused (the check `ExportPlugins` lost, and its own note
/// says why), and a startup SCRIPT asset cooking into the dist pak. The second has no counterpart
/// yet: a game's run behaviour is a `BehaviorClass` here, and nothing in the pipeline builds one, so
/// there is no asset to cook into the pak. It comes back with a behaviour builder.
[Collection("EditorProjectExport")]
public sealed class ExportDriverTests
{
    [Fact]
    public void AProjectExportsToADistPakThePlayerLoadsBack()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_e2e");
        string distDir = IoPath.Join(fx.OutRoot, "dist");
        Guid behaviorId = Guid.Parse("abcd1234-0000-0000-0000-5678ef900000");
        fx.Project.Settings.RunBehaviorId = behaviorId;

        // The authoring machine's: dropped.
        fx.Project.Settings.McpFolders.Add("../Game");
        Guid titleFontId = Guid.NewGuid();
        fx.Project.Settings.WindowResizable = false;
        fx.Project.Settings.UiFontIds.Add(titleFontId);
        Guid sheetId = Guid.NewGuid();
        Guid guiSplashId = Guid.NewGuid();
        fx.Project.Settings.GuiStyleSheetIds.Add(sheetId);
        fx.Project.Settings.GuiLoadingDocumentId = guiSplashId;
        fx.Project.Settings.RenderWidth = 640;
        fx.Project.Settings.RenderHeight = 360;
        fx.Project.Settings.RenderFit = FitMode.IntegerScale;
        fx.Project.Settings.WindowWidth = 1920;
        fx.Project.Settings.WindowHeight = 1080;
        fx.Project.Settings.WindowMode = WindowMode.Borderless;
        Assert.True(fx.Project.SaveSettings().IsOk);

        // The scene pre-transcoded to the binary wire, as the editor's stager does.
        Dictionary<Guid, List<byte>> sceneStreams = [];
        {
            Instance? sceneInstance = fx.Project.SourceDb.GetInstance(fx.SceneId);
            Assert.NotNull(sceneInstance);
            IStream? source = sceneInstance.ReadData("scene");
            Assert.NotNull(source);
            using Scene scratch = new Scene("scratch");
            _ = scratch.AddSystem<MeshComponentManager>();
            List<byte> bytes = [];
            Assert.True(SceneTranscode.ToBinary(source, scratch, bytes, true).IsOk);
            (source as IDisposable)?.Dispose();
            Assert.True(bytes.Count > 0);
            Assert.NotEqual((byte)'<', bytes[0]);
            sceneStreams[fx.SceneId] = bytes;
        }

        // A scene file left in the staging folder by an export that failed: it was packed too.
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(distDir, ".stage-scenes")));
        File.WriteAllBytes(IoPath.Join(distDir, ".stage-scenes", "Stale.asset"), [1]);
        ExportStats stats = new ExportStats();
        Assert.True(ExportDriver.ExportProject(fx.Project, distDir, fx.Builders, false, stats,
            null, sceneStreams).IsOk);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(distDir, ".stage-scenes")));
        Assert.Equal(2, stats.Cooked);
        Assert.Equal(1, stats.ScenesStaged);
        Assert.True(stats.FilesPacked >= 3, "products plus the scene envelope and stream");

        // The dist manifest carries the defaults by guid.
        NativeFileSystem distRoot = new NativeFileSystem(distDir);
        ProjectSettings manifest = new ProjectSettings();
        Assert.True(ProjectManifest.Load(distRoot, manifest,
            ProjectLayout.DistManifestFile).IsOk);
        Assert.Equal("Scenes/Main", manifest.DefaultScene);
        Assert.Equal(fx.SceneId, manifest.DefaultSceneId);
        Assert.Equal(behaviorId, manifest.RunBehaviorId);
        Assert.Empty(manifest.McpFolders);

        // And everything else the player reads: the window, the other fonts, the GUI's sheets and
        // loading screen.
        Assert.False(manifest.WindowResizable);
        Assert.Equal([titleFontId], manifest.UiFontIds);
        Assert.Equal([sheetId], manifest.GuiStyleSheetIds);
        Assert.Equal(guiSplashId, manifest.GuiLoadingDocumentId);
        Assert.Equal(640u, manifest.RenderWidth);
        Assert.Equal(360u, manifest.RenderHeight);
        Assert.Equal(FitMode.IntegerScale, manifest.RenderFit);
        Assert.Equal(1920u, manifest.WindowWidth);
        Assert.Equal(1080u, manifest.WindowHeight);
        Assert.Equal(WindowMode.Borderless, manifest.WindowMode);

        // The pak, read as the player reads it: the scene by guid and by path, its stream binary,
        // its mesh resolving through the factory to the 2.0 cube.
        PakFileSystem pak = new PakFileSystem(
            IoPath.Join(distDir, ProjectLayout.DistContentPak));
        Assert.False(pak.Exists("Stale.asset"),
            "staging starts empty: only this export's scenes ship");
        ContentDatabase db = OpenDistPak(pak);
        Instance? packedScene = db.GetInstance(manifest.DefaultSceneId);
        Assert.NotNull(packedScene);
        Assert.Equal(fx.SceneId, packedScene.Id);
        Assert.Same(packedScene, db.GetInstanceByPath(manifest.DefaultScene));
        {
            IStream? packed = packedScene.ReadData("scene");
            Assert.NotNull(packed);
            byte[] first = new byte[1];
            Assert.Equal(1, packed.Read(first));
            Assert.NotEqual((byte)'<', first[0]);
            (packed as IDisposable)?.Dispose();
        }

        using Scene scene = new Scene();
        MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>()!;
        Assert.True(SceneStorage.LoadScene(packedScene, scene).IsOk);
        using ResourceManager resources = new ResourceManager(db);
        StaticMeshFactory staticMeshes = new StaticMeshFactory();
        SkinnedMeshFactory skinnedMeshes = new SkinnedMeshFactory();
        GeometryResources.AddFactories(resources, staticMeshes, skinnedMeshes);
        SceneResolve.ResolveSceneResources(scene, resources);
        Guid found = Guid.Empty;
        StaticMesh? mesh = null;
        meshes.ForEach((ref MeshComponent c, EntityHandle owner) =>
        {
            found = c.Mesh.Id;
            mesh = c.Mesh.Get;
        });

        Assert.Equal(fx.ReferencedMeshId, found);
        Assert.NotNull(mesh);
        Assert.True(System.Math.Abs(mesh.Bounds.Max.X - 1.0f) < 1e-4f, "the 2.0 cube");
    }

    [Fact]
    public void ExportOneStagesThePlayerSidecarsAndShaderPackBesideTheContent()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_one");
        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        preset.AdditionalFiles.Add("Project.xml");
        ExportResult result = new ExportResult();
        List<string> steps = [];
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, ExportProjectFixture.DataRootPath(), false, result,
            (step, fraction) => steps.Add(step)).IsOk, result.Refusal);
        Assert.Equal(IoPath.Join(fx.OutRoot, "host"), result.OutputDirectory);
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists(BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
            "the player staged");
        Assert.True(dist.Exists("libfoo.so"), "the sidecar staged");
        Assert.True(dist.Exists(ProjectLayout.DistContentPak));
        Assert.True(dist.Exists(ProjectLayout.DistManifestFile));
        Assert.True(dist.Exists("Project.xml"), "the additional file staged by its base name");
        Assert.True(dist.Exists("Data/Engine/Shaders/shaders.dpak"));
        Assert.True(dist.Exists("Data/.dataroot"));
        Assert.False(dist.Exists(".stage-scenes"), "the staging directory removed");
        Assert.Equal(5, result.FilesStaged);
        Assert.Equal(2, result.Content.Cooked);
        Assert.Empty(result.EngineVersionWarning);
        Assert.False(result.Pruning.Pruned);
        Assert.NotEmpty(steps);
        Assert.Equal("Done", steps[^1]);
    }

    /// Writes a player the way a publish lays one out: the executable, a library, a symbol file and
    /// the shader compiler, or refuses.
    private sealed class StandInPublisher : IPlayerPublisher
    {
        public string Refusal = string.Empty;

        public string PlayerName = string.Empty;

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("As the interface.")]
        public bool Publish(EditorProject project, ExportPreset preset, string dataRoot,
            string playerName, string outDirectory, out string refusal)
        {
            refusal = Refusal;
            PlayerName = playerName;
            if (Refusal.Length != 0)
            {
                return false;
            }

            // A browser build's publish: the site in wwwroot/, and the build's own files beside it.
            if (preset.Platform == PlayerProject.WebPlatform)
            {
                System.IO.Directory.CreateDirectory(IoPath.Join(outDirectory, "wwwroot",
                    "_framework"));
                foreach (string file in new[] { "wwwroot/index.html", "wwwroot/main.js",
                    "wwwroot/_framework/dotnet.native.wasm", "web.config" })
                {
                    File.WriteAllText(IoPath.Join(outDirectory, file), "published");
                }

                return true;
            }

            System.IO.Directory.CreateDirectory(IoPath.Join(outDirectory, "runtimes"));
            foreach (string file in new[] { playerName, "libbar.so", playerName + ".pdb",
                "libdxcompiler.so", "runtimes/extra.json" })
            {
                File.WriteAllText(IoPath.Join(outDirectory, file), "published");
            }

            return true;
        }
    }

    /// A platform whose player is published ships the publish, whatever the preset's kind or the
    /// template it names: every
    /// file it made but the shader compiler and the symbols, and nothing of the template's player.
    /// A publish that fails refuses the export before anything is written.
    [Fact]
    public void APublishedPlayerShipsInPlaceOfTheTemplatesAndARefusedOneStopsTheExport()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_published");
        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        preset.PlayerName = "Lantern";

        // A template the machine does not have: a published player needs none.
        preset.TemplateId = "no-such-template";
        string dataRoot = ExportProjectFixture.DataRootPath();

        StandInPublisher refusing = new StandInPublisher { Refusal = "the player did not build" };
        ExportResult refused = new ExportResult();
        Assert.False(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, refused, publisher: refusing).IsOk);
        Assert.Equal("the player did not build", refused.Refusal);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(fx.OutRoot, "host")),
            "refused before anything is written");

        StandInPublisher publisher = new StandInPublisher();
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, publisher: publisher).IsOk, result.Refusal);
        Assert.Equal("Lantern", publisher.PlayerName);
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists("Lantern"), "the published player");
        Assert.True(dist.Exists("libbar.so"), "its library");
        Assert.True(dist.Exists("runtimes/extra.json"), "a file in a folder of the publish");
        Assert.False(dist.Exists("Lantern.pdb"), "no symbols unless the preset asks");
        Assert.False(dist.Exists("libdxcompiler.so"), "the dist renders from the shader pack");
        Assert.False(dist.Exists("libfoo.so"), "nothing of the template's");
        Assert.False(dist.Exists(BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
            "nor its player");
        Assert.True(dist.Exists(ProjectLayout.DistContentPak));
        Assert.True(dist.Exists("Data/Engine/Shaders/shaders.dpak"));
        Assert.Contains("published", result.PlayerReason, StringComparison.Ordinal);
    }

    /// A web export publishes from any desktop: the dist is the publish's site (its page, its
    /// script, the runtime under _framework/) beside the web content, and nothing the publish made
    /// outside the site.
    [Fact]
    public void APublishedWebPlayerShipsItsSiteBesideTheWebContent()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_published_web");
        ExportPreset preset = ExportProjectFixture.HostPreset("Web", "web");
        preset.Platform = PlayerProject.WebPlatform;
        preset.TemplateId = "no-such-template";
        string dataRoot = ExportProjectFixture.DataRootPath();

        StandInPublisher publisher = new StandInPublisher();
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, publisher: publisher).IsOk, result.Refusal);
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists("index.html"), "the page");
        Assert.True(dist.Exists("main.js"), "its boot");
        Assert.True(dist.Exists("_framework/dotnet.native.wasm"), "the runtime");
        Assert.False(dist.Exists("web.config"), "nothing from outside the site");
        Assert.False(dist.Exists("wwwroot"), "the site's files at the dist's root");
        Assert.True(dist.Exists("Content-bc.pak"));
        Assert.True(dist.Exists("Content-astc.pak"));
        Assert.True(dist.Exists(ProjectLayout.DistManifestFile));
        Assert.True(dist.Exists("Data/Engine/Shaders/shaders.dpak"));
        Assert.Contains("published", result.PlayerReason, StringComparison.Ordinal);
    }

    [Fact]
    public void ExportOneWithContentOnlyStagesTheContentAndTheShaderPackNeedingNoTemplate()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_content_only");
        ExportPreset preset = ExportProjectFixture.HostPreset("Android", "android");
        preset.Platform = "Android64";

        // A content export needs none.
        TemplateRegistry noTemplates = new TemplateRegistry();
        ExportResult result = new ExportResult();
        string dataRoot = ExportProjectFixture.DataRootPath();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, noTemplates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, null, true, null, null, null, null, null,
            true).IsOk, result.Refusal);

        // What the game reads, and no player: the platform's one pak, the settings and the shader
        // pack.
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists(ProjectLayout.DistContentPak));
        Assert.True(dist.Exists(ProjectLayout.DistManifestFile));
        Assert.True(dist.Exists("Data/Engine/Shaders/shaders.dpak"));
        Assert.False(dist.Exists(BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
            "no player");
        Assert.Empty(result.PlayerReason);

        // Its content is cooked for the platform's target, beside the host's Cooked/.
        Assert.True(FileSystem.DirectoryExists(
            IoPath.Join(fx.ProjectDirectory, "Cooked-android")));

        // Without contentOnly the same preset needs a template, and there is none.
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, noTemplates, fx.Builders,
            fx.OutRoot, dataRoot, false).IsError);
    }

    [Fact]
    public void APrunedDistKeepsTheClosureDropsTheRestAndReportsBoth()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_prune");
        string dataRoot = ExportProjectFixture.DataRootPath();
        ExportPreset pruned = ExportProjectFixture.HostPreset("Pruned", "pruned");
        pruned.PruneToReachable = true;
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, pruned, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, null, true, null,
            ExportProjectFixture.Scanner).IsOk, result.Refusal);
        {
            PakFileSystem pak = new PakFileSystem(
                IoPath.Join(result.OutputDirectory, ProjectLayout.DistContentPak));
            ContentDatabase db = OpenDistPak(pak);
            Assert.NotNull(db.GetInstance(fx.SceneId));
            Assert.NotNull(db.GetInstance(fx.ReferencedMeshId));
            Assert.Null(db.GetInstance(fx.UnreferencedMeshId));
        }

        Assert.True(result.Pruning.Pruned);
        Assert.Single(result.Pruning.Roots);
        Assert.Equal(ExportRootReason.DefaultScene, result.Pruning.Roots[0].Reason);
        Assert.Equal(fx.SceneId, result.Pruning.Roots[0].Id);
        Assert.Contains("Meshes/Unreferenced", result.Pruning.Dropped);
        Assert.True(FileSystem.FileExists(
            IoPath.Join(result.OutputDirectory, "export-report.txt")),
            "the report beside the dist");

        // Not pruning ships the unreferenced mesh too, and writes no report.
        ExportPreset full = ExportProjectFixture.HostPreset("Full", "full");
        ExportResult fullResult = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, full, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, fullResult, null, true, null,
            ExportProjectFixture.Scanner).IsOk, fullResult.Refusal);
        {
            PakFileSystem pak = new PakFileSystem(
                IoPath.Join(fullResult.OutputDirectory, ProjectLayout.DistContentPak));
            ContentDatabase db = OpenDistPak(pak);
            Assert.NotNull(db.GetInstance(fx.ReferencedMeshId));
            Assert.NotNull(db.GetInstance(fx.UnreferencedMeshId));
        }

        Assert.False(fullResult.Pruning.Pruned);
        Assert.False(FileSystem.FileExists(
            IoPath.Join(fullResult.OutputDirectory, "export-report.txt")));

        // Pruning requested with no scanner and no precomputed set exports everything, with a
        // warning.
        ExportPreset blind = ExportProjectFixture.HostPreset("Blind", "blind");
        blind.PruneToReachable = true;
        ExportResult blindResult = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, blind, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, blindResult).IsOk, blindResult.Refusal);
        Assert.False(blindResult.Pruning.Pruned);
    }

    [Fact]
    public void CollectExportRootsSeedsTheManifestFlagsAndGroupMembersDeduped()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_roots");
        _ = fx.Project.ExportRoots.SetInstance(fx.UnreferencedMeshId, true);

        // Also the default scene: deduped.
        _ = fx.Project.ExportRoots.SetInstance(fx.SceneId, true);
        _ = fx.Project.ExportRoots.SetGroup("Meshes", true);
        List<ExportRoot> roots = [];
        ExportDriver.CollectExportRoots(fx.Project, null, "Linux64", roots);
        Assert.Equal(3, roots.Count);
        Assert.Equal(fx.SceneId, roots[0].Id);
        Assert.Equal(ExportRootReason.DefaultScene, roots[0].Reason);
        Assert.Equal("Scenes/Main", roots[0].Name);
        Assert.Equal(fx.UnreferencedMeshId, roots[1].Id);
        Assert.Equal(ExportRootReason.Flag, roots[1].Reason);
        Assert.Equal(fx.ReferencedMeshId, roots[2].Id);
        Assert.Equal(ExportRootReason.Group, roots[2].Reason);

        // The closure from the seeds through the scanner.
        List<ExportRoot> seeds = [new ExportRoot { Id = fx.SceneId }];
        List<Guid> reachable = [];
        ExportDriver.ExpandReachableRoots(fx.Project, seeds, ExportProjectFixture.Scanner,
            reachable);
        Assert.Equal([fx.SceneId, fx.ReferencedMeshId], reachable);

        // A group subtree enumerates, not its siblings.
        List<Guid> members = [];
        ExportRootsFile.CollectGroupInstances(fx.Project.SourceDb, "Meshes", members);
        Assert.Equal(2, members.Count);
        Assert.DoesNotContain(fx.SceneId, members);
        members.Clear();
        ExportRootsFile.CollectGroupInstances(fx.Project.SourceDb, "NoSuchGroup", members);
        Assert.Empty(members);
    }

    /// An asset only a plugin's settings name is a root when the export has the plugin loaded and
    /// the project enables it on the export's platform, so a pruned dist carries it.
    [Fact]
    public void CollectExportRootsSeedsTheAssetsALoadedPluginsSettingsName()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_roots_plugin");
        EnabledPlugin entry = new EnabledPlugin { Id = "chime" };
        entry.Platforms.Add("Linux64");
        fx.Project.Settings.Plugins.Add(entry);

        PluginManifest manifest = new PluginManifest
        {
            Id = "chime",
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        foreach (string platform in new[] { "Linux64", "Web" })
        {
            manifest.Platforms.Add(new PluginPlatform { Platform = platform });
        }

        ChimePart chime = new ChimePart();
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Export, "0.1.0", "Linux64");
        Assert.True(host.AddLinked(manifest.Write().Value, new PluginPart[] { chime }).IsOk);
        host.Load(fx.Project.Settings.Plugins, new PluginLoadReport());
        Assert.NotNull(chime.Settings);
        chime.Settings!.ToneId = fx.UnreferencedMeshId;

        List<ExportRoot> roots = [];
        ExportDriver.CollectExportRoots(fx.Project, host, "Linux64", roots);
        bool seeded = false;
        foreach (ExportRoot root in roots)
        {
            seeded |= (root.Id == fx.UnreferencedMeshId)
                && (root.Reason == ExportRootReason.ManifestDefault);
        }

        Assert.True(seeded, "the asset the plugin's setting names");

        // Not on a platform the project does not enable the plugin on, nor without a host.
        foreach (string other in new[] { "Web", "Linux64" })
        {
            roots.Clear();
            ExportDriver.CollectExportRoots(fx.Project, (other == "Web") ? host : null, other,
                roots);
            foreach (ExportRoot root in roots)
            {
                Assert.True(root.Id != fx.UnreferencedMeshId, other);
            }
        }

        host.Unload();
    }

    /// The engine GUI's sheets and its loading screen are the manifest's too: an export carries what
    /// they name, as it does the UI's fonts and loading screen.
    [Fact]
    public void CollectExportRootsSeedsTheGuisSheetsAndItsLoadingScreen()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_gui_roots");
        fx.Project.Settings.GuiStyleSheetIds.Add(fx.UnreferencedMeshId);
        fx.Project.Settings.GuiLoadingDocumentId = fx.ReferencedMeshId;
        List<ExportRoot> roots = [];
        ExportDriver.CollectExportRoots(fx.Project, null, "Linux64", roots);
        Assert.Equal(3, roots.Count);
        Assert.Equal(fx.UnreferencedMeshId, roots[1].Id);
        Assert.Equal(ExportRootReason.ManifestDefault, roots[1].Reason);
        Assert.Equal(fx.ReferencedMeshId, roots[2].Id);
        Assert.Equal(ExportRootReason.ManifestDefault, roots[2].Reason);
    }

    /// The quality levels are the manifest's: no scene names them, so a pruned export keeps them as
    /// seeds, the default once.
    [Fact]
    public void CollectExportRootsSeedsTheQualityLevels()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_quality_roots");
        fx.Project.Settings.QualityLevelIds.Add(fx.UnreferencedMeshId);
        fx.Project.Settings.QualityLevelIds.Add(fx.ReferencedMeshId);
        fx.Project.Settings.DefaultQualityId = fx.ReferencedMeshId;
        List<ExportRoot> roots = [];
        ExportDriver.CollectExportRoots(fx.Project, null, "Linux64", roots);
        Assert.Equal(3, roots.Count);
        Assert.Equal(fx.UnreferencedMeshId, roots[1].Id);
        Assert.Equal(ExportRootReason.ManifestDefault, roots[1].Reason);
        Assert.Equal(fx.ReferencedMeshId, roots[2].Id);
        Assert.Equal(ExportRootReason.ManifestDefault, roots[2].Reason);
    }

    [Fact]
    public void VariantsForPlatformDesktopSinglePakWebBcAndAstcSiblings()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_variants");
        List<ContentVariant> desktop = [];
        ExportDriver.VariantsForPlatform(fx.Project, "Linux64", desktop);
        Assert.Single(desktop);
        Assert.Empty(desktop[0].Key);
        Assert.Equal("Content.pak", desktop[0].PakName);
        Assert.Equal(IoPath.Join(fx.ProjectDirectory, ProjectLayout.CookedDir),
            desktop[0].CookedDir);

        List<ContentVariant> web = [];
        ExportDriver.VariantsForPlatform(fx.Project, "Web", web);
        Assert.Equal(2, web.Count);
        Assert.Equal("bc", web[0].Key);
        Assert.Equal("Content-bc.pak", web[0].PakName);
        Assert.EndsWith("Cooked-web-bc", web[0].CookedDir, StringComparison.Ordinal);
        Assert.Equal("astc", web[1].Key);
        Assert.Equal("Content-astc.pak", web[1].PakName);
        Assert.EndsWith("Cooked-web-astc", web[1].CookedDir, StringComparison.Ordinal);
        Assert.Equal("web-bc", web[0].TargetId);
        Assert.Equal("web-astc", web[1].TargetId);

        // Android: one Content.pak, cooked for the "android" target (ASTC) into a sibling
        // Cooked-android/.
        List<ContentVariant> android = [];
        ExportDriver.VariantsForPlatform(fx.Project, "Android64", android);
        Assert.Single(android);
        Assert.Equal("android", android[0].Key);
        Assert.Equal("Content.pak", android[0].PakName);
        Assert.EndsWith("Cooked-android", android[0].CookedDir, StringComparison.Ordinal);
        Assert.Equal("android", android[0].TargetId);
        Assert.True(CookTarget.For("android").Astc);
        Assert.False(CookTarget.For("android").Bc);
    }

    [Fact]
    public void AForeignEngineVersionWarnsButExportsAndSymbolsStageOnlyWhenOptedIn()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_foreign");
        string dataRoot = ExportProjectFixture.DataRootPath();

        // An imported template for the host platform, another engine, with a symbol file.
        string templatesRoot = IoPath.Join(fx.OutRoot, "templates");
        string bundle = IoPath.Join(templatesRoot, "diligent-old");
        Assert.True(System.IO.Directory.CreateDirectory(bundle).Exists);
        ExportTemplate template = new ExportTemplate
        {
            Id = "diligent-old",
            Platform = BuildLayout.HostPlatformName,
            Config = BuildLayout.BuildConfigName,
            EngineVersion = "0.0.1",
            PlayerBinary = "OldPlayer",
        };
        template.Sidecars.Add("libold.so");
        template.Symbols.Add("OldPlayer.dbg");
        Assert.True(ExportTemplates.SaveManifest(new NativeFileSystem(bundle), template).IsOk);
        foreach (string name in (string[])["OldPlayer", "libold.so", "OldPlayer.dbg"])
        {
            File.WriteAllText(IoPath.Join(bundle, name), "x\n");
        }

        fx.Templates.Refresh(templatesRoot, fx.ToolDirectory);

        ExportPreset stripped = ExportProjectFixture.HostPreset("Stripped", "stripped");
        stripped.TemplateId = "diligent-old";
        stripped.PlayerName = "MyGame";
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, stripped, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result).IsOk, result.Refusal);
        Assert.Contains("0.0.1", result.EngineVersionWarning, StringComparison.Ordinal);
        Assert.Contains(EngineVersion.Version, result.EngineVersionWarning,
            StringComparison.Ordinal);
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        // The platform's spelling of it: a Windows target gets .exe, which is what the Beef's
        // Linux-only run never saw.
        Assert.True(dist.Exists(ExportStaging.PlayerOutputName(stripped.Platform, "MyGame",
            "OldPlayer")), "the preset's player name");
        Assert.True(dist.Exists("libold.so"));
        Assert.False(dist.Exists("OldPlayer.dbg"), "sidecars yes, symbols no");

        ExportPreset withSymbols = ExportProjectFixture.HostPreset("Symbols", "symbols");
        withSymbols.TemplateId = "diligent-old";
        withSymbols.StageSymbols = true;
        ExportResult symbolResult = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, withSymbols, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, symbolResult).IsOk, symbolResult.Refusal);
        Assert.True(FileSystem.FileExists(
            IoPath.Join(symbolResult.OutputDirectory, "OldPlayer.dbg")));

        // No template for the platform: refused before anything is written.
        ExportPreset nowhere = ExportProjectFixture.HostPreset("Nowhere", "nowhere");
        nowhere.Platform = "Nonexistent64";
        Assert.Equal(ErrorCode.NotFound, ExportDriver.ExportOne(fx.Project, nowhere,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false).Error);
    }

    /// A project with a package of its own exports natively, shipping its own player: the project's
    /// build for the preset's config, newer than every file of its packages, the template giving the
    /// rest. A template export of it is refused and told to export natively. Never built, or older
    /// than a package's file, the export is refused before anything is written: Build Project first.
    [Fact]
    public void AProjectWithAPackageShipsItsOwnBuildsPlayerOrIsRefused()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_own_player");
        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        string dataRoot = ExportProjectFixture.DataRootPath();
        fx.Project.Settings.Plugins.Add(new EnabledPlugin
        {
            Id = "export",
            Path = "Plugins/Export",
        });
        string source = IoPath.Join(fx.ProjectDirectory, "Plugins", "Export", "Plugin.xml");
        Assert.True(System.IO.Directory.CreateDirectory(
            IoPath.Join(fx.ProjectDirectory, "Plugins", "Export")).Exists);
        PluginManifest package = new PluginManifest
        {
            Id = "export",
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        package.Platforms.Add(new PluginPlatform { Platform = BuildLayout.HostPlatformName });
        Assert.True(package.Write().TryGetValue(out string? manifest));
        File.WriteAllText(source, manifest!);

        // A template export never ships the game's own player: refused, and told to export natively
        // (it used to switch to the project's player unasked).
        ExportResult template = new ExportResult();
        Assert.Equal(ErrorCode.InvalidArgument, ExportDriver.ExportOne(fx.Project, preset,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false, template).Error);
        Assert.Contains("needs its own player", template.Refusal, StringComparison.Ordinal);
        Assert.Contains("make 'Host' a native export", template.Refusal,
            StringComparison.Ordinal);
        preset.Kind = ExportKind.Native;

        ExportResult never = new ExportResult();
        Assert.Equal(ErrorCode.NotFound, ExportDriver.ExportOne(fx.Project, preset, fx.Templates,
            fx.Builders, fx.OutRoot, dataRoot, false, never).Error);
        Assert.Contains("Build Project first", never.Refusal, StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(fx.OutRoot, "host")),
            "refused before anything is written");

        // Past the file system's timestamp step, so the player is newer than the package.
        System.Threading.Thread.Sleep(50);
        string player = ProjectBuild.ExecutablePath(fx.ProjectDirectory, "Export", false,
            "ShippingRelease");
        const string Built = "#!own\n";
        string? buildDir = IoPath.GetDirectoryName(player);
        Assert.False(string.IsNullOrEmpty(buildDir));
        Assert.True(System.IO.Directory.CreateDirectory(buildDir!).Exists);
        File.WriteAllText(player, Built);
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result).IsOk, result.Refusal);
        Assert.Equal(Built, File.ReadAllText(IoPath.Join(result.OutputDirectory,
            BuildLayout.ExecutableName(BuildLayout.PlayerBaseName))));
        Assert.True(FileSystem.FileExists(IoPath.Join(result.OutputDirectory, "libfoo.so")),
            "the template's sidecars still");
        Assert.Contains("own package 'export'", result.PlayerReason, StringComparison.Ordinal);

        System.Threading.Thread.Sleep(50);
        File.WriteAllText(source, manifest!);
        Assert.Equal(ErrorCode.InvalidArgument, ExportDriver.ExportOne(fx.Project, preset,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false).Error);
    }

    /// The template's player runs a dist when the template carries every plugin the project enables
    /// on the preset's platform at a version at least its manifest's, their deploy files beside it;
    /// otherwise the export is refused before anything is written, naming why: a plugin the template
    /// lacks or carries older, one enabled where it is not supported. A plugin not enabled on the
    /// platform asks nothing.
    [Fact]
    public void ATemplateCarryingTheProjectsPluginsRunsItsDistAndOneLackingThemIsRefused()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_plugins");
        string dataRoot = ExportProjectFixture.DataRootPath();
        string templatesRoot = IoPath.Join(fx.ToolDirectory, "templates");
        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        preset.TemplateId = "meter-template";
        EnabledPlugin entry = new EnabledPlugin { Id = "meter" };
        fx.Project.Settings.Plugins.Add(entry);

        MeterTemplate(templatesRoot, "1.2.0", "1.0.0");
        fx.Templates.Refresh(templatesRoot, fx.ToolDirectory);
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result).IsOk, result.Refusal);
        Assert.Contains("carries every plugin", result.PlayerReason, StringComparison.Ordinal);
        Assert.True(FileSystem.FileExists(
            IoPath.Join(result.OutputDirectory, "libmeter.so")),
            "its deploy file beside the player");

        // Older than the plugin's manifest.
        MeterTemplate(templatesRoot, "0.9.0", "1.0.0");
        fx.Templates.Refresh(templatesRoot, fx.ToolDirectory);
        ExportResult older = new ExportResult();
        Assert.Equal(ErrorCode.InvalidArgument, ExportDriver.ExportOne(fx.Project, preset,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false, older).Error);
        Assert.Contains("carries plugin 'meter' 0.9.0, older than 1.0.0", older.Refusal,
            StringComparison.Ordinal);

        // Enabled here, which the plugin does not support.
        MeterTemplate(templatesRoot, "1.0.0", "1.0.0", false);
        fx.Templates.Refresh(templatesRoot, fx.ToolDirectory);
        entry.Platforms.Add(BuildLayout.HostPlatformName);
        ExportResult unsupported = new ExportResult();
        Assert.Equal(ErrorCode.InvalidArgument, ExportDriver.ExportOne(fx.Project, preset,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false, unsupported).Error);
        Assert.Contains("which it does not support", unsupported.Refusal,
            StringComparison.Ordinal);

        // Not enabled on this platform: nothing asked, nothing deployed.
        entry.Platforms.Clear();
        entry.Platforms.Add("Web");
        ExportResult elsewhere = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, elsewhere).IsOk, elsewhere.Refusal);

        // A template that does not carry it.
        entry.Platforms.Clear();
        preset.TemplateId = string.Empty;
        fx.Templates.Refresh(string.Empty, fx.ToolDirectory);
        ExportResult lacking = new ExportResult();
        Assert.Equal(ErrorCode.InvalidArgument, ExportDriver.ExportOne(fx.Project, preset,
            fx.Templates, fx.Builders, fx.OutRoot, dataRoot, false, lacking).Error);
        Assert.Contains("plugin 'meter'", lacking.Refusal, StringComparison.Ordinal);
    }

    /// A plugin's export hooks run over the staged dist, in order, the dist there to read; one that
    /// fails fails the export with its name and reason.
    [Fact]
    public void ThePluginsExportHooksRunOverTheStagedDistAndAFailureFailsTheExport()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_hooks");
        string dataRoot = ExportProjectFixture.DataRootPath();
        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        ExportPluginServices hooks = new ExportPluginServices();
        string seen = string.Empty;
        Assert.True(hooks.AddHook("probe", (ExportHookContext context, out string why) =>
        {
            why = string.Empty;
            seen = context.OutputDirectory;
            return FileSystem.FileExists(
                IoPath.Join(context.OutputDirectory, ProjectLayout.DistContentPak));
        }));

        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, null, true, null, null, null, hooks).IsOk,
            result.Refusal);
        Assert.Equal(result.OutputDirectory, seen);
        Assert.False(hooks.AddHook("none", null!));
        Assert.True(hooks.AddHook("refuser", (ExportHookContext context, out string why) =>
        {
            why = "no signing key";
            return false;
        }));

        ExportResult failed = new ExportResult();
        Assert.Equal(ErrorCode.Internal, ExportDriver.ExportOne(fx.Project, preset, fx.Templates,
            fx.Builders, fx.OutRoot, dataRoot, false, failed, null, true, null, null, null,
            hooks).Error);
        Assert.Equal("export hook refuser: no signing key", failed.Refusal);
    }

    /// A Tooling part's hooks leave with its plugin: the service records them against the part's
    /// load, and the host's unload reverses them.
    [Fact]
    public void APluginsExportHooksLeaveWithIt()
    {
        ExportPluginServices hooks = new ExportPluginServices();
        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Export,
            EngineVersion.Version);
        Assert.True(hooks.Attach(host));
        PluginManifest manifest = new PluginManifest
        {
            Id = "hooked",
            Version = "1.0.0",
            EngineVersion = EngineVersion.Version,
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Tooling" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        Assert.True(host.AddLinked(xml!, [new HookingPart()]).IsOk);
        host.Load(["hooked"], new PluginLoadReport());
        Assert.Equal(1, hooks.Count);
        host.Unload();
        Assert.Equal(0, hooks.Count);
    }

    [Fact]
    public void ExportAllRunsEveryPresetAndFailsWhenOneDoes()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_all");
        string dataRoot = ExportProjectFixture.DataRootPath();
        List<ExportPreset> presets =
        [
            ExportProjectFixture.HostPreset("A", "a"),
            ExportProjectFixture.HostPreset("B", "b"),
        ];
        List<string> steps = [];
        Assert.True(ExportDriver.ExportAll(fx.Project, presets, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, (step, fraction) => steps.Add(step)).IsOk);
        Assert.True(FileSystem.DirectoryExists(IoPath.Join(fx.OutRoot, "a")));
        Assert.True(FileSystem.DirectoryExists(IoPath.Join(fx.OutRoot, "b")));
        Assert.StartsWith("A: ", steps[0], StringComparison.Ordinal);
        ExportPreset broken = ExportProjectFixture.HostPreset("C", "c");
        broken.Platform = "Nonexistent64";
        presets.Add(broken);
        Assert.True(ExportDriver.ExportAll(fx.Project, presets, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false).IsError);
    }

    [Fact]
    public void TheNamesAreTargetPlatformAwareAndFilesystemSafe()
    {
        Assert.Equal("Diligent.Player.Desktop.exe",
            ExportStaging.PlayerOutputName("Win64", string.Empty,
                "Diligent.Player.Desktop.exe"));
        Assert.Equal("MyGame.exe",
            ExportStaging.PlayerOutputName("Win64", "MyGame", "Player.exe"));
        Assert.Equal("MyGame", ExportStaging.PlayerOutputName("Linux64", "MyGame", "Player"));

        // The web player is its page: a renamed one keeps .html, or the browser downloads it.
        Assert.Equal("SkyHopper.html", ExportStaging.PlayerOutputName("Web", "SkyHopper",
            "Diligent.Player.Web.html"));
        Assert.Equal("SkyHopper.html", ExportStaging.PlayerOutputName("Web", "SkyHopper.html",
            "Diligent.Player.Web.html"));
        Assert.Equal("Diligent.Player.Web.html",
            ExportStaging.PlayerOutputName("Web", string.Empty,
                "Diligent.Player.Web.html"));
        Assert.Equal("My-Game--v2-", ExportStaging.SanitizeName("My Game: v2!"));
        Assert.Equal("export", ExportStaging.SanitizeName(string.Empty));
        Assert.True(ExportStaging.IsDxcRuntimeLib("libdxcompiler.so"));
        Assert.True(ExportStaging.IsDxcRuntimeLib("dxil.dll"));
        Assert.False(ExportStaging.IsDxcRuntimeLib("SDL3.dll"));

        List<CookedShaderFormat> formats = [];
        ExportStaging.FormatsForPlatform("Web", formats);
        Assert.Equal([CookedShaderFormat.Wgsl], formats);
        formats.Clear();
        ExportStaging.FormatsForPlatform("Win64", formats);
        Assert.Equal([CookedShaderFormat.SpirV, CookedShaderFormat.Dxil], formats);
        formats.Clear();
        ExportStaging.FormatsForPlatform("Linux64", formats);
        Assert.Equal([CookedShaderFormat.SpirV], formats);
    }

    [Fact]
    public void PrecomputedReachableRootsPruneLikeAnInlineScanner()
    {
        // The editor's main thread path: the scan happens up front and the background export job
        // takes the set, no live scanner.
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_precomputed");
        string dataRoot = ExportProjectFixture.DataRootPath();
        List<ExportRoot> seeds = [];
        ExportDriver.CollectExportRoots(fx.Project, null, "Linux64", seeds);
        List<Guid> reachable = [];
        ExportDriver.ExpandReachableRoots(fx.Project, seeds, ExportProjectFixture.Scanner,
            reachable);
        Assert.True(reachable.Count >= 2, "the scene and its mesh at least");
        ExportPreset preset = ExportProjectFixture.HostPreset("Pruned", "pruned");
        preset.PruneToReachable = true;
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, null, true, null, null, reachable).IsOk,
            result.Refusal);
        PakFileSystem pak = new PakFileSystem(
            IoPath.Join(result.OutputDirectory, ProjectLayout.DistContentPak));
        ContentDatabase db = OpenDistPak(pak);
        Assert.NotNull(db.GetInstance(fx.SceneId));
        Assert.NotNull(db.GetInstance(fx.ReferencedMeshId));
        Assert.Null(db.GetInstance(fx.UnreferencedMeshId));
        Assert.True(result.Pruning.Pruned);
    }

    [Fact]
    public void PruningKeepsASceneToPrefabToAssetChain()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_prefab_chain");
        string dataRoot = ExportProjectFixture.DataRootPath();

        // A prefab whose body carries a mesh of its own, spawned into the scene.
        Guid meshInPrefab = ExportProjectFixture.AuthorMesh(
            fx.Project.SourceDb.RootGroup.GetGroup("Meshes")!, "InPrefab");
        Group? prefabs = fx.Project.SourceDb.RootGroup.CreateGroup("Prefabs");
        Assert.NotNull(prefabs);
        Instance? prefabInstance = prefabs.CreateInstance("Barrel",
            McpDocumentNames.PrefabDocumentName);
        Assert.NotNull(prefabInstance);
        {
            PrefabDocument doc = new PrefabDocument { Name = "Barrel" };
            Assert.True(prefabInstance.WriteObject(doc).IsOk);
            using Scene author = new Scene("Barrel");
            _ = author.AddSystem<MeshComponentManager>();
            EntityHandle e = author.CreateEntity("Body");
            author.GetSystem<MeshComponentManager>()!.Add(e).Mesh.SetId(meshInPrefab);
            Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
            Assert.True(PrefabCapture.Capture(author, e, payload).IsOk);
            Assert.True(prefabInstance.WriteData("scene", payload.Bytes,
                StreamEncoding.Text).IsOk);
        }

        {
            Instance? sceneInstance = fx.Project.SourceDb.GetInstance(fx.SceneId);
            Assert.NotNull(sceneInstance);
            using Scene scene = new Scene("Main");
            _ = scene.AddSystem<MeshComponentManager>();
            IStream? payload = prefabInstance.ReadData("scene");
            Assert.NotNull(payload);
            EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, prefabInstance.Id);
            (payload as IDisposable)?.Dispose();
            Assert.True(spawned.IsAssigned);
            Assert.Equal(1, scene.PrefabInstanceCount);
            Assert.True(SceneStorage.SaveScene(scene, sceneInstance).IsOk);
        }

        ExportPreset preset = ExportProjectFixture.HostPreset("Pruned", "pruned");
        preset.PruneToReachable = true;
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, dataRoot, false, result, null, true, null,
            ExportProjectFixture.Scanner).IsOk, result.Refusal);
        PakFileSystem pak = new PakFileSystem(
            IoPath.Join(result.OutputDirectory, ProjectLayout.DistContentPak));
        ContentDatabase db = OpenDistPak(pak);
        Assert.NotNull(db.GetInstance(fx.SceneId));
        Assert.NotNull(db.GetInstance(prefabInstance.Id));
        Assert.NotNull(db.GetInstance(meshInPrefab));
        Assert.Null(db.GetInstance(fx.UnreferencedMeshId));
    }

    [Fact]
    public void TheDesktopPakIsByteIdenticalWithASiblingTargetDatabasePresent()
    {
        // A materialised per target database, Cooked-web-astc/, is a SIBLING of Cooked/: the
        // desktop pack must never walk into it.
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_byteident");
        string distA = IoPath.Join(fx.OutRoot, "a");
        string distB = IoPath.Join(fx.OutRoot, "b");
        Assert.True(ExportDriver.ExportProject(fx.Project, distA, fx.Builders, false).IsOk);
        string sibling = IoPath.Join(fx.ProjectDirectory, "Cooked-web-astc");
        Assert.True(FileSystem.CreateDirectory(sibling));
        File.WriteAllText(IoPath.Join(sibling, "junk.rasset"), "NOT DESKTOP CONTENT");
        Assert.True(ExportDriver.ExportProject(fx.Project, distB, fx.Builders, false).IsOk);
        byte[] a = File.ReadAllBytes(IoPath.Join(distA, ProjectLayout.DistContentPak));
        byte[] b = File.ReadAllBytes(IoPath.Join(distB, ProjectLayout.DistContentPak));
        Assert.NotEmpty(a);
        Assert.Equal(a, b);
    }

    /// A preset's own render resolution replaces the project's in its dist, and leaves the window it
    /// does not override as the project had it.
    [Fact]
    public void APresetsDisplayOverridesTheProjectsInItsDist()
    {
        using Scratch scratch = new Scratch("scratch_export_display");
        string dir = scratch.Path;
        Assert.True(FileSystem.CreateDirectory(dir));
        NativeFileSystem root = new NativeFileSystem(dir);
        {
            ProjectSettings project = new ProjectSettings
            {
                RenderWidth = 1280,
                RenderHeight = 720,
                WindowWidth = 1600,
                WindowHeight = 900,
            };
            Assert.True(ProjectManifest.Save(root, project,
                ProjectLayout.DistManifestFile).IsOk);
        }

        ExportPreset preset = new ExportPreset();
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, preset).IsOk);
        preset.OverridesRender = true;
        preset.RenderWidth = 1280;
        preset.RenderHeight = 800;
        preset.RenderFit = FitMode.Crop;

        // Not overridden, so not applied.
        preset.WindowMode = WindowMode.Fullscreen;
        preset.PresentMode = WindowPresentMode.Immediate;
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, preset).IsOk);

        ProjectSettings dist = new ProjectSettings();
        Assert.True(ProjectManifest.Load(root, dist, ProjectLayout.DistManifestFile).IsOk);
        Assert.Equal(1280u, dist.RenderWidth);
        Assert.Equal(800u, dist.RenderHeight);
        Assert.Equal(FitMode.Crop, dist.RenderFit);
        Assert.Equal(1600u, dist.WindowWidth);
        Assert.Equal(900u, dist.WindowHeight);
        Assert.Equal(WindowMode.Windowed, dist.WindowMode);
        Assert.Equal(ScreenOrientation.Any, dist.Orientation);
        Assert.Equal(WindowPresentMode.Vsync, dist.PresentMode);

        // And the orientation: a phone-facing preset holds the game landscape.
        preset.OverridesRender = false;
        preset.OverridesOrientation = true;
        preset.Orientation = ScreenOrientation.Landscape;
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, preset).IsOk);
        ProjectSettings turned = new ProjectSettings();
        Assert.True(ProjectManifest.Load(root, turned, ProjectLayout.DistManifestFile).IsOk);
        Assert.Equal(ScreenOrientation.Landscape, turned.Orientation);
        Assert.Equal(800u, turned.RenderHeight);

        // A handheld's own window, uncapped: its present mode with it.
        preset.OverridesOrientation = false;
        preset.OverridesWindow = true;
        preset.WindowMode = WindowMode.Windowed;
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, preset).IsOk);
        ProjectSettings handheld = new ProjectSettings();
        Assert.True(ProjectManifest.Load(root, handheld, ProjectLayout.DistManifestFile).IsOk);
        Assert.Equal(WindowPresentMode.Immediate, handheld.PresentMode);
    }

    /// A preset's quality level becomes the dist's default, the level its player starts at; it must
    /// be one of the project's levels, or the export refuses it.
    [Fact]
    public void APresetsQualityLevelIsTheDistsDefaultWhenTheProjectListsIt()
    {
        using Scratch scratch = new Scratch("scratch_export_preset_quality");
        string dir = scratch.Path;
        Assert.True(FileSystem.CreateDirectory(dir));
        NativeFileSystem root = new NativeFileSystem(dir);
        Guid low = Guid.NewGuid();
        Guid high = Guid.NewGuid();
        ProjectSettings project = new ProjectSettings();
        project.QualityLevelIds.Add(low);
        project.QualityLevelIds.Add(high);
        project.DefaultQualityId = high;

        void WriteDist() =>
            Assert.True(ProjectManifest.Save(root, project,
                ProjectLayout.DistManifestFile).IsOk);

        ProjectSettings ReadDist()
        {
            ProjectSettings dist = new ProjectSettings();
            Assert.True(ProjectManifest.Load(root, dist, ProjectLayout.DistManifestFile).IsOk);
            return dist;
        }

        // No level of its own: the project's default ships.
        WriteDist();
        ExportPreset desktop = new ExportPreset { Name = "Desktop" };
        ExportDriver.PresetQualityRefusal(project, desktop, out string refusal);
        Assert.Empty(refusal);
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, desktop).IsOk);
        Assert.Equal(high, ReadDist().DefaultQualityId);

        // A phone's own level: the dist starts there, with the project's list unchanged.
        ExportPreset phone = new ExportPreset { Name = "Phone", QualityLevelId = low };
        ExportDriver.PresetQualityRefusal(project, phone, out refusal);
        Assert.Empty(refusal);
        Assert.True(ExportDriver.ApplyPresetOverrides(dir, phone).IsOk);
        {
            ProjectSettings dist = ReadDist();
            Assert.Equal(low, dist.DefaultQualityId);
            Assert.Equal(2, dist.QualityLevelIds.Count);
        }

        // A level the project does not list is refused, and the dist is left as it was.
        WriteDist();
        ExportPreset stray = new ExportPreset { Name = "Stray", QualityLevelId = Guid.NewGuid() };
        ExportDriver.PresetQualityRefusal(project, stray, out refusal);
        Assert.Contains("Stray", refusal, StringComparison.Ordinal);
        Assert.Equal(ErrorCode.InvalidArgument,
            ExportDriver.ApplyPresetOverrides(dir, stray).Error);
        Assert.Equal(high, ReadDist().DefaultQualityId);

        // The level round-trips through export_presets.xml.
        ExportPresetSet written = new ExportPresetSet();
        ExportPreset saved = new ExportPreset();
        phone.CopyTo(saved);
        written.Presets.Add(saved);
        Assert.True(ExportPresetsFile.Save(root, written).IsOk);
        ExportPresetSet loaded = new ExportPresetSet();
        Assert.True(ExportPresetsFile.Load(root, loaded).IsOk);
        Assert.Single(loaded.Presets);
        Assert.Equal(low, loaded.Presets[0].QualityLevelId);
    }

    [Fact]
    public void CollectSceneStreamsKeysWhatTheStagerAcceptsWalkingNestedGroups()
    {
        using Scratch scratch = new Scratch("scratch_scene_streams");
        // No language and no plugin: the fake template has none.
        Assert.True(EditorProject.Create(scratch.Path, "Streams", [], []).IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);
        Group root = project.SourceDb.RootGroup;
        Instance? top = root.CreateInstance("Top", McpDocumentNames.SceneDocumentName);
        Group? nested = root.CreateGroup("nested");
        Assert.NotNull(top);
        Assert.NotNull(nested);
        Instance? deep = nested.CreateInstance("Deep", McpDocumentNames.SceneDocumentName);
        Assert.NotNull(deep);
        _ = nested.CreateInstance("NotAScene", McpDocumentNames.SceneDocumentName);

        // The stager decides: anything named "NotAScene" is declined and stays out of the map.
        Dictionary<Guid, List<byte>> streams = [];
        ExportDriver.CollectSceneStreams(root, (instance, outBytes) =>
        {
            if (instance.Name == "NotAScene")
            {
                return false;
            }

            outBytes.Add((byte)instance.Name.Length);
            return true;
        }, streams);

        Assert.Equal(2, streams.Count);
        Assert.True(streams.ContainsKey(top.Id));
        Assert.True(streams.ContainsKey(deep.Id));
        Assert.Single(streams[deep.Id]);
    }

    [Fact]
    public void APrunedOrStrippedAssetsFilesAreItsOwnNeverADottedNeighbours()
    {
        HashSet<string> paths = ["Models/Rock"];
        Assert.True(ExportStaging.FileOwnerReachable("Models/Rock.rasset", paths));
        Assert.True(ExportStaging.FileOwnerReachable("Models/Rock.geometry.bin", paths));

        // "Rock.2" is another asset: reaching (or stripping) "Rock" says nothing about it.
        Assert.False(ExportStaging.FileOwnerReachable("Models/Rock.2.rasset", paths));
        Assert.False(ExportStaging.FileOwnerReachable("Models/Rock.2.geometry.bin", paths));
        Assert.False(ExportStaging.FileOwnerReachable("Models/RockBig.rasset", paths));
        Assert.False(ExportStaging.FileOwnerReachable("Models/Rock.notes.txt", paths));
    }

    /// An asset the game uses whose source does not read stops the export, whether it cooks or only
    /// plans (the editor cooks before its export job, which only plans).
    [Fact]
    public void AnAssetTheGameUsesWhoseSourceDoesNotReadStopsTheExport()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_unreadable");
        Guid bad = ExportProjectFixture.AuthorMesh(
            fx.Project.SourceDb.RootGroup.GetGroup("Meshes")!, "Bad");
        Instance? instance = fx.Project.SourceDb.GetInstance(bad);
        Assert.NotNull(instance);
        Assert.True(fx.Project.SourceDb.Mount is IWritableFileSystem);
        Assert.True(((IWritableFileSystem)fx.Project.SourceDb.Mount).Save(
            instance.EnvelopePath(), Encoding.UTF8.GetBytes("<this is not a mesh")).IsOk);

        ExportStats stats = new ExportStats();
        List<Guid> reachable = [];
        Assert.True(ExportDriver.CookReachable(fx.Project, fx.Builders, [fx.ReferencedMeshId],
            true, false, stats, reachable).IsOk);
        Assert.True(ExportDriver.CookReachable(fx.Project, fx.Builders, [bad], true, false, stats,
            reachable).IsError);
        Assert.True(ExportDriver.CookReachable(fx.Project, fx.Builders, [bad], false, false,
            stats, reachable).IsError);
    }

    /// A plugin's content ships only where the game reaches it, whether or not the preset prunes:
    /// the project's scene refers to the plugin's glass, so it ships and the plugin's spare does
    /// not, until it is flagged Always Export; with the plugin off nothing of it ships, the
    /// reference kept as written.
    [Fact]
    public void APluginsContentShipsWhereTheProjectsReachesItOrItIsFlaggedAndNotWhenThePluginIsOff()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_export_plugin_content");
        string dataRoot = ExportProjectFixture.DataRootPath();
        Assert.True(FileSystem.CreateDirectory(
            IoPath.Join(fx.ProjectDirectory, "Plugins/Lamp/Content")));
        fx.Project.Settings.EnablePlugin("lamp").Path = "Plugins/Lamp";
        Assert.True(fx.Project.SaveSettings().IsOk);
        fx.Project.RelinkPluginContent(new ContentChanges());

        Group root = fx.Project.SourceDb.RootGroup;
        Group plugins = root.GetGroup("Plugins") ?? root.CreateGroup("Plugins");
        Group lamp = plugins.GetGroup("lamp") ?? plugins.CreateGroup("lamp");
        Guid glass = ExportProjectFixture.AuthorMesh(lamp, "glass");
        Guid spare = ExportProjectFixture.AuthorMesh(lamp, "spare");
        Assert.True(FileSystem.FileExists(IoPath.Join(fx.ProjectDirectory,
            $"Plugins/Lamp/Content/glass.{ProjectLayout.SourceAssetExtension}")));
        {
            // The project's scene refers to the plugin's glass too.
            using Scene scene = new Scene("Main");
            MeshComponentManager meshes = scene.AddSystem<MeshComponentManager>()!;
            meshes.Add(scene.CreateEntity("Box")).Mesh.SetId(fx.ReferencedMeshId);
            meshes.Add(scene.CreateEntity("Lamp")).Mesh.SetId(glass);
            Assert.True(SceneStorage.SaveScene(scene,
                fx.Project.SourceDb.GetInstance(fx.SceneId)!).IsOk);
        }

        ExportPreset preset = ExportProjectFixture.HostPreset("Host", "host");
        bool Shipped(string path, bool cook = true, bool prune = false)
        {
            preset.PruneToReachable = prune;
            try
            {
                ExportResult result = new ExportResult();

                // The content alone: the project's own package needs no player here.
                Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
                    fx.OutRoot, dataRoot, false, result, null, cook, null,
                    ExportProjectFixture.Scanner, null, null, null, true).IsOk, result.Refusal);
                PakFileSystem pak = new PakFileSystem(
                    IoPath.Join(result.OutputDirectory, ProjectLayout.DistContentPak));
                ContentDatabase db = OpenDistPak(pak);
                return db.GetInstanceByPath(path) != null;
            }
            finally
            {
                preset.PruneToReachable = false;
            }
        }

        Assert.True(Shipped("Meshes/Unreferenced"), "the project's own ships whole");
        Assert.True(Shipped("Plugins/lamp/glass"));
        Assert.False(Shipped("Plugins/lamp/spare"));

        // Flagged Always Export, it ships though nothing reaches it.
        _ = fx.Project.ExportRoots.SetInstance(spare, true);
        Assert.True(Shipped("Plugins/lamp/spare"));
        _ = fx.Project.ExportRoots.SetInstance(spare, false);

        // The plugin off: its content is gone, the project's asset still ships, its reference
        // kept.
        Assert.True(fx.Project.Settings.DisablePlugin("lamp"));
        fx.Project.RelinkPluginContent(new ContentChanges());
        Assert.Null(fx.Project.SourceDb.GetInstance(glass));

        // Its product is still among the cooked until a cook sweeps it: an export that does not
        // cook (the editor's, after its cook service) leaves it out, pruning or not, flagged or not.
        Assert.NotNull(fx.Project.CookedDb.GetInstance(glass));
        Assert.False(Shipped("Plugins/lamp/glass", false));
        _ = fx.Project.ExportRoots.SetInstance(glass, true);
        Assert.False(Shipped("Plugins/lamp/glass", false, true));
        _ = fx.Project.ExportRoots.SetInstance(glass, false);
        Assert.True(Shipped("Meshes/Referenced"));
        Assert.False(Shipped("Plugins/lamp/glass"));
    }

    /// A plugin carries its shaders in its package; the export's shader pack takes those of the
    /// plugins the project enables on the preset's platform, and none of a plugin it leaves off
    /// there.
    [Fact]
    public void TheShaderPackTakesTheShadersOfThePluginsEnabledOnThePlatform()
    {
        using Scratch scratch = new Scratch("scratch_export_plugin_shaders");
        Assert.True(EditorProject.Create(scratch.Path, "Lamps", [], []).IsOk);
        using EditorProject? project = EditorProject.Open(scratch.Path);
        Assert.NotNull(project);

        // A project package, Plugins/Lamp, with a shader folder, made for the host platform alone.
        string package = IoPath.Join(scratch.Path, "Plugins/Lamp");
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(package, "Data/Engine/Shaders")));
        PluginManifest manifest = new PluginManifest
        {
            Id = "lamp",
            Version = "1.0.0",
            EngineVersion = EngineVersion.Version,
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        File.WriteAllText(IoPath.Join(package, PluginManifest.FileName), xml!);

        project.Settings.Plugins.Add(new EnabledPlugin { Id = "lamp", Path = "Plugins/Lamp" });

        List<string> host = [];
        ExportStaging.PluginShaderFolders(project, "", PluginHost.HostPlatform, host);
        Assert.Single(host);
        Assert.Equal(IoPath.Join(package, "Data/Engine/Shaders"), host[0]);
        List<string> web = [];
        ExportStaging.PluginShaderFolders(project, "", "Web", web);
        Assert.True(web.Count == 0, "the plugin is not made for it");

        project.Settings.Plugins.Clear();
        List<string> none = [];
        ExportStaging.PluginShaderFolders(project, "", PluginHost.HostPlatform, none);
        Assert.True(none.Count == 0, "not enabled");
    }

    /// The dist pak as a content database, read as the player reads it.
    private static ContentDatabase OpenDistPak(PakFileSystem pak)
    {
        Assert.True(pak.IsValid, "the dist pak opens");
        SerializerFactory binary = (stream, mode) => new BinarySerializerContext(stream, mode);
        return new ContentDatabase(pak, binary, ProjectLayout.CookedAssetExtension);
    }

    /// A template of the host's platform carrying the plugin `id` (the meter plugin unless named) at
    /// `listed`, its files under plugins/&lt;id&gt;/ at `carried` (the manifest's version), its deploy
    /// file beside it; installed under `templatesRoot` as "meter-template".
    private static void MeterTemplate(string templatesRoot, string listed, string carried,
        bool supportsHost = true, string id = "meter")
    {
        string dir = IoPath.Join(templatesRoot, "meter-template");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        Assert.True(System.IO.Directory.CreateDirectory(dir).Exists);
        ExportTemplate template = new ExportTemplate
        {
            Id = "meter-template",
            Platform = BuildLayout.HostPlatformName,
            Config = "Release",
            EngineVersion = EngineVersion.Version,
            PlayerBinary = BuildLayout.ExecutableName(BuildLayout.PlayerBaseName),
        };
        template.Plugins.Add(new TemplatePlugin { Id = id, Version = listed });
        Assert.True(ExportTemplates.SaveManifest(new NativeFileSystem(dir), template).IsOk);
        File.WriteAllText(IoPath.Join(dir, template.PlayerBinary), "#!meter player\n");
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Version = carried,
            EngineVersion = "0.1",
        };
        PluginPlatform platform = new PluginPlatform
        {
            Platform = supportsHost ? BuildLayout.HostPlatformName : "Web",
        };
        platform.Deploy.Add("libmeter.so");
        manifest.Platforms.Add(platform);
        string files = IoPath.Join(dir, "plugins", id);
        Assert.True(System.IO.Directory.CreateDirectory(files).Exists);
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        File.WriteAllText(IoPath.Join(files, "Plugin.xml"), xml!);
        File.WriteAllText(IoPath.Join(files, "libmeter.so"), "so\n");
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
