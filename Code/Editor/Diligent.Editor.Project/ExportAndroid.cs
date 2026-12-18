using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Project;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The Android export: the game's own player is published for it (PlayerProject), the library the
/// app loads, and the publish puts the app's Gradle project beside it; the export copies the project
/// into the project's cache, stages what the app carries beside it (the player as libmain.so, the
/// content and the engine's data as assets, the icon as a resource), runs the project's Gradle
/// wrapper with the preset's values and copies the APK or bundle out.
///
/// The Gradle properties (`-Pdiligent...`) are the app project's, which comes with the Android
/// player (Code/Player/Diligent.Player.Android/app), so a rename here goes with a rename there.
public static class ExportAndroid
{
    /// The variable that names the Android NDK, which the player is built with.
    public const string NdkVariable = "ANDROID_NDK_HOME";

    /// The third-party notices every player carries, and every app in its assets.
    public const string NoticesFile = "THIRD-PARTY-NOTICES.txt";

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
    /// ANDROID_KEYSTORE_PASSWORD), the Android SDK (ANDROID_HOME) Gradle needs, and the NDK the
    /// player is built with (FindNdk). Checked before anything is cooked.
    public static bool CheckExport(EditorProject project, ExportPreset preset, out string why)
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

        if (!FindNdk(sdk, out _))
        {
            why = string.Format(CultureInfo.InvariantCulture,
                "an Android export builds the player with the Android NDK: set {0} to it, or install one under the SDK's ndk/",
                NdkVariable);
            return false;
        }

