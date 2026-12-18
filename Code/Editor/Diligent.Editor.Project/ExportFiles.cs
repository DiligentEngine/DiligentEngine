using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// A plugin a player links: its id and the version its manifest names.
public sealed class PlayerPlugin
{
    public string Id = string.Empty;

    public string Version = string.Empty;
}

/// The file work an export does: copying files and trees into a dist or a build folder, and asking
/// a player which plugins it links.
public static class ExportFiles
{
    /// The plugins in a player's --plugins output, one `id|version` line each, appended. A line
    /// without the bar is not one (an older player, asked as ReadPlayerPlugins asks, prints its
    /// version instead).
    public static void ParsePlugins(string lines, List<PlayerPlugin> outPlugins)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(outPlugins);
        foreach (string raw in lines.Split('\n'))
        {
            string line = raw.Trim();
            int bar = line.IndexOf('|', StringComparison.Ordinal);
            if (bar <= 0)
            {
                continue;
            }

            outPlugins.Add(new PlayerPlugin
            {
                Id = line[..bar],
                Version = line[(bar + 1)..],
            });
        }
    }

    /// The plugins the player at `playerPath` links, appended: it is run for its --plugins, with
    /// --version after it, so a player from before the flag prints its version and lists nothing
    /// rather than starting a game. None for a player that does not run here.
    public static void ReadPlayerPlugins(string playerPath, List<PlayerPlugin> outPlugins)
    {
        ProcessResult result = new ProcessResult();
        Process.Run(playerPath, ["--plugins", "--version"], result);
        if (result.ExitCode == 0)
        {
            ParsePlugins(result.Output, outPlugins);
        }
    }

    /// A file copied between directories; the caller's names.
    public static bool CopyFile(string sourceDirectory, string sourceName, string destinationDirectory,
        string destinationName)
    {
        string source = IoPath.Join(sourceDirectory, sourceName);
        List<byte> bytes = [];
        if (FileSystem.ReadFile(source, bytes).IsError)
        {
            return false;
        }

        string destination = IoPath.Join(destinationDirectory, destinationName);
        string? parent = IoPath.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent))
        {
            _ = FileSystem.CreateDirectory(parent);
        }

        if (FileSystem.WriteFile(destination, bytes.ToArray()).IsError)
        {
            return false;
        }

        // The bytes alone make a file nothing can run: a player or a Gradle wrapper copied into a
        // dist or a build folder would not start. What was executable stays so.
        //
        // The Beef imported access() and chmod() for this; the framework answers both, and on
        // Windows there is no execute bit to carry.
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                System.IO.UnixFileMode mode = System.IO.File.GetUnixFileMode(source);
                if ((mode & System.IO.UnixFileMode.UserExecute) != 0)
                {
                    System.IO.File.SetUnixFileMode(destination,
                        System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite
                        | System.IO.UnixFileMode.UserExecute | System.IO.UnixFileMode.GroupRead
                        | System.IO.UnixFileMode.GroupExecute | System.IO.UnixFileMode.OtherRead
                        | System.IO.UnixFileMode.OtherExecute);
                }
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException
                or PlatformNotSupportedException)
            {
                // The copy stands; only its mode could not be carried.
            }
        }

        return true;
    }

    /// A directory tree copied, files overwritten.
    public static bool CopyTree(string source, string destination)
    {
        if (!FileSystem.CreateDirectory(destination))
        {
            return false;
        }

        bool ok = true;
        List<(string Name, bool IsDirectory)> entries = [];
        _ = FileSystem.ListDirectory(source, (name, isDirectory) =>
            entries.Add((name.ToString(), isDirectory)));
        foreach ((string Name, bool IsDirectory) entry in entries)
        {
            ok = entry.IsDirectory
                ? CopyTree(IoPath.Join(source, entry.Name), IoPath.Join(destination, entry.Name)) && ok
                : CopyFile(source, entry.Name, destination, entry.Name) && ok;
        }

        return ok;
    }
}
