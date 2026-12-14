using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core;
using Diligent.Engine.Project;
using Diligent.Engine.Player.DesktopMain;
using Diligent.VFS.Pak;
using Diligent.VFS.Zip;

namespace Diligent.Engine.Player.Android;

/// The ANDROID entry for the player: the shell's activity calls this.
///
/// The game and the engine's data are read in place from the app's APK (assets/Game and
/// assets/Data; the paks stored uncompressed so they are regions of the file), and the user's data
/// and temporary files go to the app's own storage, which the activity names with `--apk`,
/// `--files` and `--cache` and their paths. The rest of the arguments go to the player as on the
/// desktop.
public static class Program
{
    public const string GameFolder = "assets/Game";
    public const string DataFolder = "assets/Data";

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The player's content binds by reflection; see open question 6.")]
    public static int Main(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // The plugins this player links, before the run reads the registry.
        LinkedPlugins.Link();

        string apk = string.Empty;
        string files = string.Empty;
        string cache = string.Empty;
        List<string> rest = [];
        for (int i = 0; i < args.Length; i++)
        {
            if ((i + 1 < args.Length) && (args[i] == "--apk"))
            {
                apk = args[++i];
            }
            else if ((i + 1 < args.Length) && (args[i] == "--files"))
            {
                files = args[++i];
            }
            else if ((i + 1 < args.Length) && (args[i] == "--cache"))
            {
                cache = args[++i];
            }
            else
            {
                rest.Add(args[i]);
            }
        }

        // The user data (saves, settings, profiles) under the app's files folder, and temporary
        // files under its cache: an app has neither HOME nor XDG_DATA_HOME of its own.
        if (!string.IsNullOrEmpty(files))
        {
            Environment.SetEnvironmentVariable("XDG_DATA_HOME", files);
        }

        if (!string.IsNullOrEmpty(cache))
        {
            Environment.SetEnvironmentVariable("TMPDIR", cache);
        }

        if (string.IsNullOrEmpty(apk))
        {
            Console.Error.WriteLine(
                "Player: no --apk: the activity names the app's APK, where the game is");
            return 1;
        }

        PlayerMounts mounts = new PlayerMounts();
        if (MountApk(apk, mounts).IsError)
        {
            return 1;
        }

        return DesktopPlayerMain.Run([.. rest], mounts);
    }

    /// The game, its content pak and the engine's data, from the APK at `apk`.
    public static Result MountApk(string apk, PlayerMounts outMounts)
    {
        ArgumentNullException.ThrowIfNull(outMounts);

        ZipFileSystem game = new ZipFileSystem(apk, GameFolder);
        if (!game.IsValid)
        {
            Console.Error.WriteLine($"Player: the APK '{apk}' did not read: {game.Error}");
            game.Dispose();
            return Result.Fail(ErrorCode.NotFound);
        }

        outMounts.Game = game;

        // The pak is stored, not compressed, so it is read as a region of the APK file; a
        // compressed one would be inflated whole into memory on every open.
        if (game.StoredRegion(ProjectLayout.DistContentPak, out ulong offset, out ulong size))
        {
            outMounts.Content = new PakFileSystem(apk, offset, size);
        }
        else if (game.Exists(ProjectLayout.DistContentPak))
        {
            Console.Error.WriteLine(
                "Player: the game's content pak is compressed in the APK; it must be stored to be read in place (noCompress)");
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        ZipFileSystem data = new ZipFileSystem(apk, DataFolder);
        if (data.IsValid && (data.EntryCount > 0))
        {
            outMounts.Data = data;
        }
        else
        {
            data.Dispose();
        }

        return Result.Ok;
    }
}
