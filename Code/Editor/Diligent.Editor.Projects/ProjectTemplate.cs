using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.VFS;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Project;

/// The game template an editor carries (Data/Templates/Game, the one `dotnet new diligent-game`
/// installs) applied to a new project's folder, as dotnet new would apply it: every file copied
/// with the template's name (MyGame, and mygame for the package id) put to the game's, and the
/// engine package version put to the editor's; the manifest then named and stamped for that
/// editor, and the project's fixed folders made.
public static class ProjectTemplate
{
    /// Under an editor's data root: the game template.
    public const string GameTemplate = "Templates/Game";

    /// The name the template's files and code carry, which the game's replaces.
    public const string SourceName = "MyGame";

    /// The engine package version the template carries, which the editor's replaces.
    public const string VersionToken = "0.1.0-template";

    /// What dotnet new reads; not part of a project.
    private static readonly string[] Skipped = [".template.config", "bin", "obj"];

    /// The game template in the editor whose root is `editorRoot` (a packed editor's or a
    /// checkout's: its data root is Data beneath it).
    public static string GameTemplateIn(string editorRoot)
    {
        ArgumentNullException.ThrowIfNull(editorRoot);
        return CorePath.Join(CorePath.Join(editorRoot, "Data"), GameTemplate);
    }

    /// The game's name as code takes it: `name`'s letters and digits, each word started in
    /// capitals ("snow line" is SnowLine), an underscore before a leading digit; "Game" when none
    /// is left.
    public static string IdentifierOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        StringBuilder identifier = new StringBuilder();
        bool wordStart = true;
        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                wordStart = true;
                continue;
            }

            _ = identifier.Append(wordStart ? char.ToUpperInvariant(c) : c);
            wordStart = false;
        }

        if (identifier.Length == 0)
        {
            return "Game";
        }

        return char.IsAsciiDigit(identifier[0]) ? "_" + identifier : identifier.ToString();
    }

    /// The template at `template` applied to `directory` (made when absent, its parent existing)
    /// for the game `name`, made for the editor of engine `engineVersion` whose packages are
    /// `packageVersion`. AlreadyExists, with nothing written, when a file the template would write
    /// is there already; NotFound when there is no template.
    public static Result Apply(string template, string directory, string name,
        string engineVersion, string packageVersion)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(engineVersion);
        ArgumentNullException.ThrowIfNull(packageVersion);
        if (!FileSystem.FileExists(CorePath.Join(template, ProjectLayout.ManifestFile)))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        string identifier = IdentifierOf(name);
        List<string> files = [];
        Collect(template, string.Empty, files);
        foreach (string relative in files)
        {
            if (FileSystem.FileExists(CorePath.Join(directory, Renamed(relative, identifier))))
            {
                return Result.Fail(ErrorCode.AlreadyExists);
            }
        }

        foreach (string relative in files)
        {
            List<byte> bytes = [];
            Result read = FileSystem.ReadFile(CorePath.Join(template, relative), bytes);
            if (read.IsError)
            {
                return read;
            }

            string text = Encoding.UTF8.GetString([.. bytes])
                .Replace(SourceName, identifier, StringComparison.Ordinal)
                .Replace(SourceName.ToLowerInvariant(), identifier.ToLowerInvariant(),
                    StringComparison.Ordinal)
                .Replace(VersionToken, packageVersion, StringComparison.Ordinal);
            string target = CorePath.Join(directory, Renamed(relative, identifier));
            if (!FileSystem.CreateDirectory(new string(CorePath.Parent(target))))
            {
                return Result.Fail(ErrorCode.Unknown);
            }

            Result written = FileSystem.WriteFile(target, Encoding.UTF8.GetBytes(text));
            if (written.IsError)
            {
                return written;
            }
        }

        // Its own name, not the code's, and the editor's version.
        ProjectSettings settings = new ProjectSettings();
        NativeFileSystem folder = new NativeFileSystem(directory);
        Result loaded = ProjectManifest.Load(folder, settings);
        if (loaded.IsError)
        {
            return loaded;
        }

        settings.Name = name;
        Result saved = ProjectManifest.Save(folder, settings, engineVersion,
            ProjectLayout.ManifestFile);
        if (saved.IsError)
        {
            return saved;
        }

        return ProjectScaffold.EnsureDirectories(directory)
            ? Result.Ok
            : Result.Fail(ErrorCode.Unknown);
    }

    /// `relative` with the template's name in it put to the game's.
    private static string Renamed(string relative, string identifier) =>
        relative.Replace(SourceName, identifier, StringComparison.Ordinal);

    /// Every file under `root`/`relative`, relative to `root`, but what dotnet new reads.
    private static void Collect(string root, string relative, List<string> files)
    {
        List<(string Name, bool IsDirectory)> entries = [];
        string folder = (relative.Length == 0) ? root : CorePath.Join(root, relative);
        _ = FileSystem.ListDirectory(folder,
            (entryName, isDirectory) => entries.Add((new string(entryName), isDirectory)));
        foreach ((string entryName, bool isDirectory) in entries)
        {
            if (Array.IndexOf(Skipped, entryName) >= 0)
            {
                continue;
            }

            string child = (relative.Length == 0) ? entryName : CorePath.Join(relative, entryName);
            if (isDirectory)
            {
                Collect(root, child, files);
            }
            else
            {
                files.Add(child);
            }
        }
    }
}
