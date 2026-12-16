using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The export presets, templates and roots: the files round trip and refuse another data version,
/// the host synthesizes from a player directory, the registry resolves by id, by platform and
/// config with the host as the fallback, bundles create, import and remove, and the roots set
/// toggles idempotently.
///
/// WHAT THE BUILD DIRECTORIES LOOK LIKE CHANGED, since `BuildLayout` is a rewrite: a build's
/// directory is `&lt;anything&gt;/&lt;Project&gt;/&lt;config&gt;` with the config lowercase, where the Beef's was
/// `&lt;build&gt;/&lt;Config&gt;_&lt;Platform&gt;/&lt;Project&gt;`. The cases are the Beef's; the paths they lay down are
/// this engine's.
///
/// THREE OF THE BEEF'S CASES ARE Editor.Core's: the two about an unreadable `EditorSettingsStore`
/// and the one about `EditorExportSettings` round tripping. They go with that row.
public sealed class ExportTemplateTests
{
    [Fact]
    public void ThePresetSetRoundTripsThroughExportPresetsXml()
    {
        using Scratch scratch = new Scratch("scratch_presets");
        NativeFileSystem root = new NativeFileSystem(scratch.Path);
        ExportPresetSet absent = new ExportPresetSet();
        Assert.Equal(ErrorCode.NotFound, ExportPresetsFile.Load(root, absent).Error);

        ExportPresetSet defaults = new ExportPresetSet();
        ExportPresetsFile.Defaults(defaults);
        Assert.Single(defaults.Presets);
        Assert.Equal(BuildLayout.HostPlatformName, defaults.Presets[0].Platform);
        Assert.Empty(defaults.Presets[0].TemplateId);

        ExportPresetSet written = new ExportPresetSet();
        written.Presets.Add(new ExportPreset
        {
            Name = "Linux Desktop",
            Platform = "Linux64",
            OutputSubdir = "Linux64",
        });
        ExportPreset b = new ExportPreset
        {
            Name = "Windows Desktop",
            Platform = "Win64",
            Config = "Debug",
            StageSymbols = true,
            PruneToReachable = true,
            TemplateId = "diligent-win64-0.1.0",
            PlayerName = "MyGame.exe",
            OutputSubdir = "Win64",
            OverridesOrientation = true,
            Orientation = ScreenOrientation.Landscape,
            IncludeShaderSource = true,
        };
        b.AdditionalFiles.Add("icon.ico");
        b.AdditionalFiles.Add("config.xml");
        written.Presets.Add(b);
        written.Presets.Add(new ExportPreset
        {
            Name = "Android",
            Platform = "Android64",
            AndroidApplicationId = "com.studio.game",
            AndroidVersionCode = 12,
            AndroidVersionName = "1.2",
            AndroidLabel = "The Game",
            AndroidIcon = "Branding/icon.png",
            AndroidPackaging = AndroidPackageKind.Both,
            AndroidKeystore = "/keys/release.jks",
            AndroidKeyAlias = "upload",
        });
        Assert.True(ExportPresetsFile.Save(root, written).IsOk);

        ExportPresetSet loaded = new ExportPresetSet();
        Assert.True(ExportPresetsFile.Load(root, loaded).IsOk);
        Assert.Equal(3, loaded.Presets.Count);

        // The Android fields' defaults.
        Assert.Equal(1u, loaded.Presets[0].AndroidVersionCode);
        Assert.Equal("1.0", loaded.Presets[0].AndroidVersionName);
        Assert.Equal(AndroidPackageKind.Apk, loaded.Presets[0].AndroidPackaging);
        Assert.Equal("Linux Desktop", loaded.Presets[0].Name);
        Assert.Empty(loaded.Presets[0].TemplateId);
        Assert.Empty(loaded.Presets[0].PlayerName);
        Assert.False(loaded.Presets[0].PruneToReachable);

        ExportPreset? win = loaded.Find("Windows Desktop");
        Assert.NotNull(win);
        Assert.Equal("Win64", win.Platform);
        Assert.Equal("Debug", win.Config);
        Assert.True(win.StageSymbols);
        Assert.True(win.PruneToReachable);
        Assert.Equal("diligent-win64-0.1.0", win.TemplateId);
        Assert.Equal("MyGame.exe", win.PlayerName);
        Assert.Equal(["icon.ico", "config.xml"], win.AdditionalFiles);
        Assert.True(win.OverridesOrientation);
        Assert.Equal(ScreenOrientation.Landscape, win.Orientation);
        Assert.False(loaded.Presets[0].OverridesOrientation);
        Assert.Equal(ScreenOrientation.Any, loaded.Presets[0].Orientation);
        Assert.True(win.IncludeShaderSource);
        Assert.False(loaded.Presets[0].IncludeShaderSource);
        Assert.Null(loaded.Find("nope"));

        ExportPreset? android = loaded.Find("Android");
        Assert.NotNull(android);
        Assert.Equal("com.studio.game", android.AndroidApplicationId);
        Assert.Equal(12u, android.AndroidVersionCode);
        Assert.Equal("1.2", android.AndroidVersionName);
        Assert.Equal("The Game", android.AndroidLabel);
        Assert.Equal("Branding/icon.png", android.AndroidIcon);
        Assert.Equal(AndroidPackageKind.Both, android.AndroidPackaging);
        Assert.Equal("/keys/release.jks", android.AndroidKeystore);
        Assert.Equal("upload", android.AndroidKeyAlias);

        // A copy carries them too.
        ExportPreset copy = new ExportPreset();
        android.CopyTo(copy);
        Assert.Equal("com.studio.game", copy.AndroidApplicationId);
        Assert.Equal(12u, copy.AndroidVersionCode);
        Assert.Equal(AndroidPackageKind.Both, copy.AndroidPackaging);
        Assert.Equal("upload", copy.AndroidKeyAlias);
    }

