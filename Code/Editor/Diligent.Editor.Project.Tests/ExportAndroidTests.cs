using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// The Android export: a preset checked before anything cooks, the app staged for Gradle with the
/// preset's values, and the whole export through a stand-in for the template's Gradle wrapper.
///
/// THE LAST OF THE BEEF'S CASES IS Editor.Core's: the editor's own Android SDK and JDK standing in
/// for the environment's is `ExportToolEnvironment` over `EditorExportSettings`, both that row's.
[Collection("EditorProjectExport")]
public sealed class ExportAndroidTests
{
    [Fact]
    public void AnAndroidPresetIsCheckedBeforeAnythingCooks()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_android_check");
        using Scratch sdk = new Scratch("scratch_android_check_sdk");
        Assert.True(FileSystem.CreateDirectory(sdk.Path));
        using ScopedVariable home = new ScopedVariable("ANDROID_HOME", sdk.Path);
        using ScopedVariable password =
            new ScopedVariable(ExportAndroid.StorePasswordVariable, string.Empty);

        ExportPreset preset = new ExportPreset { Name = "Android", Platform = "Android64" };
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out string why));
        Assert.Contains("application id", why, StringComparison.Ordinal);
        preset.AndroidApplicationId = "com.studio.game";
        Assert.True(ExportAndroid.CheckExport(fx.Project, preset, null, out why), why);

        preset.AndroidIcon = "icon.jpg";
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
        Assert.Contains("not a PNG", why, StringComparison.Ordinal);
        preset.AndroidIcon = "icon.png";
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
        Assert.Contains("not in the project", why, StringComparison.Ordinal);
        SaveText(fx.ProjectDirectory, "icon.png", "png");
        Assert.True(ExportAndroid.CheckExport(fx.Project, preset, null, out why), why);

        // A keystore: there, with its key's alias, and its password in the environment.
        preset.AndroidKeystore = "release.jks";
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
        Assert.Contains("is not there", why, StringComparison.Ordinal);
        SaveText(fx.ProjectDirectory, "release.jks", "keys");
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
        Assert.Contains("alias", why, StringComparison.Ordinal);
        preset.AndroidKeyAlias = "upload";
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
        Assert.Contains(ExportAndroid.StorePasswordVariable, why, StringComparison.Ordinal);
        using (ScopedVariable given =
            new ScopedVariable(ExportAndroid.StorePasswordVariable, "secret"))
        {
            Assert.True(ExportAndroid.CheckExport(fx.Project, preset, null, out why), why);
        }

        preset.AndroidKeystore = string.Empty;

        // The SDK Gradle needs.
        using (ScopedVariable none =
            new ScopedVariable("ANDROID_HOME", IoPath.Join(sdk.Path, "missing")))
        {
            Assert.False(ExportAndroid.CheckExport(fx.Project, preset, null, out why));
            Assert.Contains("ANDROID_HOME", why, StringComparison.Ordinal);
        }

        // A template carrying no app project.
        ExportTemplate bare = new ExportTemplate { Id = "bare" };
        bare.Sidecars.Add(BuildLayout.ThirdPartyNotices);
        Assert.False(ExportAndroid.CheckExport(fx.Project, preset, bare, out why));
        Assert.Contains("no Android app project", why, StringComparison.Ordinal);

        // ExportOne refuses such a preset before it cooks: no Cooked-android appears.
        using Scratch templates = new Scratch("scratch_android_check_templates");
        FakeTemplate(new ExportTemplate(), IoPath.Join(templates.Path, "android-test"), "Release",
            "#!/bin/sh\n");
        fx.Templates.Refresh(templates.Path, fx.ToolDirectory);
        preset.TemplateId = "android-test";
        preset.AndroidApplicationId = "game";
        ExportResult result = new ExportResult();
        Assert.True(ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
            fx.OutRoot, ExportProjectFixture.DataRootPath(), false, result).IsError);
        Assert.Contains("application id", result.Refusal, StringComparison.Ordinal);
        Assert.False(
            FileSystem.DirectoryExists(IoPath.Join(fx.ProjectDirectory, "Cooked-android")));
    }

    [Fact]
    public void AnAndroidAppIsStagedForGradleAndGivenThePresetsValues()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_android_stage");
        fx.Project.Settings.Name = "Stage Test";
        using Scratch templateDir = new Scratch("scratch_android_stage_template");
        using Scratch contentDir = new Scratch("scratch_android_stage_content");
        using Scratch dataRoot = new Scratch("scratch_android_stage_data");
        SaveText(IoPath.Join(fx.ProjectDirectory, "Branding"), "icon.png", "png");

        ExportTemplate template = new ExportTemplate();
        FakeTemplate(template, templateDir.Path, "Release", "#!/bin/sh\n");
        SaveText(contentDir.Path, ProjectLayout.DistContentPak, "pak");
        SaveText(contentDir.Path, ProjectLayout.DistManifestFile, "<root/>");
        SaveText(contentDir.Path, "export-report.txt", "report");
        SaveText(IoPath.Join(contentDir.Path, "Data", "Engine", "Shaders"), "shaders.dpak",
            "dpak");
        SaveText(IoPath.Join(dataRoot.Path, "Engine", "Fonts"), "face.ttf", "ttf");
        SaveText(IoPath.Join(dataRoot.Path, "Engine", "Shaders"), "source.hlsl", "hlsl");

        ExportPreset preset = new ExportPreset
        {
            Name = "Phone",
            Platform = "Android64",
            AndroidApplicationId = "com.studio.stage",
            AndroidVersionCode = 7,
            AndroidVersionName = "2.1",
            AndroidIcon = "Branding/icon.png",
            OverridesOrientation = true,
            Orientation = ScreenOrientation.Landscape,
        };
        string work = ExportAndroid.WorkDirectory(fx.Project, preset);
        Assert.EndsWith(IoPath.Join("android", "Phone"), work, StringComparison.Ordinal);
        Assert.True(ExportAndroid.StageApp(fx.Project, preset, template, contentDir.Path,
            dataRoot.Path, work).IsOk);

        NativeFileSystem workFs = new NativeFileSystem(work);
        Assert.True(workFs.Exists("project/settings.gradle"));
        Assert.True(workFs.Exists("project/app/build.gradle"));
        Assert.True(workFs.Exists(OperatingSystem.IsWindows()
            ? "project/gradlew.bat"
            : "project/gradlew"));
        Assert.True(workFs.Exists("staged/jniLibs/arm64-v8a/libmain.so"));
        Assert.True(workFs.Exists($"staged/assets/Game/{ProjectLayout.DistContentPak}"));
        Assert.True(workFs.Exists($"staged/assets/Game/{ProjectLayout.DistManifestFile}"));
        Assert.False(workFs.Exists("staged/assets/Game/export-report.txt"));
        Assert.False(FileSystem.DirectoryExists(
            IoPath.Join(work, "staged", "assets", "Game", "Data")));
        Assert.True(workFs.Exists("staged/assets/Data/Engine/Shaders/shaders.dpak"));
        Assert.True(workFs.Exists("staged/assets/Data/Engine/Fonts/face.ttf"));
        Assert.False(workFs.Exists("staged/assets/Data/Engine/Shaders/source.hlsl"),
            "the pack stands in for them");
        Assert.True(workFs.Exists($"staged/assets/{BuildLayout.ThirdPartyNotices}"));
        Assert.True(workFs.Exists("staged/res/mipmap-xxxhdpi/ic_launcher.png"));

        // Gradle's arguments: the preset's values, and a release APK from a release template.
        List<string> arguments = [];
        ExportAndroid.GradleArguments(fx.Project, preset, template, work, arguments);
        Assert.Contains("-PsedulousApplicationId=com.studio.stage", arguments);
        Assert.Contains("-PsedulousVersionCode=7", arguments);
        Assert.Contains("-PsedulousVersionName=2.1", arguments);
        Assert.Contains("-PsedulousLabel=Stage Test", arguments);
        Assert.Contains("-PsedulousOrientation=userLandscape", arguments);
        Assert.Contains("assembleRelease", arguments);
        Assert.DoesNotContain("bundleRelease", arguments);
        Assert.DoesNotContain("-PsedulousKeyAlias=", arguments);

        preset.AndroidPackaging = AndroidPackageKind.Both;
        preset.AndroidLabel = "Stage";
        preset.AndroidKeystore = "keys/release.jks";
        preset.AndroidKeyAlias = "upload";
        preset.OverridesOrientation = false;
        arguments.Clear();
        ExportAndroid.GradleArguments(fx.Project, preset, template, work, arguments);
        Assert.Contains("assembleRelease", arguments);
        Assert.Contains("bundleRelease", arguments);
        Assert.Contains("-PsedulousLabel=Stage", arguments);
        Assert.Contains("-PsedulousOrientation=fullUser", arguments);
        Assert.Contains(
            $"-PsedulousKeystore={IoPath.GetFullPath(IoPath.Join(fx.ProjectDirectory, "keys/release.jks"))}",
            arguments);
        Assert.Contains("-PsedulousKeyAlias=upload", arguments);

        preset.AndroidPackaging = AndroidPackageKind.Bundle;
        ExportTemplate debugTemplate = new ExportTemplate();
        FakeTemplate(debugTemplate, templateDir.Path, "Debug", "#!/bin/sh\n");
        arguments.Clear();
        ExportAndroid.GradleArguments(fx.Project, preset, debugTemplate, work, arguments);
        Assert.Contains("bundleDebug", arguments);
        Assert.DoesNotContain("assembleDebug", arguments);

        // A second staging replaces what the first staged.
        preset.AndroidIcon = string.Empty;
        Assert.True(ExportAndroid.StageApp(fx.Project, preset, template, contentDir.Path,
            dataRoot.Path, work).IsOk);
        Assert.False(workFs.Exists("staged/res/mipmap-xxxhdpi/ic_launcher.png"));
        _ = FileSystem.RemoveDirectoryRecursive(work);
    }

    /// Gradle reads a relative path against its own project folder, so the staged folder and the
    /// keystore would be looked for under it: from a project opened by a relative path (the
    /// command-line exporter's usual way), both reach it absolute.
    [Fact]
    public void AnAndroidAppsPathsReachGradleAbsoluteFromAProjectOpenedByARelativePath()
    {
        const string Dir = "scratch_android_relative_proj";
        _ = FileSystem.RemoveDirectoryRecursive(Dir);
        try
        {
            // No language and no plugin: the fake template has none.
            Assert.True(EditorProject.Create(Dir, "Relative", [], []).IsOk);
            using EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            ExportPreset preset = new ExportPreset
            {
                Name = "Phone",
                Platform = "Android64",
                AndroidKeystore = "release.jks",
                AndroidKeyAlias = "upload",
            };
            string work = ExportAndroid.WorkDirectory(project, preset);
            Assert.StartsWith(FileSystem.CurrentDirectory, work, StringComparison.Ordinal);
            ExportTemplate template = new ExportTemplate { Config = "Release" };
            List<string> arguments = [];
            ExportAndroid.GradleArguments(project, preset, template, work, arguments);
            int checkedPaths = 0;
            foreach (string argument in arguments)
            {
                if (argument.StartsWith("-PsedulousStaged=", StringComparison.Ordinal)
                    || argument.StartsWith("-PsedulousKeystore=", StringComparison.Ordinal))
                {
                    Assert.Contains(FileSystem.CurrentDirectory, argument,
                        StringComparison.Ordinal);
                    checkedPaths++;
                }
            }

            Assert.Equal(2, checkedPaths);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    /// The whole export with a stand-in for Gradle: a wrapper that makes the APK where Gradle puts
    /// it and writes down the arguments it had. On Windows it is a .bat, which is what the export
    /// looks for there; the Beef's case was Linux only.
    [Fact]
    public void AnAndroidPresetExportsItsAppThroughTheTemplatesGradleWrapper()
    {
        using ExportProjectFixture fx = new ExportProjectFixture("scratch_android_export");
        fx.Project.Settings.Name = "Sky Test";
        Assert.True(fx.Project.SaveSettings().IsOk);
        using Scratch sdk = new Scratch("scratch_android_export_sdk");
        using Scratch templates = new Scratch("scratch_android_export_templates");
        Assert.True(FileSystem.CreateDirectory(sdk.Path));
        using ScopedVariable home = new ScopedVariable("ANDROID_HOME", sdk.Path);

        ExportPreset preset = new ExportPreset
        {
            Name = "Phone",
            Platform = "Android64",
            OutputSubdir = "android",
            TemplateId = "android-test",
            AndroidApplicationId = "com.studio.sky",
        };

        // The work folder the export will stage into, which is the preset's and known in advance:
        // the stand-in wrapper writes its APK there. The Beef's script read the staged folder out
        // of its own arguments; a Windows batch file cannot do that reliably, and what this case is
        // about is the export RUNNING the wrapper and collecting what it made.
        string work = ExportAndroid.WorkDirectory(fx.Project, preset);
        _ = FileSystem.RemoveDirectoryRecursive(work);
        string bundle = IoPath.Join(templates.Path, "android-test");
        FakeTemplate(new ExportTemplate(), bundle, "Release", WrapperScript(work));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(IoPath.Join(bundle, "android", "gradlew"),
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead
                | UnixFileMode.OtherExecute);
        }

        fx.Templates.Refresh(templates.Path, fx.ToolDirectory);

        ExportResult result = new ExportResult();

        // The engine's lines are captured so a failure here says what the export said: the Beef
        // asserted on the Refusal alone, which is empty for anything but a refusal.
        EditorLogBuffer log = new EditorLogBuffer(512);
        GlobalLogger.Init(log);
        Core.Result exported;
        try
        {
            exported = ExportDriver.ExportOne(fx.Project, preset, fx.Templates, fx.Builders,
                fx.OutRoot, ExportProjectFixture.DataRootPath(), false, result);
        }
        finally
        {
            GlobalLogger.Shutdown();
        }

        Assert.True(exported.IsOk, Said(log, result));

        // The dist is the app; the game went inside it.
        NativeFileSystem dist = new NativeFileSystem(result.OutputDirectory);
        Assert.True(dist.Exists("Sky-Test.apk"));
        Assert.False(dist.Exists(ProjectLayout.DistContentPak));
        Assert.False(dist.Exists("libmain.so"));
        NativeFileSystem workFs = new NativeFileSystem(work);
        Assert.True(workFs.Exists($"staged/assets/Game/{ProjectLayout.DistContentPak}"));
        Assert.True(workFs.Exists($"staged/assets/Game/{ProjectLayout.DistManifestFile}"));
        Assert.True(workFs.Exists("staged/assets/Data/Engine/Shaders/shaders.dpak"));
        string said = File.ReadAllText(IoPath.Join(work, "staged", "gradle-arguments.txt"));
        Assert.Contains("-PsedulousApplicationId=com.studio.sky", said, StringComparison.Ordinal);
        Assert.Contains("assembleRelease", said, StringComparison.Ordinal);
        Assert.Contains("--no-daemon", said, StringComparison.Ordinal);
        _ = FileSystem.RemoveDirectoryRecursive(work);
    }

    /// What the export said, for a failure's message.
    private static string Said(EditorLogBuffer log, ExportResult result)
    {
        List<EditorLogEntry> entries = [];
        _ = log.CollectSince(0, entries);
        System.Text.StringBuilder text = new System.Text.StringBuilder(result.Refusal);
        foreach (EditorLogEntry entry in entries)
        {
            if (entry.Level >= LogLevel.Warning)
            {
                _ = text.AppendLine().Append(entry.Category).Append(": ").Append(entry.Message);
            }
        }

        return text.ToString();
    }

    /// A wrapper that stands in for Gradle: it makes the APK where Gradle puts it and writes down
    /// the arguments it had.
    private static string WrapperScript(string work)
    {
        string staged = IoPath.Join(work, "staged");
        if (OperatingSystem.IsWindows())
        {
            return $"""
                @echo off
                mkdir "{staged}\gradle\app\outputs\apk\release" 2>nul
                echo apk > "{staged}\gradle\app\outputs\apk\release\app-release.apk"
                echo %* > "{staged}\gradle-arguments.txt"

                """;
        }

        return $"""
            #!/bin/sh
            mkdir -p "{staged}/gradle/app/outputs/apk/release"
            echo apk > "{staged}/gradle/app/outputs/apk/release/app-release.apk"
            printf '%s\n' "$@" > "{staged}/gradle-arguments.txt"

            """;
    }

    /// An Android template on disk: the player library, the notices and a Gradle project whose
    /// wrapper (`gradlew`, the given script) stands in for Gradle.
    private static void FakeTemplate(ExportTemplate template, string dir, string config,
        string wrapper)
    {
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        SaveText(dir, "libmain.so", "ELF");
        SaveText(dir, BuildLayout.ThirdPartyNotices, "notices");
        SaveText(IoPath.Join(dir, "android"), "settings.gradle", "// settings");
        SaveText(IoPath.Join(dir, "android", "app"), "build.gradle", "// app");

        // The wrapper the export runs: a .bat on Windows, as the export looks for there.
        SaveText(IoPath.Join(dir, "android"),
            OperatingSystem.IsWindows() ? "gradlew.bat" : "gradlew", wrapper);
        template.Id = "android-test";
        template.Platform = "Android64";
        template.Config = config;
        template.PlayerBinary = "libmain.so";
        template.Directory = dir;
        template.Sidecars.Clear();
        template.Sidecars.Add(BuildLayout.ThirdPartyNotices);
        template.Sidecars.Add("android/settings.gradle");
        template.Sidecars.Add("android/app/build.gradle");
        template.Sidecars.Add(OperatingSystem.IsWindows()
            ? "android/gradlew.bat"
            : "android/gradlew");
        Assert.True(ExportTemplates.SaveManifest(new NativeFileSystem(dir), template).IsOk);
    }

    private static void SaveText(string dir, string name, string text)
    {
        string path = IoPath.Join(dir, name);
        string? parent = IoPath.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent))
        {
            _ = System.IO.Directory.CreateDirectory(parent);
        }

        File.WriteAllText(path, text);
    }

    /// An environment variable set for a scope and put back after it.
    private sealed class ScopedVariable : IDisposable
    {
        private readonly string m_name;
        private readonly string? m_was;

        public ScopedVariable(string name, string value)
        {
            m_name = name;
            m_was = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose() => Environment.SetEnvironmentVariable(m_name, m_was);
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

/// THE EXPORT CASES RUN SERIAL: each stands up a project, cooks through a real CookDriver with its
/// own job system, and the shader pack step holds the DXC compiler, which is one per process.
[CollectionDefinition("EditorProjectExport", DisableParallelization = true)]
public sealed class EditorProjectExportCollection;
