using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Runtime;
using IoPath = System.IO.Path;

namespace Diligent.Engine.Project;

/// An enabled plugin's content, linked into a project: its Content/ at Plugins/&lt;id&gt; in the
/// source database's mount, and its Sources/ (when it has any) at the same path in the sources
/// mount. Read-only for an official plugin in an editor distribution, whose copy is the install's;
/// editable in a source checkout, where an edit writes into the package, and always for a
/// project's own package.
public sealed class PluginContentLink
{
    public string Id = string.Empty;

    /// Plugins/&lt;id&gt;, in both mounts.
    public string Path = string.Empty;

    /// The package's Content/, on disk.
    public string Content = string.Empty;

    /// The package's Sources/, on disk; empty when it has none.
    public string Sources = string.Empty;

    public bool ReadOnly;

    /// The plugin's, from its manifest (empty when that does not read).
    public string Version = string.Empty;

    /// The engine's, not a project package: its content cooks per engine version too.
    public bool Official;
}

public static class PluginContentLinks
{
    /// The content links of the plugins `settings` enables, for the project at `projectDir`,
    /// appended to `outLinks`: a project package's from its folder, an official plugin's from its
    /// package in this binary's checkout, else from the copy the editor distribution at `dataRoot`
    /// keeps. A plugin with no Content/ has none. Each carries its plugin's version, read from the
    /// package's manifest.
    public static void Find(string projectDir, ProjectSettings settings, string dataRoot,
        List<PluginContentLink> outLinks)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outLinks);

        List<LinkedPluginFolder> listed = [];
        PluginPackages.OwnPackageFolders(listed);
        bool distribution = PluginPackages.IsDistribution(dataRoot);
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            bool official = entry.Path.Length == 0;
            string package = official
                ? PluginPackages.FindPluginPackageFolder(dataRoot, entry.Id, listed)
                : IoPath.Join(projectDir, entry.Path);
            if (package.Length == 0)
            {
                continue;
            }

            string content = IoPath.Join(package, ProjectLayout.ContentDir);
            if (!FileSystem.DirectoryExists(content))
            {
                continue;
            }

            string sources = IoPath.Join(package, ProjectLayout.SourcesDir);
            PluginManifest manifest = new PluginManifest();
            string version = PluginManifest.Load(package, manifest).IsOk
                ? manifest.Version
                : string.Empty;
            outLinks.Add(new PluginContentLink
            {
                Id = entry.Id,
                Path = $"{ProjectLayout.PluginContentGroup}/{entry.Id}",
                Content = content,
                Sources = FileSystem.DirectoryExists(sources) ? sources : string.Empty,
                ReadOnly = official && distribution,
                Version = version,
                Official = official,
            });
        }
    }
}