    [Fact]
    public void AnAndroidApplicationIdIsTwoOrMorePartsOfLettersDigitsAndUnderscores()
    {
        Assert.True(ExportPreset.CheckAndroidApplicationId("com.studio.game", out string why));
        Assert.Empty(why);
        Assert.True(ExportPreset.CheckAndroidApplicationId("org.my_studio.Game2", out why));
        Assert.False(ExportPreset.CheckAndroidApplicationId(string.Empty, out why));
        Assert.NotEmpty(why);

        // One part, an empty part, a trailing dot, a part starting with a digit, and a '-'.
        Assert.False(ExportPreset.CheckAndroidApplicationId("game", out why));
        Assert.False(ExportPreset.CheckAndroidApplicationId("com..game", out why));
        Assert.False(ExportPreset.CheckAndroidApplicationId("com.studio.", out why));
        Assert.False(ExportPreset.CheckAndroidApplicationId("com.2studio", out why));
        Assert.False(ExportPreset.CheckAndroidApplicationId("com.my-studio", out why));
    }

    /// A preset describes its fields through reflection, each labelled, the sizes with their range:
    /// the MCP preset tools set them through it.
    [Fact]
    public void APresetDescribesItsFieldsThroughReflection()
    {
        List<FieldInfo> fields = [];
        SettingFields.Of(typeof(ExportPreset), fields);
        List<string> keys = [];
        foreach (FieldInfo field in fields)
        {
            keys.Add(SettingFields.Key(field));
            Assert.NotNull(SettingFields.Setting(field));
            Assert.NotEmpty(SettingFields.Setting(field)!.Label);
            if (field.Name == "AdditionalFiles")
            {
                Assert.True(SettingFields.KindOf(field, out SettingKind kind));
                Assert.Equal(SettingKind.TextList, kind);
            }

            if (field.Name == "RenderWidth")
            {
                SettingFields.CountRange(field, out uint least, out uint most);
                Assert.Equal(0u, least);
                Assert.Equal(16384u, most);
            }

            if (field.Name == "WindowHeight")
            {
                SettingFields.CountRange(field, out uint least, out uint most);
                Assert.Equal(1u, least);
                Assert.Equal(16384u, most);
            }
        }

        Assert.Equal(
            "name,platform,templateId,playerName,outputSubdir,additionalFiles,config,stageSymbols,pruneToReachable,overridesRender,renderWidth,renderHeight,renderFit,overridesWindow,windowWidth,windowHeight,windowMode,windowResizable,presentMode,overridesOrientation,orientation,includeShaderSource,qualityLevelId,androidApplicationId,androidVersionCode,androidVersionName,androidLabel,androidIcon,androidPackaging,androidKeystore,androidKeyAlias",
            string.Join(',', keys));

        // The Android app's fields are an Android64 preset's alone, its template among them (every
        // other platform's player is published); the others are every platform's.
        foreach (FieldInfo field in fields)
        {
            PresetPlatformAttribute? only = field.GetCustomAttribute<PresetPlatformAttribute>();
            if (field.Name.StartsWith("Android", StringComparison.Ordinal)
                || (field.Name == nameof(ExportPreset.TemplateId)))
            {
                // The version code carries a Range and no platform in the Beef too; every other
                // Android field names the platform.
                if (field.Name != "AndroidVersionCode")
                {
                    Assert.NotNull(only);
                    Assert.Equal("Android64", only.Platform);
                }
            }
            else
            {
                Assert.Null(only);
            }
        }
    }

