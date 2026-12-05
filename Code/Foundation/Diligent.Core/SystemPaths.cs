using System;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Core;

/// The few things about the host a program has to ask for by name.
///
/// Most of what a system module would carry is the framework here: ticks, core counts, page sizes
/// and file primitives all have counterparts, and the executable's directory is already in
/// Core.IO. What is left is the environment lookup and the folders built on it (the user's home,
/// the per-user data directory).
public static class SystemPaths
{
    /// The application's folder name under the per-user data directory.
    ///
    /// A constant rather than something baked in by the build, since there is no build hook to
    /// bake it with; the property that matters is the same: one place to change it.
    ///
    /// The Beef said "Sedulous". This is the engine's own name, and it is the one string in the
    /// port that decides where a player's saves and settings land on disk, so it is worth being
    /// deliberate about rather than inheriting.
    public const string UserDataDirectoryName = "Diligent";

    /// An environment variable's value, or an error when it is unset.
    ///
    /// Unset and empty are DIFFERENT: a variable set to nothing is a deliberate statement, and
    /// collapsing the two makes it impossible to say which happened. (On Windows the distinction
    /// is the platform's to make and it does not: setting a variable to the empty string there
    /// removes it.)
    ///
    /// A `string?` would carry the same distinction under nullable reference types, and more
    /// cheaply. This is a `Result` because every other fallible query in Core is one, and because
    /// the one thing this function exists to say is which of the two happened.
    public static Result<string> GetEnvironmentVariable(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return value is null ? ErrorCode.NotFound : value;
    }

    /// Sets environment variable <paramref name="name"/> for this process, and so for the
    /// children it spawns after. False when the platform refused it (a browser has no
    /// environment). It cannot reach the shell that launched this process, and a child already
    /// running keeps the environment it started with. It is process-global state, so set it
    /// before the threads that spawn those children, not alongside them.
    public static bool SetEnvironmentVariable(string name, string value)
    {
        if (OperatingSystem.IsBrowser())
        {
            return false;
        }

        try
        {
            Environment.SetEnvironmentVariable(name, value);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// The user's home folder ($HOME, else %USERPROFILE%); empty when neither is set, as in a
    /// browser.
    ///
    /// `SpecialFolder.UserProfile` is those two, each on its own platform, which is what the Beef
    /// spelled out by hand.
    public static string HomeDirectory =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// What makes the user data directory's writes outlive the page, set by the web player (which
    /// mounts the browser's storage over the directory); null everywhere else.
    public static Action? UserDataPersister { get; set; }

    /// What is written under the user data directory is durable at once on a desktop. In a browser
    /// it is in memory until pushed to the page's storage: call this after writing a file there
    /// that must outlive the page, a save or a settings file. It returns at once and the push
    /// finishes in the background. Nothing happens where no persister is set.
    public static void PersistUserData() => UserDataPersister?.Invoke();

    /// Where this application's per-user files belong, with its own folder already joined on.
    ///
    /// XDG_DATA_HOME or ~/.local/share on Linux (on Android, XDG_DATA_HOME, which the app's host
    /// sets to its internal storage, else the temp folder), LOCALAPPDATA on Windows: per user and
    /// machine local. Not the roaming folder on Windows, because a cache or a shader blob
    /// following a user between machines is a slow login rather than a feature.
    ///
    /// That is what `SpecialFolder.LocalApplicationData` is on each platform, which is why the
    /// Beef's conditional ladder is one call here. On Windows it is the folder the system names
    /// rather than the environment variable, so a missing LOCALAPPDATA no longer loses it.
    ///
    /// Falls back to the bare application name when nothing resolves, so the caller always has a
    /// usable relative path rather than an empty string it has to check for.
    public static string GetUserDataDirectory(string appName = UserDataDirectoryName)
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        // An app's host sets XDG_DATA_HOME to its internal storage before anything asks. Without
        // it (a test run from adb's shell, whose HOME is not writable), the temp folder.
        if (root.Length == 0 && OperatingSystem.IsAndroid())
        {
            root = System.IO.Path.GetTempPath();
        }

        return root.Length == 0 ? appName : Path.Join(root, appName);
    }
}
