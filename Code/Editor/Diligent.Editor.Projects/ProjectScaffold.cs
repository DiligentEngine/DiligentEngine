using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;
using Diligent.VFS;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// A project's directories and manifest, made on disk without opening it: what a new project
/// starts as, for a host with no content databases to mount (the project manager) as much as for
/// the editor, whose EditorProject.Create is this.
public static class ProjectScaffold
{
    /// The fixed subdirectories every project has, the generated ones included.
    private static readonly string[] Directories =
    [
        ProjectLayout.ContentDir,
        ProjectLayout.SourcesDir,
        ProjectLayout.CookedDir,
        ProjectLayout.EditorDir,
        ProjectLayout.CacheDir,
    ];

    /// The script languages a new project enables unless it is given others. EMPTY: the Beef's one
    /// entry was AngelScript.
    public static ReadOnlyCollection<string> NewProjectLanguages { get; } =
        new ReadOnlyCollection<string>([]);

    /// The plugins every new project enables beside its languages: physics and its Jolt backend,
    /// and audio and its miniaudio backend, so a new game has rigid bodies, colliders and sound as
    /// it had when they were the engine's.
    public static ReadOnlyCollection<string> NewProjectPlugins { get; } =
        new ReadOnlyCollection<string>(
            ["physics_jolt", "physics", "audio_miniaudio", "audio"]);

    /// Scaffolds a new project at `directory`, created when absent, its PARENT existing: the
    /// manifest, enabling `plugins` (default NewProjectPlugins: physics, audio and their backends)
    /// and the script `languages` (their plugin ids; default NewProjectLanguages), and the fixed
    /// subdirectories. AlreadyExists when a manifest is there.
    public static Result Create(string directory, string name) =>
        Create(directory, name, NewProjectLanguages);

    public static Result Create(string directory, string name, IReadOnlyList<string> languages) =>
        Create(directory, name, languages, NewProjectPlugins);

    public static Result Create(string directory, string name, IReadOnlyList<string> languages,
        IReadOnlyList<string> plugins)
    {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(plugins);
        if (!FileSystem.DirectoryExists(directory) && !FileSystem.CreateDirectory(directory))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        NativeFileSystem root = new NativeFileSystem(directory);
        if (root.Exists(ProjectLayout.ManifestFile))
        {
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        if (!EnsureDirectories(directory))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        ProjectSettings settings = new ProjectSettings
        {
            Name = name,
        };
        foreach (string plugin in plugins)
        {
            settings.Plugins.Add(new EnabledPlugin { Id = plugin });
        }

        foreach (string language in languages)
        {
            settings.Plugins.Add(new EnabledPlugin { Id = language });
        }

        return ProjectManifest.Save(root, settings);
    }

    /// The picture the launcher shows a project by: its scene view, captured by the editor (when
    /// the default scene opens without one, when it is saved, on Set as Project Thumbnail) or an
    /// image the user chose, in the project's per machine editor folder (not under version
    /// control).
    public static string ThumbnailPath(string projectDirectory) =>
        IoPath.Join(projectDirectory, ProjectLayout.EditorDir, "launcher-thumbnail.png");

    /// Makes the fixed subdirectories of the project at `directory` that are missing; false when one
    /// cannot be made. The generated ones (Cooked, Editor and .cache) are ignored by version
    /// control, so a fresh checkout lacks them.
    public static bool EnsureDirectories(string directory)
    {
        foreach (string name in Directories)
        {
            string path = IoPath.Join(directory, name);
            if (!FileSystem.DirectoryExists(path) && !FileSystem.CreateDirectory(path))
            {
                return false;
            }
        }

        return true;
    }
}