        why = string.Empty;
        return true;
    }

    /// The Android NDK: ANDROID_NDK_HOME when it names one, else the newest under the SDK's ndk/
    /// (`sdk`, ANDROID_HOME). An NDK is a folder with the LLVM toolchain the player links with.
    public static bool FindNdk(string sdk, out string ndk)
    {
        ndk = Environment.GetEnvironmentVariable(NdkVariable) ?? string.Empty;
        if ((ndk.Length > 0) && IsNdk(ndk))
        {
            return true;
        }

        ndk = string.Empty;
        string root = IoPath.Join(sdk, "ndk");
        if (string.IsNullOrEmpty(sdk) || !FileSystem.DirectoryExists(root))
        {
            return false;
        }

        Version newest = new Version(0, 0);
        foreach (string candidate in System.IO.Directory.GetDirectories(root))
        {
            if (Version.TryParse(IoPath.GetFileName(candidate), out Version? version)
                && (version > newest) && IsNdk(candidate))
            {
                newest = version;
                ndk = candidate;
            }
        }

        return ndk.Length > 0;
    }

    private static bool IsNdk(string folder) =>
        FileSystem.DirectoryExists(IoPath.Join(folder, "toolchains", "llvm", "prebuilt"));

    /// Readies the app's build in `workDirectory`: the Gradle project the player's publish
    /// (`publishDirectory`) put beside it in project/, and in staged/ what the app carries: the
    /// player as jniLibs/arm64-v8a/libmain.so, the exported game (`contentDirectory`: its packs and
    /// player.xml) in assets/Game, its shader pack and the engine's other data (from `dataRoot`) in
    /// assets/Data, the player's notices in assets, and the preset's icon as
    /// res/mipmap-xxxhdpi/ic_launcher.png.
    public static Result StageApp(EditorProject project, ExportPreset preset,
        string publishDirectory, string contentDirectory, string dataRoot, string workDirectory)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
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

        // The app's Gradle project, from beside the published player.
        if (!CopyTree(IoPath.Join(publishDirectory, PlayerProject.AndroidAppFolder), gradleProject))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: the published player has no app project in '{PlayerProject.AndroidAppFolder}/'");
            return Result.Fail(ErrorCode.NotFound);
        }

        // The player, as the library the app's activity loads.
        if (!ExportFiles.CopyFile(publishDirectory, PlayerProject.AndroidLibrary,
            IoPath.Join(staged, "jniLibs", "arm64-v8a"), PlayerProject.AndroidLibrary))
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
        // The notices, which every app carries, as the published player has them.
        if (!ExportFiles.CopyFile(publishDirectory, NoticesFile, assets, NoticesFile))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The launcher icon.
        if ((preset.AndroidIcon.Length > 0)
            && !ExportFiles.CopyFile(project.Directory, preset.AndroidIcon,
                IoPath.Join(staged, "res", "mipmap-xxxhdpi"), "ic_launcher.png"))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        return Result.Ok;
    }

    /// The Gradle wrapper's arguments for the app staged in `workDirectory`: its project, the
    /// preset's values as properties (id, version, name, orientation, keystore and alias) and the
    /// tasks its package asks for, Debug for a Debug preset and Release otherwise.
    public static void GradleArguments(EditorProject project, ExportPreset preset,
        string workDirectory, List<string> outArguments)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(outArguments);
        string variant = (preset.EffectiveConfig == "Debug") ? "Debug" : "Release";
        outArguments.Add("-p");
        outArguments.Add(IoPath.Join(workDirectory, "project"));

        // An export leaves no Gradle running.
        outArguments.Add("--no-daemon");
        outArguments.Add("--quiet");
        outArguments.Add($"-PdiligentStaged={IoPath.Join(workDirectory, "staged")}");
        outArguments.Add($"-PdiligentApplicationId={preset.AndroidApplicationId}");
        outArguments.Add(string.Format(CultureInfo.InvariantCulture, "-PdiligentVersionCode={0}",
            preset.AndroidVersionCode));
        outArguments.Add($"-PdiligentVersionName={preset.AndroidVersionName}");
        outArguments.Add(
            $"-PdiligentLabel={((preset.AndroidLabel.Length == 0) ? project.Settings.Name : preset.AndroidLabel)}");
        outArguments.Add($"-PdiligentOrientation={ScreenOrientationOf(project, preset)}");
        if (preset.AndroidKeystore.Length > 0)
        {
            // Absolute, as the work folder is: Gradle would look under its own project.
            string keystore = IoPath.GetFullPath(IoPath.Join(project.Directory,
                preset.AndroidKeystore));
            outArguments.Add($"-PdiligentKeystore={keystore}");
            outArguments.Add($"-PdiligentKeyAlias={preset.AndroidKeyAlias}");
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
        string workDirectory, string outputDirectory, ExportResult result)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(result);
        List<string> arguments = [];
        GradleArguments(project, preset, workDirectory, arguments);
        // Through sh elsewhere: the wrapper is gradlew.sh, and a copy out of the player's package
        // has lost its execute bit.
        ProcessResult built = new ProcessResult();
        if (OperatingSystem.IsWindows())
        {
            Process.Run(IoPath.Join(workDirectory, "project", "gradlew.bat"), arguments, built);
        }
        else
        {
            arguments.Insert(0, IoPath.Join(workDirectory, "project", "gradlew.sh"));
            Process.Run("sh", arguments, built);
        }
        if (built.ExitCode != 0)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Export: the Android app's Gradle build failed ({built.ExitCode}); it needs a JDK 17 (JAVA_HOME, java on the PATH, or in the editor Preferences > Export > JDK) and, the first time, the network:\n{built.Output}");
            result.Refusal = "the Android app's Gradle build failed (the log has its output)";
            return Result.Fail(ErrorCode.Internal);
        }

        // Gradle's outputs, under the staged folder (the project's build.gradle puts them there).
        string variant = (preset.EffectiveConfig == "Debug") ? "debug" : "release";
        string outputs = IoPath.Join(workDirectory, "staged", "gradle", "app", "outputs");
        string name = AppName(project, preset);
        if (preset.AndroidPackaging != AndroidPackageKind.Bundle)
        {
            if (!ExportFiles.CopyFile(outputs, $"apk/{variant}/app-{variant}.apk",
                outputDirectory, $"{name}.apk"))
            {
                GlobalLogger.Log(LogLevel.Error, $"Export: Gradle made no APK under '{outputs}'");
                return Result.Fail(ErrorCode.NotFound);
            }

            result.FilesStaged++;
        }

        if (preset.AndroidPackaging != AndroidPackageKind.Apk)
        {
            if (!ExportFiles.CopyFile(outputs, $"bundle/{variant}/app-{variant}.aab",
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
            if (!ExportFiles.CopyFile(from, file, to, file))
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
