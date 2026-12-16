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
    public void TemplateXmlRoundTripsAndTheHostSynthesizesFromThePlayerDirectory()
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
        Assert.False(loaded.IsHost, "the runtime fields are not serialized");

        // The host: what the player needs beside it is its sidecars, and not the shader compiler,
        // which is the editor's (the player renders from the pack).
        SaveText(scratch.Path, "Diligent.Core.dll", "dll\n");
        SaveText(scratch.Path, "libjoltc.so", "so\n");
        SaveText(scratch.Path, "libdxcompiler.so", "so\n");
        SaveText(scratch.Path, "libSDL3.so.0", "so\n");
        SaveText(scratch.Path, "libdxil.so", "so\n");
        SaveText(scratch.Path, "Diligent.Core.pdb", "pdb\n");
        SaveText(scratch.Path, "Diligent.Core.xml", "doc\n");
        SaveText(scratch.Path, "build.dat", "x\n");
        ExportTemplate host = new ExportTemplate();
        ExportTemplates.SynthesizeHost(scratch.Path, host);
        Assert.True(host.IsHost);
        Assert.Equal(BuildLayout.HostPlatformName, host.Platform);
        Assert.Equal(BuildLayout.BuildConfigName, host.Config);
        Assert.Equal($"host-{BuildLayout.HostPlatformName}-{BuildLayout.BuildConfigName}",
            host.Id);
        Assert.Equal(BuildLayout.ExecutableName(BuildLayout.PlayerBaseName), host.PlayerBinary);
        Assert.Equal(scratch.Path, host.Directory);

        // A managed assembly, a library carried by its soname, and nothing else: not the symbols,
        // not the documentation, not a data file, and not the shader compiler's.
        Assert.Equal(["Diligent.Core.dll", "libSDL3.so.0", "libjoltc.so"], host.Sidecars);

        // The third-party notices beside the player go with it too.
        SaveText(scratch.Path, BuildLayout.ThirdPartyNotices, "notices\n");
        ExportTemplate noticed = new ExportTemplate();
        ExportTemplates.SynthesizeHost(scratch.Path, noticed);
        Assert.Equal(4, noticed.Sidecars.Count);
        Assert.Equal(BuildLayout.ThirdPartyNotices, noticed.Sidecars[3]);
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
    public void TheRegistryResolvesByIdByPlatformAndFallsBackToTheHost()
    {
        using Scratch root = new Scratch("scratch_templates_root");
        using Scratch hostDir = new Scratch("scratch_host_playerdir");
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
        registry.Refresh(root.Path, hostDir.Path);
        Assert.Equal(2, registry.Count);
        ExportTemplate? byId = registry.FindById("diligent-foreign-0.1.0");
        Assert.NotNull(byId);
        Assert.Equal(IoPath.Join(root.Path, "foreign-template"), byId.Directory);
        Assert.Same(byId, registry.FindBy(foreignPlatform, "Release"));
        Assert.Same(byId, registry.FindBy(foreignPlatform, string.Empty));
        ExportTemplate? host = registry.FindBy(BuildLayout.HostPlatformName,
            BuildLayout.BuildConfigName);
        Assert.NotNull(host);
        Assert.True(host.IsHost);
        ExportPreset preset = new ExportPreset { Platform = foreignPlatform };
        Assert.Same(byId, registry.Resolve(preset));
        preset.TemplateId = "diligent-foreign-0.1.0";
        Assert.Same(byId, registry.Resolve(preset));
        Assert.Null(registry.Resolve(new ExportPreset { Platform = "Nonexistent64" }));
    }

    [Fact]
    public void AnImportedTemplateOutRanksTheHostForTheHostPlatform()
    {
        using Scratch root = new Scratch("scratch_templates_hostwin");
        using Scratch hostDir = new Scratch("scratch_host_playerdir2");
        NativeFileSystem rootFs = new NativeFileSystem(root.Path);
        ExportTemplate imported = new ExportTemplate
        {
            Id = "diligent-host-import",
            Platform = BuildLayout.HostPlatformName,
            Config = BuildLayout.BuildConfigName,
            PlayerBinary = "Diligent.Player.Desktop",
        };
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(root.Path, "host-template")));
        Assert.True(ExportTemplates.SaveManifest(rootFs, imported,
            "host-template/template.xml").IsOk);
        TemplateRegistry registry = new TemplateRegistry();
        registry.Refresh(root.Path, hostDir.Path);
        Assert.Equal(2, registry.Count);
        ExportTemplate? byPlatform = registry.FindBy(BuildLayout.HostPlatformName,
            BuildLayout.BuildConfigName);
        Assert.NotNull(byPlatform);
        Assert.False(byPlatform.IsHost);
        Assert.Equal("diligent-host-import", byPlatform.Id);
        ExportTemplate? host = registry.FindById(
            $"host-{BuildLayout.HostPlatformName}-{BuildLayout.BuildConfigName}");
        Assert.NotNull(host);
        Assert.True(host.IsHost);
    }

    [Fact]
    public void ImportInstallsABundleTheRegistryThenResolvesAndRemoveDropsIt()
    {
        using Scratch src = new Scratch("scratch_tmpl_src");
        using Scratch root = new Scratch("scratch_tmpl_root2");
        NativeFileSystem srcFs = new NativeFileSystem(src.Path);
        ExportTemplate t = new ExportTemplate
        {
            Id = "diligent-win64-import",
            Platform = "Win64",
            PlayerBinary = "Diligent.Player.Desktop.exe",
        };
        t.Sidecars.Add("SDL3.dll");
        Assert.True(ExportTemplates.SaveManifest(srcFs, t).IsOk);
        SaveText(src.Path, "Diligent.Player.Desktop.exe", "exe\n");
        SaveText(src.Path, "SDL3.dll", "dll\n");
        Assert.True(ExportTemplates.Import(src.Path, root.Path, out string importedId).IsOk);
        Assert.Equal("diligent-win64-import", importedId);
        TemplateRegistry registry = new TemplateRegistry();
        registry.Refresh(root.Path, src.Path);
        ExportTemplate? found = registry.FindById("diligent-win64-import");
        Assert.NotNull(found);
        Assert.Equal("Win64", found.Platform);
        Assert.Equal(["SDL3.dll"], found.Sidecars);
        Assert.Equal(IoPath.Join(root.Path, "diligent-win64-import"), found.Directory);
        Assert.True(FileSystem.FileExists(IoPath.Join(found.Directory, "SDL3.dll")),
            "the bundle's files came along");
        using Scratch empty = new Scratch("scratch_tmpl_empty");
        Assert.True(ExportTemplates.Import(empty.Path, root.Path, out _).IsError);

        // Remove deletes the bundle; the registry then drops it.
        Assert.True(ExportTemplates.Remove(root.Path, "diligent-win64-import").IsOk);
        Assert.Equal(ErrorCode.NotFound,
            ExportTemplates.Remove(root.Path, "diligent-win64-import").Error);
        Assert.Equal(ErrorCode.InvalidArgument,
            ExportTemplates.Remove(root.Path, string.Empty).Error);
        registry.Refresh(root.Path, src.Path);
        Assert.Null(registry.FindById("diligent-win64-import"));
    }

    /// A created template may take an identity of its own: a second bundle for one platform (a
    /// handheld build) sits beside the canonical one instead of replacing it.
    [Fact]
    public void ACreatedTemplateMayTakeAnIdNameAndNotesOfItsOwn()
    {
        using Scratch basePath = new Scratch("scratch_identitytmpl");
        using Scratch root = new Scratch("scratch_identitytmpl_root");
        string buildDir = BuildDirectory(basePath.Path, "release");
        SaveText(buildDir, BuildLayout.ExecutableName(BuildLayout.PlayerBaseName), "#!player\n");

        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install,
            out string canonicalId, out _).IsOk);
        TemplateIdentity identity = new TemplateIdentity("diligent-handheld-release-test",
            "Handheld test", "built for an older glibc", "handheld");
        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install,
            out string deckId, out string deckDir, identity).IsOk);

        Assert.Equal("diligent-handheld-release-test", deckId);
        Assert.True(FileSystem.DirectoryExists(IoPath.Join(root.Path, canonicalId)),
            "the canonical bundle stays");
        Assert.Equal(IoPath.Join(root.Path, deckId), deckDir);
        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(deckDir), manifest).IsOk);
        Assert.Equal(deckId, manifest.Id);
        Assert.Equal("Handheld test", manifest.Name);
        Assert.Equal("built for an older glibc", manifest.Notes);
        Assert.Equal(BuildLayout.HostPlatformName, manifest.Platform);
    }

    /// A template carries its own icon (icon.svg, named by its manifest), which the editor shows it
    /// by: its platform's built-in one unless its maker names another (a handheld build's
    /// `handheld`) or gives an .svg; an unknown name or a missing .svg refuses the template before
    /// anything is written. The host template, and a manifest from before icons, show the
    /// platform's built-in icon.
    [Fact]
    public void ACreatedTemplateCarriesItsIconThePlatformsUnlessOneIsNamed()
    {
        using Scratch basePath = new Scratch("scratch_icontmpl");
        using Scratch outFolder = new Scratch("scratch_icontmpl_bundle");
        using Scratch root = new Scratch("scratch_icontmpl_root");
        string buildDir = BuildDirectory(basePath.Path, "release");
        SaveText(buildDir, BuildLayout.ExecutableName(BuildLayout.PlayerBaseName), "#!player\n");

        // No icon named: the platform's built-in one, in the bundle and named by the manifest.
        Assert.True(ExportTemplates.Create(buildDir, outFolder.Path, TemplateOutput.ExportFolder,
            out _, out _).IsOk);
        string platformIcon = TemplateIcons.BuiltInSvg(
            TemplateIcons.DefaultName(BuildLayout.HostPlatformName));
        Assert.NotEmpty(platformIcon);
        Assert.Equal(platformIcon, BundledIcon(outFolder.Path));

        // Each export platform's own icon; a platform not among them gets the plain desktop.
        Assert.Equal("phone", TemplateIcons.DefaultName("Android64"));
        Assert.Equal("web", TemplateIcons.DefaultName("Web"));
        Assert.Equal("desktop", TemplateIcons.DefaultName("Mac64"));
        Assert.Equal("Linux64, Win64, Web, Android64", ExportPlatform.List());

        // A built-in one by name: a handheld build's.
        Assert.True(ExportTemplates.Create(buildDir, outFolder.Path, TemplateOutput.ExportFolder,
            out _, out _, new TemplateIdentity(icon: "handheld")).IsOk);
        Assert.Equal(TemplateIcons.BuiltInSvg("handheld"), BundledIcon(outFolder.Path));

        // An .svg of the maker's own, copied in.
        const string Own = "<svg viewBox=\"0 0 24 24\"><circle cx=\"12\" cy=\"12\" r=\"9\"/></svg>";
        SaveText(buildDir, "own.svg", Own);
        Assert.True(ExportTemplates.Create(buildDir, outFolder.Path, TemplateOutput.ExportFolder,
            out _, out _, new TemplateIdentity(icon: IoPath.Join(buildDir, "own.svg"))).IsOk);
        Assert.Equal(Own, BundledIcon(outFolder.Path));

        // An unknown name, or an .svg that is not there, refuses the template, and refuses it
        // before an installed bundle of that id is replaced.
        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install, out _,
            out string installedDir).IsOk);
        Assert.Equal(ErrorCode.InvalidArgument,
            ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install, out _, out _,
                new TemplateIdentity(icon: "toaster")).Error);
        Assert.Equal(ErrorCode.NotFound,
            ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install, out _, out _,
                new TemplateIdentity(icon: "/nowhere/at/all.svg")).Error);
        Assert.True(
            FileSystem.FileExists(IoPath.Join(installedDir, TemplateIcons.IconFile)),
            "the installed bundle stays whole");

        // The host template (no bundle icon) and an unreadable icon show the platform's built-in
        // one.
        ExportTemplate host = new ExportTemplate
        {
            Platform = "Web",
            IsHost = true,
        };
        Assert.Equal(TemplateIcons.BuiltInSvg("web"), TemplateIcons.SvgFor(host));
        host.Icon = "gone.svg";
        host.Directory = outFolder.Path;
        Assert.Equal(TemplateIcons.BuiltInSvg("web"), TemplateIcons.SvgFor(host));
    }

    /// Installing an id replaces its bundle whole: a sidecar the new build no longer has does not
    /// linger to ship with every export. An import replaces it too, except a bundle re-imported
    /// from where it is installed, which is its own source.
    [Fact]
    public void ReinstallingATemplateReplacesItsBundleWhole()
    {
        using Scratch basePath = new Scratch("scratch_reinstalltmpl");
        using Scratch root = new Scratch("scratch_reinstalltmpl_root");
        using Scratch copy = new Scratch("scratch_reinstalltmpl_copy");
        string buildDir = BuildDirectory(basePath.Path, "release");
        string playerName = BuildLayout.ExecutableName(BuildLayout.PlayerBaseName);
        SaveText(buildDir, playerName, "#!player\n");
        SaveText(buildDir, "libkept.so", "kept\n");
        SaveText(buildDir, "libstale.so", "stale\n");

        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install, out _,
            out string dir).IsOk);
        Assert.True(FileSystem.FileExists(IoPath.Join(dir, "libstale.so")));

        // The next build drops a library: the reinstall drops it too.
        File.Delete(IoPath.Join(buildDir, "libstale.so"));
        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install, out _,
            out dir).IsOk);
        Assert.False(FileSystem.FileExists(IoPath.Join(dir, "libstale.so")),
            "the stale sidecar is gone");
        Assert.True(FileSystem.FileExists(IoPath.Join(dir, "libkept.so")));

        // An import over an installed bundle replaces it the same way.
        SaveText(dir, "leftover.txt", "x\n");
        Assert.True(ExportTemplates.Create(buildDir, copy.Path, TemplateOutput.ExportFolder,
            out _, out _).IsOk);
        Assert.True(ExportTemplates.Import(copy.Path, root.Path, out _).IsOk);
        Assert.False(FileSystem.FileExists(IoPath.Join(dir, "leftover.txt")),
            "the import replaced the bundle");

        // Re-importing a bundle from where it is installed keeps it: it is its own source.
        Assert.True(ExportTemplates.Import(dir, root.Path, out _).IsOk);
        Assert.True(FileSystem.FileExists(IoPath.Join(dir, playerName)));
        Assert.True(FileSystem.FileExists(IoPath.Join(dir, "template.xml")));
    }

    [Fact]
    public void CreatePackagesABuildDirectoryAndTheRegistryThenResolvesIt()
    {
        using Scratch basePath = new Scratch("scratch_createtmpl");
        using Scratch root = new Scratch("scratch_createtmpl_root");

        // A build directory: `bin/<Player>/<config>`, the shipping build that is the Release
        // template.
        string buildDir = BuildDirectory(basePath.Path, "shippingrelease");
        string playerName = BuildLayout.ExecutableName(BuildLayout.PlayerBaseName);
        SaveText(buildDir, playerName, "#!player\n");
        if (!OperatingSystem.IsWindows())
        {
            // 0755, as a build leaves it.
            File.SetUnixFileMode(IoPath.Join(buildDir, playerName),
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead
                | UnixFileMode.OtherExecute);
        }

        SaveText(buildDir, "libfoo.so", "foo\n");
        SaveText(buildDir, "Diligent.Core.pdb", "not a sidecar\n");
        Assert.True(ExportTemplates.Create(buildDir, root.Path, TemplateOutput.Install,
            out string createdId, out string createdDir).IsOk);
        string expectedId =
            $"{BuildLayout.TemplateIdPrefix}-{BuildLayout.HostPlatformName.ToLowerInvariant()}-release-{EngineVersion.Version}";
        Assert.Equal(expectedId, createdId);
        Assert.Equal(IoPath.Join(root.Path, createdId), createdDir);
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, "template.xml")));
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, playerName)));
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, "libfoo.so")));
        Assert.False(FileSystem.FileExists(IoPath.Join(createdDir, "Diligent.Core.pdb")),
            "the symbols are not a sidecar");
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(
                (File.GetUnixFileMode(IoPath.Join(createdDir, playerName))
                    & UnixFileMode.UserExecute) != 0,
                "the player is still executable in the template");
            Assert.True(
                (File.GetUnixFileMode(IoPath.Join(createdDir, "libfoo.so"))
                    & UnixFileMode.UserExecute) == 0,
                "and nothing became executable that was not");
        }

        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(createdDir), manifest).IsOk);
        Assert.Equal("Release", manifest.Config);
        Assert.Equal(".NET", manifest.Compiler);
        Assert.Equal(BuildLayout.HostPlatformName, manifest.Platform);
        Assert.Equal(["libfoo.so"], manifest.Sidecars);
        TemplateRegistry registry = new TemplateRegistry();
        registry.Refresh(root.Path, basePath.Path);
        ExportTemplate? found = registry.FindById(createdId);
        Assert.NotNull(found);
        Assert.False(found.IsHost);
        Assert.Equal("Release", found.Config);
        Assert.Same(found, registry.FindBy(BuildLayout.HostPlatformName, "Release"));

        // A plain Release build carries the profiler: the Profile template, beside it.
        string profileBuild = BuildDirectory(basePath.Path, "release");
        SaveText(profileBuild, playerName, "#!player\n");
        Assert.True(ExportTemplates.Create(profileBuild, root.Path, TemplateOutput.Install,
            out string profileId, out _).IsOk);
        Assert.Equal(
            $"{BuildLayout.TemplateIdPrefix}-{BuildLayout.HostPlatformName.ToLowerInvariant()}-profile-{EngineVersion.Version}",
            profileId);
        registry.Refresh(root.Path, basePath.Path);
        Assert.Same(registry.FindById(createdId),
            registry.FindBy(BuildLayout.HostPlatformName, "Release"));
    }

    [Fact]
    public void CreateExportFolderModeWritesASelfContainedBundle()
    {
        using Scratch basePath = new Scratch("scratch_createtmpl_out");
        using Scratch outFolder = new Scratch("scratch_createtmpl_bundle2");
        string buildDir = BuildDirectory(basePath.Path, "debug");
        string playerName = BuildLayout.ExecutableName(BuildLayout.PlayerBaseName);
        SaveText(buildDir, playerName, "#!player\n");
        Assert.True(ExportTemplates.Create(buildDir, outFolder.Path,
            TemplateOutput.ExportFolder, out _, out string createdDir).IsOk);
        Assert.Equal(outFolder.Path, createdDir);
        Assert.True(FileSystem.FileExists(IoPath.Join(outFolder.Path, "template.xml")));
        Assert.True(FileSystem.FileExists(IoPath.Join(outFolder.Path, playerName)));
        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(outFolder.Path),
            manifest).IsOk);
        Assert.Equal("Debug", manifest.Config);
        string emptyBuild = IoPath.Join(basePath.Path, "empty");
        Assert.True(FileSystem.CreateDirectory(emptyBuild));
        Assert.Equal(ErrorCode.NotFound,
            ExportTemplates.Create(emptyBuild, outFolder.Path, TemplateOutput.ExportFolder,
                out _, out _).Error);
    }

    [Fact]
    public void CreateRecognisesAWebBuildDirectory()
    {
        using Scratch basePath = new Scratch("scratch_createtmpl_web");
        using Scratch root = new Scratch("scratch_createtmpl_web_root");

        // The web player lands in its project's dist/: the page, the script and the module.
        string distDir = IoPath.Join(basePath.Path, "dist");
        Assert.True(FileSystem.CreateDirectory(distDir));
        string page = $"{BuildLayout.WebPlayerBaseName}.html";
        SaveText(distDir, page, "<html></html>\n");
        SaveText(distDir, $"{BuildLayout.WebPlayerBaseName}.js", "js\n");
        SaveText(distDir, $"{BuildLayout.WebPlayerBaseName}.wasm", "wasm\n");
        SaveText(distDir, "serve.py", "print()\n");
        SaveText(distDir, BuildLayout.WebLogoName, "<svg/>\n");
        SaveText(distDir, BuildLayout.ThirdPartyNotices, "notices\n");
        Assert.True(ExportTemplates.Create(distDir, root.Path, TemplateOutput.Install,
            out string createdId, out string createdDir).IsOk);
        Assert.Equal($"{BuildLayout.TemplateIdPrefix}-web-release-{EngineVersion.Version}",
            createdId);

        // The profiling build writes beside it, to dist-profile: the Profile template.
        string profileDist = IoPath.Join(basePath.Path, BuildLayout.WebProfileDist);
        Assert.True(FileSystem.CreateDirectory(profileDist));
        SaveText(profileDist, page, "<html></html>\n");
        SaveText(profileDist, $"{BuildLayout.WebPlayerBaseName}.js", "js\n");
        SaveText(profileDist, $"{BuildLayout.WebPlayerBaseName}.wasm", "wasm\n");
        Assert.True(ExportTemplates.Create(profileDist, root.Path, TemplateOutput.Install,
            out string profileId, out _).IsOk);
        Assert.Equal($"{BuildLayout.TemplateIdPrefix}-web-profile-{EngineVersion.Version}",
            profileId);
        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(createdDir), manifest).IsOk);
        Assert.Equal("Web", manifest.Platform);
        Assert.Equal(page, manifest.PlayerBinary);
        Assert.Equal("Emscripten", manifest.Compiler);
        Assert.Equal(5, manifest.Sidecars.Count);
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir,
            BuildLayout.ThirdPartyNotices)), "the third-party notices ship with it");
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, "serve.py")),
            "the export's server ships with the page");
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, BuildLayout.WebLogoName)),
            "and the loading card's logo");
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir,
            $"{BuildLayout.WebPlayerBaseName}.wasm")));
    }

    /// An Android build's player folder: the library the app loads and the app's Gradle project,
    /// its files in folders of their own.
    [Fact]
    public void CreateRecognisesAnAndroidPlayerFolder()
    {
        using Scratch basePath = new Scratch("scratch_createtmpl_android");
        using Scratch root = new Scratch("scratch_createtmpl_android_root");

        // The build directory names the config, and its runtime identifier is Android's.
        string playerDir = IoPath.Join(basePath.Path, "bin", "AndroidPlayer",
            $"shippingrelease_net11.0_{BuildLayout.AndroidBuildPlatform}");
        Assert.True(MakeDirectories(playerDir));
        BuildLayout.ParseBuildDirectory(playerDir, out string config, out string platform);
        Assert.Equal("ShippingRelease", config);
        Assert.Equal("Android64", platform);

        SaveText(playerDir, "libmain.so", "elf\n");
        SaveText(playerDir, BuildLayout.ThirdPartyNotices, "notices\n");
        string project = IoPath.Join(playerDir, BuildLayout.AndroidProjectFolder);
        Assert.True(MakeDirectories(IoPath.Join(project, "app", "src", "main")));
        Assert.True(MakeDirectories(IoPath.Join(project, "sdl-java", "org", "libsdl", "app")));
        SaveText(project, "settings.gradle", "settings\n");
        SaveText(IoPath.Join(project, "app"), "build.gradle", "app\n");
        SaveText(IoPath.Join(project, "app", "src", "main"), "AndroidManifest.xml",
            "<manifest/>\n");
        SaveText(IoPath.Join(project, "sdl-java", "org", "libsdl", "app"), "SDLActivity.java",
            "class SDLActivity {}\n");

        Assert.True(ExportTemplates.Create(playerDir, root.Path, TemplateOutput.Install,
            out string createdId, out string createdDir).IsOk);
        Assert.Equal($"{BuildLayout.TemplateIdPrefix}-android64-release-{EngineVersion.Version}",
            createdId);
        ExportTemplate manifest = new ExportTemplate();
        Assert.True(ExportTemplates.LoadManifest(new NativeFileSystem(createdDir), manifest).IsOk);
        Assert.Equal("Android64", manifest.Platform);
        Assert.Equal("libmain.so", manifest.PlayerBinary);
        Assert.Equal("Release", manifest.Config);
        Assert.Equal(5, manifest.Sidecars.Count);
        Assert.Contains("android/sdl-java/org/libsdl/app/SDLActivity.java", manifest.Sidecars);
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, "android", "app", "src", "main",
            "AndroidManifest.xml")), "a part in folders of its own");
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir, "libmain.so")));
        Assert.True(FileSystem.FileExists(IoPath.Join(createdDir,
            BuildLayout.ThirdPartyNotices)));
        Assert.Equal(TemplateIcons.BuiltInSvg("phone"), TemplateIcons.SvgFor(manifest));

        // The player each platform's build makes of a base name.
        Assert.Equal("libmain.so", ExportPlatform.PlayerFile("Android64", "main"));
        Assert.Equal("Player.exe", ExportPlatform.PlayerFile("Win64", "Player"));
        Assert.Equal("Player", ExportPlatform.PlayerFile("Mac64", "Player"));
    }

    [Fact]
    public void FindByResolvesExactAndFallsBackPreferringRelease()
    {
        using Scratch root = new Scratch("scratch_findby_root");
        using Scratch hostDir = new Scratch("scratch_findby_host");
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
        registry.Refresh(root.Path, hostDir.Path);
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
    public void EngineMatchesFlagsAMismatchAndPassesHostAndUnstamped()
    {
        ExportTemplate host = new ExportTemplate();
        ExportTemplates.SynthesizeHost(FileSystem.CurrentDirectory, host);
        Assert.True(ExportTemplates.EngineMatches(host));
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
    public void RemovingATemplateDeletesTheFolderItsManifestNamesNeverAPathFromItsId()
    {
        using Scratch root = new Scratch("scratch_templates_remove_safe");
        using Scratch victim = new Scratch("scratch_templates_victim");
        SaveText(victim.Path, "f.txt", "keep");

        // An id that is a path out of the root names no template there: nothing is deleted.
        Assert.Equal(ErrorCode.NotFound,
            ExportTemplates.Remove(root.Path, "../scratch_templates_victim").Error);
        Assert.True(FileSystem.FileExists(IoPath.Join(victim.Path, "f.txt")));

        // A template whose folder was renamed by hand is still the one removed by its id.
        NativeFileSystem rootFs = new NativeFileSystem(root.Path);
        ExportTemplate t = new ExportTemplate { Id = "web-release", Platform = "Web" };
        Assert.True(ExportTemplates.SaveManifest(rootFs, t,
            "renamed-by-hand/template.xml").IsOk);
        Assert.True(ExportTemplates.Remove(root.Path, "web-release").IsOk);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(root.Path, "renamed-by-hand")));
    }

    [Fact]
    public void ImportingATemplateWhoseIdIsAPathIsRefused()
    {
        using Scratch src = new Scratch("scratch_templates_import_src");
        using Scratch root = new Scratch("scratch_templates_import_root");
        NativeFileSystem srcFs = new NativeFileSystem(src.Path);
        ExportTemplate t = new ExportTemplate { Id = "../escaped", Platform = "Web" };
        Assert.True(ExportTemplates.SaveManifest(srcFs, t).IsOk);
        Assert.Equal(ErrorCode.InvalidArgument,
            ExportTemplates.Import(src.Path, root.Path, out _).Error);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(root.Path, "..", "escaped")));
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
