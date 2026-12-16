using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The engine checkout an export builds a game's player from: where it is, and the engine's own
/// plugin parts a project enables in it.
public static class EngineCheckout
{
    /// The engine checkout an editor's data root is in (&lt;checkout&gt;/Data, beside &lt;checkout&gt;/Code
    /// with the players' startup projects in it). False for a data root that is in no checkout.
    public static bool Find(string dataRoot, out string checkout)
    {
        checkout = string.Empty;
        if (string.IsNullOrEmpty(dataRoot))
        {
            return false;
        }

        // Absolute whatever the editor was started with (`--data-root Data`): a generated player
        // names the engine's projects by this path, from a folder of its own.
        string trimmed = IoPath.GetFullPath(dataRoot).TrimEnd('/', '\\');
        if (trimmed.Length == 0)
        {
            return false;
        }

        string? parent = IoPath.GetDirectoryName(trimmed);
        if (string.IsNullOrEmpty(parent))
        {
            return false;
        }

        string code = IoPath.Join(parent, "Code");
        if (!FileSystem.FileExists(IoPath.Join(code, "DiligentEngine.slnx"))
            || !FileSystem.FileExists(IoPath.Join(code, PlayerProject.DesktopStartupProject))
            || !FileSystem.FileExists(IoPath.Join(code, PlayerProject.WebStartupProject)))
        {
            return false;
        }

        checkout = parent;
        return true;
    }

    /// The Engine parts' projects of the engine's own plugins (the checkout's Code/Plugins) that
    /// `settings` enables on `platform` (this host's when null), by absolute path, sorted,
    /// appended: what a generated player links beside its startup. A project's own package
    /// is not one of them.
    public static void PluginParts(string checkout, ProjectSettings settings,
        List<string> outParts, string? platform = null)
    {
        string target = platform ?? PluginHost.HostPlatform;
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outParts);
        string plugins = IoPath.Join(checkout, "Code", "Plugins");
        if (!FileSystem.DirectoryExists(plugins))
        {
            return;
        }

        List<string> folders = [];
        _ = FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            string folder = name.ToString();
            if (isDirectory && (folder != ".") && (folder != ".."))
            {
                folders.Add(folder);
            }
        });

        List<string> found = [];
        foreach (string folder in folders)
        {
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(IoPath.Join(plugins, folder), manifest).IsError)
            {
                continue;
            }

            EnabledPlugin? entry = settings.FindPlugin(manifest.Id);
            if ((entry == null) || (entry.Path.Length > 0)
                || !manifest.HasPart(PluginPartKind.Engine))
            {
                continue;
            }

            if ((entry.Platforms.Count > 0) && !entry.Platforms.Contains(target))
            {
                continue;
            }

            if (manifest.FindPlatform(target) == null)
            {
                continue;
            }

            found.Add(IoPath.Join(plugins, folder, $"{folder}.Engine", $"{folder}.Engine.csproj"));
        }

        found.Sort(StringComparer.Ordinal);
        outParts.AddRange(found);
    }
}
