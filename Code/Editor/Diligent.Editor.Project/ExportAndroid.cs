using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Project;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The Android export: the template carries the player as the library the app loads and the app's
/// Gradle project (android/, SDL's Java glue in android/sdl-java/); the export copies the project
/// into the project's cache, stages what the app carries beside it (the player as libmain.so, the
/// content and the engine's data as assets, the icon as a resource), runs the project's Gradle
/// wrapper with the preset's values and copies the APK or bundle out.
///
/// THE GRADLE PROPERTIES KEEP THEIR NAMES (`-Psedulous...`), because they are the template's: the
/// app project that reads them is a file in `Data`, carried by a template built from it, and
/// renaming the properties here would stop every template already made from building. They are
/// renamed when that project is.
public static class ExportAndroid
{
    /// The template's folder that holds the app's Gradle project.
    public const string TemplateProject = "android/";

    public const string StorePasswordVariable = "ANDROID_KEYSTORE_PASSWORD";

    public const string KeyPasswordVariable = "ANDROID_KEY_PASSWORD";

    /// Whether `platform` is Android's: its export builds an app around the player.
    public static bool IsAndroidPlatform(string platform) =>
        platform == BuildLayout.AndroidPlatform;

    /// Where an Android preset's app is made, kept between exports:
    /// &lt;project&gt;/.cache/android/&lt;preset&gt;, absolute (Gradle reads a relative path against its own
    /// project folder, not this process's).
    public static string WorkDirectory(EditorProject project, ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        string name = ExportStaging.SanitizeName(preset.Name);
        return IoPath.GetFullPath(IoPath.Join(project.Directory, ProjectLayout.CacheDir, "android",
            name));
    }

    /// Why an Android preset cannot export, in `why`, or true when it can: its application id, its
    /// icon, its keystore (there, with its key's alias and its password in
    /// ANDROID_KEYSTORE_PASSWORD), the Android SDK (ANDROID_HOME) Gradle needs, and, given one, a
    /// template carrying the app's project. Checked before anything is cooked.
    public static bool CheckExport(EditorProject project, ExportPreset preset,
        ExportTemplate? template, out string why)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        if (!ExportPreset.CheckAndroidApplicationId(preset.AndroidApplicationId, out why))
        {
            return false;
        }

        if (preset.AndroidIcon.Length > 0)
        {
            if (!preset.AndroidIcon.EndsWith(".png", StringComparison.Ordinal))
            {
                why = $"the app icon '{preset.AndroidIcon}' is not a PNG";
                return false;
            }

            if (!FileSystem.FileExists(IoPath.Join(project.Directory, preset.AndroidIcon)))
            {
                why = $"the app icon '{preset.AndroidIcon}' is not in the project";
                return false;
            }
        }

        if (preset.AndroidKeystore.Length > 0)
        {
            if (!FileSystem.FileExists(IoPath.Join(project.Directory, preset.AndroidKeystore)))
            {
                why = $"the keystore '{preset.AndroidKeystore}' is not there";
                return false;
            }

            if (preset.AndroidKeyAlias.Length == 0)
            {
                why = "a keystore needs the alias of the key that signs";
                return false;
            }

            string? password = Environment.GetEnvironmentVariable(StorePasswordVariable);
            if (string.IsNullOrEmpty(password))
            {
                why = string.Format(CultureInfo.InvariantCulture,
                    "the keystore's password is not given: set {0} (and {1} when the key's own differs)",
                    StorePasswordVariable, KeyPasswordVariable);
                return false;
            }
        }

        string? sdk = Environment.GetEnvironmentVariable("ANDROID_HOME");
        if (string.IsNullOrEmpty(sdk) || !FileSystem.DirectoryExists(sdk))
        {
            why =
                "an Android export runs Gradle, which needs the Android SDK: set ANDROID_HOME to it (in the editor, Preferences > Export > Android SDK)";
            return false;
        }

        if (template != null)
        {
            bool hasProject = false;
            foreach (string sidecar in template.Sidecars)
            {
                hasProject |= sidecar.StartsWith(TemplateProject, StringComparison.Ordinal);
            }

            if (!hasProject)
            {
                why = $"template '{template.Id}' carries no Android app project";
                return false;
            }
        }

