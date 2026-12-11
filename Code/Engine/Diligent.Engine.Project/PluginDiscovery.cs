using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core.IO;
using Diligent.Runtime;

using static Diligent.Core.IO.FileSystem;

namespace Diligent.Engine.Project;

/// A plugin a project could enable and does not: a package in its Plugins folder that no entry
/// names, or a plugin the binary links that no entry enables. `Problem` says why one is not offered
/// (its manifest does not read or does not suit this engine, or its id is taken), empty when it is.
public sealed class AvailablePlugin
{
    public string Id = string.Empty;

    /// The package's folder from the project ("Plugins/&lt;Name&gt;"); empty for a linked plugin.
    public string Path = string.Empty;

    public string Name = string.Empty;

    public string Version = string.Empty;

    public string Problem = string.Empty;

    /// The part kinds its manifest lists.
    public List<string> Parts { get; } = [];

    /// The platforms it supports.
    public List<string> Platforms { get; } = [];

    public void Describe(PluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        Id = manifest.Id;
        Name = manifest.Name;
        Version = manifest.Version;
        foreach (PluginManifestPart part in manifest.Parts)
        {
            Parts.Add(part.Kind);
        }

        foreach (PluginPlatform platform in manifest.Platforms)
        {
            Platforms.Add(platform.Platform);
        }
    }
}

/// What a project could enable, read off its Plugins folder and the plugins this binary links. It
/// enables nothing: enabling is an entry the project adds (plugin_enable, Project Settings).
public static class PluginDiscovery
{
    /// The project's packages no entry names (by folder name), then the plugins in `linked` no
    /// entry enables (by id), appended.
    public static void Discover(string projectDir, ProjectSettings settings,
        ReadOnlySpan<PluginPart> linked, List<AvailablePlugin> outFound)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outFound);

        // The linked plugins' manifests, once a plugin.
        List<PluginManifest> linkedManifests = [];
        foreach (PluginPart part in linked)
        {
            bool seen = false;
            foreach (PluginManifest known in linkedManifests)
            {
                seen |= string.Equals(known.Id, part.PluginId, StringComparison.Ordinal);
            }

            if (seen)
            {
                continue;
            }

            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Read(part.ManifestXml, manifest).IsOk)
            {
                linkedManifests.Add(manifest);
            }
        }

        linkedManifests.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        // The packages: each folder of Plugins/ holding a Plugin.xml, by name.
        List<string> folders = [];
        _ = ListDirectory(Path.Join(projectDir, ProjectLayout.PluginsDir),
            (name, isDirectory) =>
            {
                if (isDirectory)
                {
                    folders.Add(name.ToString());
                }
            });
        folders.Sort(string.CompareOrdinal);
        foreach (string folder in folders)
        {
            string path = $"{ProjectLayout.PluginsDir}/{folder}";
            bool named = false;
            foreach (EnabledPlugin entry in settings.Plugins)
            {
                named |= string.Equals(entry.Path, path, StringComparison.Ordinal);
            }

            string packageDir = Path.Join(projectDir, path);

            // An entry's package, or a folder that is no package.
            if (named || !FileExists(Path.Join(packageDir, PluginManifest.FileName)))
            {
                continue;
            }

            AvailablePlugin plugin = new AvailablePlugin { Path = path };
            outFound.Add(plugin);
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(packageDir, manifest).IsError)
            {
                plugin.Problem = $"'{path}': its Plugin.xml does not read";
                continue;
            }

            plugin.Describe(manifest);
            StringBuilder whyNot = new StringBuilder();
            if (!manifest.Check(EngineVersion.Version, whyNot))
            {
                plugin.Problem = whyNot.ToString();
                continue;
            }

            EnabledPlugin? enabled = settings.FindPlugin(manifest.Id);
            if (enabled != null)
            {
                plugin.Problem = (enabled.Path.Length == 0)
                    ? $"plugin '{manifest.Id}' is already enabled, as the engine's"
                    : $"plugin '{manifest.Id}' is already enabled from '{enabled.Path}'";
                continue;
            }

            foreach (PluginManifest other in linkedManifests)
            {
                if (string.Equals(other.Id, manifest.Id, StringComparison.Ordinal))
                {
                    plugin.Problem = $"plugin '{manifest.Id}' is linked into this build";
                }
            }

            foreach (AvailablePlugin earlier in outFound)
            {
                if ((plugin.Problem.Length == 0) && !ReferenceEquals(earlier, plugin)
                    && string.Equals(earlier.Id, manifest.Id, StringComparison.Ordinal))
                {
                    plugin.Problem = $"plugin '{manifest.Id}' is also in '{earlier.Path}'";
                }
            }
        }

        // The plugins this binary links that no entry enables.
        foreach (PluginManifest manifest in linkedManifests)
        {
            if (settings.FindPlugin(manifest.Id) != null)
            {
                continue;
            }

            AvailablePlugin plugin = new AvailablePlugin();
            plugin.Describe(manifest);
            outFound.Add(plugin);
        }
    }
}
