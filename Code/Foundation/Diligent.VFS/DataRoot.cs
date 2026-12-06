using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Path = Diligent.Core.IO.Path;

namespace Diligent.VFS;

/// Finds the data root: the directory holding runtime assets, identified by a marker file.
///
/// Discovery is anchored at the EXECUTABLE, then falls back to the working directory. The working
/// directory is unreliable on its own, since an application launched from a menu or a desktop
/// entry inherits whatever directory the launcher was in.
///
/// One runtime-discovered root replaces per-asset compile-time paths and behaves the same in a
/// source checkout and a shipped build. Mounting it is two lines:
///
///     NativeFileSystem dataFs = new NativeFileSystem(DataRoot.FindDataRoot());
///     vfs.Mount("data", dataFs);
///
/// The Beef put these in a nameless static, free functions; C# has none, so they live on a static
/// class a caller brings in with `using static` where it wants the bare names.
public static class DataRoot
{
    /// The file that marks a directory as a data root.
    public const string DataRootMarker = ".dataroot";

    /// The command line override every entry point honours.
    public const string DataRootArgument = "--data-root";

    public static bool IsDataRoot(string directory) =>
        FileSystem.FileExists(Path.Join(directory, DataRootMarker));

    /// Walks up from a directory, returning the first "&lt;ancestor&gt;/Data" that is a data
    /// root, or empty.
    ///
    /// The first iteration also covers "&lt;startDirectory&gt;/Data", which is the relocated
    /// distribution case where Data sits beside the executable.
    public static string FindDataRootFrom(string startDirectory)
    {
        string directory = startDirectory ?? string.Empty;
        while (directory.Length != 0)
        {
            string candidate = Path.Join(directory, "Data");
            if (IsDataRoot(candidate))
            {
                return candidate;
            }

            string parent = Path.Parent(directory).ToString();
            if (parent.Length == directory.Length)
            {
                break; // a root that is its own parent
            }

            directory = parent;
        }

        return string.Empty;
    }

    /// The data root, or empty when there is none. Searched from the executable's directory
    /// first, then the working directory.
    public static string FindDataRoot()
    {
        string found = FindDataRootFrom(FileSystem.ExecutableDirectory);
        if (found.Length != 0)
        {
            return found;
        }

        found = FindDataRootFrom(FileSystem.CurrentDirectory);
        if (found.Length != 0)
        {
            return found;
        }

        // Loud, not silent, and an ERROR rather than a warning: there is no compile time
        // fallback, so a botched extraction otherwise surfaces as unexplained missing assets.
        // Naming what was searched makes the fix self-service.
        GlobalLogger.Log(LogLevel.Error,
            $"VFS: no data root found. Searched up from the executable directory '{FileSystem.ExecutableDirectory}' and the working directory '{FileSystem.CurrentDirectory}' for a Data/{DataRootMarker} marker. Put Data beside the executable, or pass {DataRootArgument} <dir>.");

        return string.Empty;
    }

    /// The override from a command line, or empty when it is absent or given without a value.
    ///
    /// Both spellings, because a launcher writes one and a person types the other.
    public static string DataRootFromArguments(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        for (int i = 0; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (argument == DataRootArgument)
            {
                return i + 1 < arguments.Count ? arguments[i + 1] : string.Empty;
            }

            if (argument.StartsWith(DataRootArgument + "=", StringComparison.Ordinal))
            {
                return argument[(DataRootArgument.Length + 1)..];
            }
        }

        return string.Empty;
    }

    /// The data root: an explicit override where there is one, otherwise the discovery walk.
    ///
    /// The override is VALIDATED. A directory without the marker is refused rather than used,
    /// because a mistyped path that silently becomes the root fails later and further away, on
    /// the first asset that is not where it should be.
    public static string ResolveDataRoot(string overrideDirectory)
    {
        if (!string.IsNullOrEmpty(overrideDirectory))
        {
            if (IsDataRoot(overrideDirectory))
            {
                return overrideDirectory;
            }

            GlobalLogger.Log(LogLevel.Error,
                $"VFS: {DataRootArgument} '{overrideDirectory}' is not a data root, since it holds no {DataRootMarker} marker.");

            return string.Empty;
        }

        return FindDataRoot();
    }

    /// The entry point form: the override from the command line, else the discovery walk.
    public static string ResolveDataRoot(IReadOnlyList<string> arguments) =>
        ResolveDataRoot(DataRootFromArguments(arguments));

    /// Joins a data-root-relative path onto a root. An empty root gives back the relative path
    /// unchanged, so a caller can pass FindDataRoot straight through and keep a fallback for the
    /// empty case.
    public static string DataPath(string dataRoot, string relative) =>
        string.IsNullOrEmpty(dataRoot) ? relative : Path.Join(dataRoot, relative);
}
