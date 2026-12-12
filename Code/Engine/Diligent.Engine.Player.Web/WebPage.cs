using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;

using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.SystemPaths;

namespace Diligent.Engine.Player.Web;

/// What the player tells the page, and the browser storage behind the user data directory: the
/// calls into player.js, linked with --js-library.
///
/// `[LibraryImport("*")]` names a symbol the wasm module itself exports, as Shell.Web's
/// emscripten entry points do, and every call site is behind an `OperatingSystem.IsBrowser()`
/// guard: .NET resolves an import at its FIRST CALL, so a desktop build that never calls one never
/// resolves it. That is the run time split this port uses in place of Beef's `#if
/// BF_PLATFORM_WASM`.
internal static partial class WebPage
{
    /// `?profile-overlay` in the page's address: the profiler overlay from the start, as the
    /// desktop player's --profile-overlay.
    public static bool WantsProfilerOverlay =>
        OperatingSystem.IsBrowser() && (PageWantsProfilerOverlay() != 0);

    /// Saves outlive the page: the user data directory (where a game's save and the user's
    /// settings live) is mounted over the browser's IndexedDB, and what the page stored there
    /// before is loaded into it, before the game starts reading it. Writers then push changes back
    /// with PersistUserData. Synchronous under ASYNCIFY, as the fetches are.
    public static void MountUserData()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        string directory = GetUserDataDirectory();
        _ = CreateDirectory(directory);
        MountUserDataAt(directory);
        while (UserDataLoaded() == 0)
        {
            Sleep(10);
        }

        UserDataPersister = PersistUserDataNow;
        GlobalLogger.Log(LogLevel.Information,
            $"Player: user data at '{directory}' ({((UserDataPersistent() != 0) ? "kept in the browser's storage" : "in memory for this page")})");
    }

    /// `?trace` in the page's address turns on the input trace: the input path logs what it
    /// receives, which the page shows in a panel over the game, so a phone can show what it sends.
    /// Before the app starts, so before anything reads it.
    public static void ApplyInputTrace()
    {
        if (OperatingSystem.IsBrowser() && (PageWantsInputTrace() != 0))
        {
            Environment.SetEnvironmentVariable("DILIGENT_INPUT_TRACE", "1");
        }
    }

    /// The game is running: the page's loading card can go.
    public static void GameRunning()
    {
        if (OperatingSystem.IsBrowser())
        {
            PageGameRunning();
        }
    }

    /// The game has stopped; `started` says whether it ever ran (a quit) or could not start.
    public static void GameEnded(bool started)
    {
        if (OperatingSystem.IsBrowser())
        {
            PageGameEnded(started ? 1 : 0);
        }
    }

    [LibraryImport("*", EntryPoint = "diligent_mount_user_data",
        StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void MountUserDataAt(string path);

    [LibraryImport("*", EntryPoint = "diligent_user_data_loaded")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int UserDataLoaded();

    [LibraryImport("*", EntryPoint = "diligent_user_data_persistent")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int UserDataPersistent();

    [LibraryImport("*", EntryPoint = "diligent_persist_user_data")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void PersistUserDataNow();

    [LibraryImport("*", EntryPoint = "diligent_page_game_running")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void PageGameRunning();

    [LibraryImport("*", EntryPoint = "diligent_page_game_ended")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void PageGameEnded(int started);

    [LibraryImport("*", EntryPoint = "diligent_page_wants_input_trace")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int PageWantsInputTrace();

    [LibraryImport("*", EntryPoint = "diligent_page_wants_profiler_overlay")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int PageWantsProfilerOverlay();

    [LibraryImport("*", EntryPoint = "emscripten_sleep")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial void Sleep(uint milliseconds);
}

/// Pulling the player's dist files out of the serving folder and into the browser's in memory
/// filesystem.
///
/// WHY THE PLAYER FETCHES AT ALL, when the web samples do not: a sample bakes its data into the
/// package with emcc's --preload-file, because it knows at LINK time exactly what it needs. The
/// player is one generic binary that runs whichever game is served beside it, so its Content.pak
/// cannot be baked in. It fetches instead, and skips anything a build did manage to preload.
///
/// Synchronous, which only works because the link enables ASYNCIFY: emscripten_wget yields to the
/// browser while the request runs and resumes here when it lands. Without that flag these calls
/// hang the page.
internal static partial class WebDist
{
    /// Fetches `name` from the serving folder to the same name locally.
    ///
    /// A file that is already there was preloaded into the package, so this leaves it alone: that
    /// is what lets one entry point serve both a preloaded bundle and a fetched dist.
    public static void Fetch(string name)
    {
        if (FileExists(name))
        {
            return;
        }

        _ = FetchAs(name, name);

        if (!FileExists(name))
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Player: could not fetch '{name}' from the serving folder. Is it next to the player page?");
        }
    }

    /// Fetches `source` and saves it locally as `destination`, answering whether it arrived.
    ///
    /// The rename is the point: it lets a variant file be mounted under the name the loader
    /// already opens, so nothing downstream has to know a variant was chosen.
    public static bool FetchAs(string source, string destination)
    {
        if (OperatingSystem.IsBrowser())
        {
            _ = Wget(source, destination);
        }

        return FileExists(destination);
    }

    /// Returns int, not void: emscripten.h declares it void but libhtml5.a defines it returning
    /// i32, and wasm-ld warns on the mismatch.
    [LibraryImport("*", EntryPoint = "emscripten_wget",
        StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int Wget(string url, string file);
}