    /// A preset saved at version 1 carried the export's kind (a template's player or the game's
    /// own), which every desktop and web export no longer has: it still reads, the fields after
    /// the kind in their places.
    [Fact]
    public void AVersionOnePresetWithItsKindStillReads()
    {
        using Scratch scratch = new Scratch("scratch_presets_kind");
        NativeFileSystem root = new NativeFileSystem(scratch.Path);
        ExportPresetSet written = new ExportPresetSet();
        written.Presets.Add(new ExportPreset
        {
            Name = "Old",
            Platform = "Linux64",
            StageSymbols = true,
            PruneToReachable = true,
        });
        Assert.True(ExportPresetsFile.Save(root, written).IsOk);

        // The preset's own version (the set's comes first) back to 1, and the kind where it stood.
        string path = IoPath.Join(scratch.Path, ExportPresetsFile.FileName);
        string text = File.ReadAllText(path, Encoding.UTF8);
        const string Version = "<u32 name=\"version\">2</u32>";
        Assert.Contains(Version, text, StringComparison.Ordinal);
        text = text.Replace(Version, "<u32 name=\"version\">1</u32>", StringComparison.Ordinal);
        const string Symbols = "<bool name=\"stageSymbols\">true</bool>";
        text = text.Replace(Symbols, Symbols + "<u8 name=\"kind\">1</u8>", StringComparison.Ordinal);
        File.WriteAllText(path, text);

        ExportPresetSet loaded = new ExportPresetSet();
        Assert.True(ExportPresetsFile.Load(root, loaded).IsOk);
        Assert.Equal("Old", loaded.Presets[0].Name);
        Assert.True(loaded.Presets[0].StageSymbols);
        Assert.True(loaded.Presets[0].PruneToReachable, "the field after the kind");
    }

    [Fact]
    public void AnotherDataVersionIsRefusedNotDefaulted()
    {
        using Scratch scratch = new Scratch("scratch_presets_v1");
        NativeFileSystem root = new NativeFileSystem(scratch.Path);

        // A file saved at the current version, its version rewritten: the envelope refuses.
        ExportPresetSet written = new ExportPresetSet();
        written.Presets.Add(new ExportPreset { Name = "Legacy" });
        Assert.True(ExportPresetsFile.Save(root, written).IsOk);
        RewriteVersion(IoPath.Join(scratch.Path, ExportPresetsFile.FileName));
        ExportPresetSet loaded = new ExportPresetSet();
        Assert.True(ExportPresetsFile.Load(root, loaded).IsError);

        // The same for a template manifest.
        ExportTemplate template = new ExportTemplate { Id = "sample-legacy" };
        Assert.True(ExportTemplates.SaveManifest(root, template).IsOk);
        RewriteVersion(IoPath.Join(scratch.Path, ExportTemplates.ManifestFile));
        Assert.True(ExportTemplates.LoadManifest(root, new ExportTemplate()).IsError);
    }

