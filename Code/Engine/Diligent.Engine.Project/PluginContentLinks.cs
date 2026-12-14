using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Runtime;
using Diligent.VFS;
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

/// Of two records with one guid, the one that keeps it (ContentScanOptions.KeepsIdentity, by their
/// paths): the project's own over a plugin's (Plugins/&lt;id&gt;), and of two plugins' the one the
/// settings list first; two of one rank, the first read keeps it, as with no rule. The editor and
/// a player run from a project folder both scan by it.
public sealed class ContentIdentityOrder
{
    /// The enabled plugins' ids, in the manifest's order.
    private readonly List<string> m_order = [];

    public ContentIdentityOrder(ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            m_order.Add(entry.Id);
        }
    }

    /// Whether the record at `heldPath` keeps its guid when the one at `claimingPath` claims it.
    public bool Keeps(string heldPath, string claimingPath) =>
        Rank(heldPath) <= Rank(claimingPath);

    /// The project's own first (0), then the plugins in the settings' order, then any other
    /// plugin's.
    private int Rank(string path)
    {
        if (!SourcePath.AfterFolder(path, ProjectLayout.PluginContentGroup,
            out ReadOnlySpan<char> rest))
        {
            return 0;
        }

        for (int i = 0; i < m_order.Count; i++)
        {
            if (SourcePath.AfterFolder(rest, m_order[i], out _))
            {
                return i + 1;
            }
        }

        return m_order.Count + 1;
    }
}