        why = string.Empty;
        return true;
    }

    /// Readies the app's build in `workDirectory`: the template's Gradle project in project/, and in
    /// staged/ what the app carries: the player as jniLibs/arm64-v8a/libmain.so, the exported game
    /// (`contentDirectory`: its packs and player.xml) in assets/Game, its shader pack and the
    /// engine's other data (from `dataRoot`) in assets/Data, the template's notices in assets, and
    /// the preset's icon as res/mipmap-xxxhdpi/ic_launcher.png.
    public static Result StageApp(EditorProject project, ExportPreset preset,
        ExportTemplate template, string contentDirectory, string dataRoot, string workDirectory)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(template);
        string gradleProject = IoPath.Join(workDirectory, "project");
        string staged = IoPath.Join(workDirectory, "staged");
        string assets = IoPath.Join(staged, "assets");

        // What the last export staged goes; the project and Gradle's outputs stay, for its next
        // build.
        foreach (string folder in (string[])["jniLibs", "assets", "res"])
        {
            string old = IoPath.Join(staged, folder);
            if (FileSystem.DirectoryExists(old))
            {
                _ = FileSystem.RemoveDirectoryRecursive(old);
            }
        }

        // The app's Gradle project, from the template.
        foreach (string sidecar in template.Sidecars)
        {
            if (!sidecar.StartsWith(TemplateProject, StringComparison.Ordinal))
            {
                continue;
            }

            if (!ExportTemplates.CopyFile(template.Directory, sidecar, gradleProject,
                sidecar[TemplateProject.Length..]))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: the Android project's '{sidecar}' did not copy from template '{template.Id}'");
                return Result.Fail(ErrorCode.NotFound);
            }
        }

        // The player, as the library the app's activity loads.
        if (!ExportTemplates.CopyFile(template.Directory, template.PlayerBinary,
            IoPath.Join(staged, "jniLibs", "arm64-v8a"), "libmain.so"))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The game (its packs and player.xml) in assets/Game; the shader pack the content export
        // staged and the engine's other data in assets/Data, where the player reads them in place.
        string game = IoPath.Join(assets, "Game");
        if (!CopyTree(contentDirectory, game, "Data")
            || !CopyTree(IoPath.Join(contentDirectory, "Data"), IoPath.Join(assets, "Data"))
            || !CopyTree(IoPath.Join(dataRoot, "Engine"), IoPath.Join(assets, "Data", "Engine"),
                "Shaders"))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: the app's assets did not stage under '{assets}'");
            return Result.Fail(ErrorCode.Internal);
        }

        // The report stays beside the dist.
        _ = FileSystem.DeleteFile(IoPath.Join(game, "export-report.txt"));
        foreach (string sidecar in template.Sidecars)
        {
            // The notices, which every app carries.
            if (!sidecar.StartsWith(TemplateProject, StringComparison.Ordinal)
                && !ExportTemplates.CopyFile(template.Directory, sidecar, assets, sidecar))
            {
                return Result.Fail(ErrorCode.NotFound);
            }
        }

        // The launcher icon.
        if ((preset.AndroidIcon.Length > 0)
            && !ExportTemplates.CopyFile(project.Directory, preset.AndroidIcon,
                IoPath.Join(staged, "res", "mipmap-xxxhdpi"), "ic_launcher.png"))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        return Result.Ok;
    }

    /// The Gradle wrapper's arguments for the app staged in `workDirectory`: its project, the
    /// preset's values as properties (id, version, name, orientation, keystore and alias) and the
    /// tasks its package asks for, Debug for a Debug template and Release otherwise.
    public static void GradleArguments(EditorProject project, ExportPreset preset,
        ExportTemplate template, string workDirectory, List<string> outArguments)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(outArguments);
        string variant = (template.Config == "Debug") ? "Debug" : "Release";
        outArguments.Add("-p");
        outArguments.Add(IoPath.Join(workDirectory, "project"));

        // An export leaves no Gradle running.
        outArguments.Add("--no-daemon");
        outArguments.Add("--quiet");
        outArguments.Add($"-PsedulousStaged={IoPath.Join(workDirectory, "staged")}");
        outArguments.Add($"-PsedulousApplicationId={preset.AndroidApplicationId}");
        outArguments.Add(string.Format(CultureInfo.InvariantCulture, "-PsedulousVersionCode={0}",
            preset.AndroidVersionCode));
        outArguments.Add($"-PsedulousVersionName={preset.AndroidVersionName}");
        outArguments.Add(
            $"-PsedulousLabel={((preset.AndroidLabel.Length == 0) ? project.Settings.Name : preset.AndroidLabel)}");
        outArguments.Add($"-PsedulousOrientation={ScreenOrientationOf(project, preset)}");
        if (preset.AndroidKeystore.Length > 0)
        {
            // Absolute, as the work folder is: Gradle would look under its own project.
            string keystore = IoPath.GetFullPath(IoPath.Join(project.Directory,
                preset.AndroidKeystore));
            outArguments.Add($"-PsedulousKeystore={keystore}");
            outArguments.Add($"-PsedulousKeyAlias={preset.AndroidKeyAlias}");
        }

        if (preset.AndroidPackaging != AndroidPackageKind.Bundle)
        {
            outArguments.Add($"assemble{variant}");
        }

        if (preset.AndroidPackaging != AndroidPackageKind.Apk)
        {
            outArguments.Add($"bundle{variant}");
        }
    }

    /// Runs the Gradle wrapper over the app StageApp readied and copies the APK and/or bundle to
    /// `outputDirectory` as &lt;name&gt;.apk / &lt;name&gt;.aab (the preset's player name, else the
    /// project's).
    public static Result BuildApp(EditorProject project, ExportPreset preset,
        ExportTemplate template, string workDirectory, string outputDirectory, ExportResult result)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(result);
        List<string> arguments = [];
        GradleArguments(project, preset, template, workDirectory, arguments);
        string wrapper = IoPath.Join(workDirectory, "project",
            OperatingSystem.IsWindows() ? "gradlew.bat" : "gradlew");
        ProcessResult built = new ProcessResult();
        Process.Run(wrapper, arguments, built);
        if (built.ExitCode != 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: the Android app's Gradle build failed ({built.ExitCode}); it needs a JDK 17 (JAVA_HOME, java on the PATH, or in the editor Preferences > Export > JDK) and, the first time, the network:\n{built.Output}");
            result.Refusal = "the Android app's Gradle build failed (the log has its output)";
            return Result.Fail(ErrorCode.Internal);
        }

        // Gradle's outputs, under the staged folder (the project's build.gradle puts them there).
        string variant = (template.Config == "Debug") ? "debug" : "release";
        string outputs = IoPath.Join(workDirectory, "staged", "gradle", "app", "outputs");
        string name = AppName(project, preset);
        if (preset.AndroidPackaging != AndroidPackageKind.Bundle)
        {
            if (!ExportTemplates.CopyFile(outputs, $"apk/{variant}/app-{variant}.apk",
                outputDirectory, $"{name}.apk"))
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: Gradle made no APK under '{outputs}'");
                return Result.Fail(ErrorCode.NotFound);
            }

            result.FilesStaged++;
        }

        if (preset.AndroidPackaging != AndroidPackageKind.Apk)
        {
            if (!ExportTemplates.CopyFile(outputs, $"bundle/{variant}/app-{variant}.aab",
                outputDirectory, $"{name}.aab"))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Export: Gradle made no bundle under '{outputs}'");
                return Result.Fail(ErrorCode.NotFound);
            }

            result.FilesStaged++;
        }

        return Result.Ok;
    }

    /// android:screenOrientation for how the game is held: the preset's own, else the project's.
    public static string ScreenOrientationOf(EditorProject project, ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        ScreenOrientation held = preset.OverridesOrientation
            ? preset.Orientation
            : project.Settings.Orientation;
        return held switch
        {
            ScreenOrientation.Landscape => "userLandscape",
            ScreenOrientation.Portrait => "userPortrait",

            // Any: as the phone is held.
            _ => "fullUser",
        };
    }

    /// The file name the app's APK or bundle takes in the dist: the preset's player name, else the
    /// project's, without what a desktop player's name carries.
    public static string AppName(EditorProject project, ExportPreset preset)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        return ExportStaging.SanitizeName((preset.PlayerName.Length == 0)
            ? project.Settings.Name
            : preset.PlayerName);
    }

    /// Copies every file under `from` to `to`, folders made as needed, leaving out the top-level
    /// folder `skip` (empty: none). False when a file does not copy.
    private static bool CopyTree(string from, string to, string skip = "")
    {
        if (!FileSystem.DirectoryExists(from) || !FileSystem.CreateDirectory(to))
        {
            return false;
        }

        List<string> files = [];
        List<string> folders = [];
        _ = FileSystem.ListDirectory(from, (name, isDirectory) =>
        {
            string entry = name.ToString();
            if ((skip.Length > 0) && (entry == skip))
            {
                return;
            }

            (isDirectory ? folders : files).Add(entry);
        });

        foreach (string file in files)
        {
            if (!ExportTemplates.CopyFile(from, file, to, file))
            {
                return false;
            }
        }

        foreach (string folder in folders)
        {
            if (!CopyTree(IoPath.Join(from, folder), IoPath.Join(to, folder)))
            {
                return false;
            }
        }

        return true;
    }
}