    [Fact]
    public void TemplateXmlRoundTrips()
    {
        using Scratch scratch = new Scratch("scratch_template");
        NativeFileSystem root = new NativeFileSystem(scratch.Path);
        ExportTemplate t = new ExportTemplate
        {
            Id = "diligent-win64-release-0.1.0",
            Name = "Windows Desktop Release 0.1.0",
            Platform = "Win64",
            Config = "Release",
            Compiler = ".NET",
            EngineVersion = "0.1.0",
            PlayerBinary = "Diligent.Player.Desktop.exe",
        };
        t.Sidecars.Add("SDL3.dll");
        t.Sidecars.Add("dxcompiler.dll");
        t.Symbols.Add("Diligent.Player.Desktop.pdb");
        Assert.True(ExportTemplates.SaveManifest(root, t).IsOk);
        ExportTemplate loaded = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(root, loaded).IsOk);
        Assert.Equal("diligent-win64-release-0.1.0", loaded.Id);
        Assert.Equal("Win64", loaded.Platform);
        Assert.Equal("Release", loaded.Config);
        Assert.Equal(".NET", loaded.Compiler);
        Assert.Equal("Diligent.Player.Desktop.exe", loaded.PlayerBinary);
        Assert.Equal(["SDL3.dll", "dxcompiler.dll"], loaded.Sidecars);
        Assert.Equal(["Diligent.Player.Desktop.pdb"], loaded.Symbols);
        Assert.Empty(loaded.Directory);
    }

    /// A player's --plugins lines are the plugins it links; anything else it prints (an older
    /// player's version) is none.
    [Fact]
    public void APlayersPluginLinesAreItsPluginsAndNothingElseIs()
    {
        List<TemplatePlugin> plugins = [];
        ExportTemplates.ParsePlugins(
            "imgui|0.1.0\nnativesample|0.2.0\r\nPlayer 0.1.0-beta (local build)\n\n", plugins);
        Assert.Equal(2, plugins.Count);
        Assert.Equal("imgui", plugins[0].Id);
        Assert.Equal("0.1.0", plugins[0].Version);
        Assert.Equal("nativesample", plugins[1].Id);
        Assert.Equal("0.2.0", plugins[1].Version);
    }

    [Fact]
    public void TheRegistryResolvesByIdAndByPlatform()
    {
        using Scratch root = new Scratch("scratch_templates_root");
        string foreignPlatform = ForeignPlatform();
        NativeFileSystem rootFs = new NativeFileSystem(root.Path);
        ExportTemplate foreign = new ExportTemplate
        {
            Id = "diligent-foreign-0.1.0",
            Platform = foreignPlatform,
            PlayerBinary = "Diligent.Player.Desktop",
        };
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(root.Path, "foreign-template")));
        Assert.True(ExportTemplates.SaveManifest(rootFs, foreign,
            "foreign-template/template.xml").IsOk);

        TemplateRegistry registry = new TemplateRegistry();
        registry.Refresh(root.Path);
        Assert.Equal(1, registry.Count);
        ExportTemplate? byId = registry.FindById("diligent-foreign-0.1.0");
        Assert.NotNull(byId);
        Assert.Equal(IoPath.Join(root.Path, "foreign-template"), byId.Directory);
        Assert.Same(byId, registry.FindBy(foreignPlatform, "Release"));
        Assert.Same(byId, registry.FindBy(foreignPlatform, string.Empty));
        ExportPreset preset = new ExportPreset { Platform = foreignPlatform };
        Assert.Same(byId, registry.Resolve(preset));
        preset.TemplateId = "diligent-foreign-0.1.0";
        Assert.Same(byId, registry.Resolve(preset));
        Assert.Null(registry.Resolve(new ExportPreset { Platform = "Nonexistent64" }));
    }

    [Fact]
    public void FindByResolvesExactAndFallsBackPreferringRelease()
    {
        using Scratch root = new Scratch("scratch_findby_root");
        string platform = ForeignPlatform();
        NativeFileSystem rootFs = new NativeFileSystem(root.Path);
        foreach ((string Id, string Config, string Subdir) each in
            new[] { ("diligent-dbg", "Debug", "dbg"), ("diligent-rel", "Release", "rel") })
        {
            ExportTemplate t = new ExportTemplate
            {
                Id = each.Id,
                Platform = platform,
                Config = each.Config,
                PlayerBinary = "Diligent.Player.Desktop",
            };
            Assert.True(FileSystem.CreateDirectory(IoPath.Join(root.Path, each.Subdir)));
            Assert.True(ExportTemplates.SaveManifest(rootFs, t,
                $"{each.Subdir}/template.xml").IsOk);
        }

        TemplateRegistry registry = new TemplateRegistry();
        registry.Refresh(root.Path);
        ExportTemplate? dbg = registry.FindById("diligent-dbg");
        ExportTemplate? rel = registry.FindById("diligent-rel");
        Assert.NotNull(dbg);
        Assert.NotNull(rel);
        Assert.Same(dbg, registry.FindBy(platform, "Debug"));
        Assert.Same(rel, registry.FindBy(platform, "Release"));
        Assert.Same(rel, registry.FindBy(platform, "Profile"));
        Assert.Same(rel, registry.FindBy(platform, string.Empty));
        Assert.Same(dbg, registry.Resolve(new ExportPreset
        {
            Platform = platform,
            Config = "Debug",
        }));
    }

    [Fact]
    public void ResolveRootPrefersAnExplicitOverride()
    {
        Assert.Equal("/explicit/templates", ExportTemplates.ResolveRoot("/explicit/templates"));
        Assert.NotEmpty(ExportTemplates.ResolveRoot(string.Empty));
    }

    [Fact]
    public void EngineMatchesFlagsAMismatchAndPassesThisEnginesAndUnstamped()
    {
        Assert.True(ExportTemplates.EngineMatches(new ExportTemplate
        {
            EngineVersion = EngineVersion.Version,
        }));
        Assert.True(ExportTemplates.EngineMatches(new ExportTemplate()));
        Assert.False(ExportTemplates.EngineMatches(new ExportTemplate
        {
            EngineVersion = "9.9.9",
        }));
    }

    [Fact]
    public void ThePresetsControllerLoadsDefaultsEditsWithUniqueNamesAndSaves()
    {
        using Scratch scratch = new Scratch("scratch_presets_controller");
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        ExportPresetsController controller = new ExportPresetsController();
        controller.Load(fs);
        Assert.Equal(1, controller.Count);
        ExportPreset preset = new ExportPreset { Name = "Steam", Platform = "Win64" };
        Assert.Equal(1, controller.Add(preset));
        Assert.Equal("Steam", controller.At(1).Name);
        Assert.Equal(2, controller.Add(preset));
        Assert.Equal("Steam Copy", controller.At(2).Name);
        Assert.Equal(3, controller.Duplicate(1));
        Assert.Equal("Steam Copy 2", controller.At(3).Name);
        preset.Name = "Steam";
        controller.Update(1, preset);
        Assert.Equal("Steam", controller.At(1).Name);
        controller.Update(2, preset);
        Assert.Equal("Steam Copy", controller.At(2).Name);
        controller.Remove(3);
        Assert.Equal(3, controller.Count);
        Assert.True(controller.Save(fs).IsOk);
        ExportPresetsController reloaded = new ExportPresetsController();
        reloaded.Load(fs);
        Assert.Equal(3, reloaded.Count);
        Assert.Equal("Steam Copy", reloaded.At(2).Name);
    }

    [Fact]
    public void UnreadablePresetsAreSetAsideBeforeTheDefaultsAreSavedNeverWrittenOver()
    {
        using Scratch scratch = new Scratch("scratch_presets_damaged");
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        const string Damaged = "<presets><preset name=\"Web\"";
        Assert.True(fs.Save(ExportPresetsFile.FileName,
            Encoding.UTF8.GetBytes(Damaged)).IsOk);

        ExportPresetsController controller = new ExportPresetsController();
        controller.Load(fs);
        Assert.Equal(1, controller.Count);
        Assert.Contains("export_presets.xml.unreadable", controller.LoadProblem,
            StringComparison.Ordinal);
        string aside = ExportPresetsFile.FileName + ".unreadable";
        Assert.Equal(Damaged.Length,
            File.ReadAllBytes(IoPath.Join(scratch.Path, aside)).Length);

        // Saving now writes the presets file afresh; the damaged one stays beside it.
        Assert.True(controller.Save(fs).IsOk);
        ExportPresetsController reloaded = new ExportPresetsController();
        reloaded.Load(fs);
        Assert.Empty(reloaded.LoadProblem);
        Assert.True(fs.Exists(aside));
    }

    [Fact]
    public void RootsMembershipTogglesIdempotentlyAndRoundTripsThroughXml()
    {
        using Scratch scratch = new Scratch("scratch_export_roots");
        ExportRootsSet roots = new ExportRootsSet();
        Assert.True(roots.IsEmpty);
        Guid a = Guid.Parse("00000000-0000-0000-0000-00000000000a");
        Assert.True(roots.SetInstance(a, true));
        Assert.True(roots.HasInstance(a));
        Assert.True(roots.SetInstance(a, true));
        Assert.Single(roots.Instances);
        Assert.False(roots.ToggleInstance(a));
        Assert.False(roots.HasInstance(a));
        Assert.True(roots.ToggleInstance(a));
        Assert.True(roots.SetGroup("levels/hub", true));
        Assert.True(roots.HasGroup("levels/hub"));
        Assert.True(roots.SetGroup("levels/hub", true));
        Assert.Single(roots.Groups);
        Assert.False(roots.ToggleGroup("levels/hub"));
        Assert.False(roots.HasGroup("levels/hub"));
        _ = roots.SetGroup("levels/hub", true);
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);
        Assert.True(ExportRootsFile.Save(fs, roots).IsOk);
        ExportRootsSet loaded = new ExportRootsSet();
        Assert.True(ExportRootsFile.Load(fs, loaded).IsOk);
        Assert.True(loaded.HasInstance(a));
        Assert.True(loaded.HasGroup("levels/hub"));
        Assert.Single(loaded.Instances);
        Assert.Equal(ErrorCode.NotFound,
            ExportRootsFile.Load(fs, new ExportRootsSet(), "missing.xml").Error);
    }

    /// A build directory of this engine's layout: `&lt;base&gt;/bin/&lt;Player&gt;/&lt;config&gt;`.
    private static string BuildDirectory(string basePath, string config)
    {
        string dir = IoPath.Join(basePath, "bin", BuildLayout.PlayerBaseName, config);
        Assert.True(MakeDirectories(dir));
        return dir;
    }

    private static bool MakeDirectories(string directory) =>
        System.IO.Directory.CreateDirectory(directory).Exists;

    private static void SaveText(string directory, string name, string text)
    {
        string path = IoPath.Join(directory, name);
        string? parent = IoPath.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
        {
            _ = MakeDirectories(parent);
        }

        File.WriteAllText(path, text);
    }

    private static string ForeignPlatform() =>
        (BuildLayout.HostPlatformName == "Win64") ? "Linux64" : "Win64";

    /// The icon the bundle's manifest names, as the editor reads it.
    private static string BundledIcon(string bundle)
    {
        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(bundle), manifest).IsOk);
        Assert.Equal(TemplateIcons.IconFile, manifest.Icon);
        manifest.Directory = bundle;
        return TemplateIcons.SvgFor(manifest);
    }

    /// Rewrites a payload's data version to 1, so the envelope refuses it.
    private static void RewriteVersion(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        const string Marker = "<u32 name=\"version\">";
        int at = text.IndexOf(Marker, StringComparison.Ordinal);
        Assert.True(at >= 0, text);
        int close = text.IndexOf('<', at + Marker.Length);
        File.WriteAllText(path,
            string.Concat(text.AsSpan(0, at + Marker.Length), "1", text.AsSpan(close)));
    }

    /// A scratch folder under the working directory, made empty and gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
            _ = FileSystem.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
