using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core.Logging;

using static Diligent.Core.SystemPaths;

namespace Diligent.Player.Web;

/// What the player tells the page, and the browser storage behind the user data directory: the
/// calls into player.js, linked with --js-library.
///
/// `[LibraryImport("*")]` names a symbol the wasm module itself exports, as Shell.Web's
/// emscripten entry points do, and every call site is behind an `OperatingSystem.IsBrowser()`
/// guard: .NET resolves an import at its FIRST CALL, so a desktop build that never calls one never
/// resolves it: a run time split, where a compile time one would need a second project.
internal static partial class WebPage
{
    /// `?profile-overlay` in the page's address: the profiler overlay from the start, as the
    /// desktop player's --profile-overlay.
    public static bool WantsProfilerOverlay =>
        OperatingSystem.IsBrowser() && (PageWantsProfilerOverlay() != 0);

    /// Saves outlive the page: the page (wwwroot/main.js) mounted the user data directory (where a
    /// game's save and the user's settings live) over the browser's IndexedDB and loaded what it
    /// stored there before, ahead of Main, because loading is asynchronous and nothing in wasm can
    /// wait for it. This sets what pushes later writes back, and says where the data is.
    public static void KeepUserData()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return;
        }

        UserDataPersister = PersistUserDataNow;
        GlobalLogger.Log(LogLevel.Information,
            $"Player: user data at '{GetUserDataDirectory()}' ({((UserDataPersistent() != 0) ? "kept in the browser's storage" : "in memory for this page")})");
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
}
