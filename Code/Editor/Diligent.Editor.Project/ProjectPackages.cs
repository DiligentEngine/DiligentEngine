using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// A package of the project's (an entry with a path: its game's code, a project-local plugin) and the
/// parts its manifest lists, each with its project.
public sealed class ProjectPackage
{
    public string Id = string.Empty;

    /// The package's folder, absolute: Plugins/&lt;Name&gt; under the project.
    public string Directory = string.Empty;

    /// The folder's name, the prefix of each part's project ("NativeSample.Engine").
    public string Name = string.Empty;

    public List<PluginPartKind> Parts { get; } = [];
}

/// The project's own plugin packages, found from its settings: each enabled entry with a path,
/// and the parts its Plugin.xml lists, each an ordinary project at
/// Plugins/&lt;Name&gt;/&lt;Name&gt;.&lt;Kind&gt;/&lt;Name&gt;.&lt;Kind&gt;.csproj.
public static class ProjectPackages
{
    /// The project's packages: each entry with a path, its manifest read from the folder. A folder
    /// without a manifest of the entry's id, or a part the manifest lists without its project, is a
    /// problem in `outProblems`, and the package is left out.
    public static void Packages(string projectDirectory, ProjectSettings settings,
        List<ProjectPackage> outPackages, List<string> outProblems)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outPackages);
        ArgumentNullException.ThrowIfNull(outProblems);
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            if (entry.Path.Length == 0)
            {
                continue;
            }

            // Absolute whatever the project was opened by: a part's project is named by this path.
            string directory = IoPath.GetFullPath(IoPath.Join(projectDirectory, entry.Path));
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(directory, manifest).IsError || (manifest.Id != entry.Id))
            {
                outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                    "plugin '{0}': '{1}' holds no Plugin.xml of that id", entry.Id, entry.Path));
                continue;
            }

            ProjectPackage package = new ProjectPackage
            {
                Id = entry.Id,
                Directory = directory,
                Name = IoPath.GetFileName(directory),
            };
            bool complete = true;
            foreach (PluginManifestPart part in manifest.Parts)
            {
                if (!PluginPartKinds.Parse(part.Kind).TryGetValue(out PluginPartKind kind))
                {
                    outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                        "plugin '{0}': its manifest lists a part of no kind '{1}'", entry.Id,
                        part.Kind));
                    complete = false;
                    continue;
                }

                string partProject = IoPath.Join(directory, $"{package.Name}.{part.Kind}",
                    $"{package.Name}.{part.Kind}.csproj");
                if (!FileSystem.FileExists(partProject))
                {
                    outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                        "plugin '{0}': its {1} part has no project ({2}.{1}/{2}.{1}.csproj)",
                        entry.Id, part.Kind, package.Name));
                    complete = false;
                    continue;
                }

                package.Parts.Add(kind);
            }

            if (complete)
            {
                outPackages.Add(package);
            }
        }
    }

    /// The projects of the parts a host of `role` loads, across `packages`: what a host builds and
    /// loads with the game's code. The game references only the parts it uses (an Engine part's
    /// types), so a player built from it carries no Pipeline, Tooling or Editor part; each host
    /// finds the rest here.
    public static void PartProjects(IReadOnlyList<ProjectPackage> packages, HostRole role,
        List<string> outProjects)
    {
        ArgumentNullException.ThrowIfNull(packages);
        ArgumentNullException.ThrowIfNull(outProjects);
        foreach (ProjectPackage package in packages)
        {
            foreach (PluginPartKind kind in package.Parts)
            {
                if (role.Loads(kind))
                {
                    outProjects.Add(IoPath.Join(package.Directory, $"{package.Name}.{kind}",
                        $"{package.Name}.{kind}.csproj"));
                }
            }
        }
    }
}
