using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.VFS;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The template operations an Android export still has: the manifest file, where the templates root
/// is, the plugins a player links, and copying a template's files. Every other platform's player is
/// published for its export.
public static class ExportTemplates
{
    public const string ManifestFile = "template.xml";

    public const string RootEnvironmentVariable = "DILIGENT_TEMPLATES_DIR";

    /// Where a bundle carries its plugins' files: plugins/&lt;id&gt;/, each its Plugin.xml and its
    /// deploy files for the template's platform.
    public const string PluginsDirectory = "plugins";

    /// Reads a template's manifest; an empty config reads as Release.
    public static Result LoadManifest(IFileSystem root, ExportTemplate template,
        string fileName = ManifestFile)
    {
        ArgumentNullException.ThrowIfNull(template);
        Result loaded = XmlDocumentFile.Load(root, template, fileName);
        if (loaded.IsError)
        {
            return loaded;
        }

        if (template.Config.Length == 0)
        {
            template.Config = "Release";
        }

        return Result.Ok;
    }

    public static Result SaveManifest(IWritableFileSystem writable, ExportTemplate template,
        string fileName = ManifestFile) =>
        XmlDocumentFile.Save(writable, template, fileName);

    public static string DefaultRoot() =>
        IoPath.Join(SystemPaths.GetUserDataDirectory(), "templates");

    /// An explicit override, else $DILIGENT_TEMPLATES_DIR, else &lt;user-data&gt;/templates.
    public static string ResolveRoot(string overrideRoot)
    {
        if (!string.IsNullOrEmpty(overrideRoot))
        {
            return overrideRoot;
        }

        string? fromEnvironment = Environment.GetEnvironmentVariable(RootEnvironmentVariable);
        return string.IsNullOrEmpty(fromEnvironment) ? DefaultRoot() : fromEnvironment;
    }

    /// Empty and the host's own version both match; only a foreign stamp does not.
    public static bool EngineMatches(ExportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return (template.EngineVersion.Length == 0)
            || (template.EngineVersion == Diligent.Engine.Project.EngineVersion.Version);
    }

    /// The plugins in a player's --plugins output, one `id|version` line each, appended. A line
    /// without the bar is not one (an older player, asked as ReadPlayerPlugins asks, prints its
    /// version instead).
    public static void ParsePlugins(string lines, List<TemplatePlugin> outPlugins)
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

            outPlugins.Add(new TemplatePlugin
            {
                Id = line[..bar],
                Version = line[(bar + 1)..],
            });
        }
    }

    /// The plugins the player at `playerPath` links, appended: it is run for its --plugins, with
    /// --version after it, so a player from before the flag prints its version and lists nothing
    /// rather than starting a game. None for a player that does not run here.
    public static void ReadPlayerPlugins(string playerPath, List<TemplatePlugin> outPlugins)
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

        // The bytes alone make a file nothing can run: a player copied into a template, and from
        // there into a dist, would not start. What was executable stays so.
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
