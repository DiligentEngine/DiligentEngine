using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using IoPath = System.IO.Path;

namespace Diligent.Runtime;

/// A plugin this binary links and the package folder its files are in: the checkout's
/// Code/Plugins/&lt;Name&gt; for an engine plugin.
public sealed class LinkedPluginFolder
{
    public LinkedPluginFolder(string id, string packageDir)
    {
        Id = id;
        PackageDir = packageDir;
    }

    public string Id { get; }

    public string PackageDir { get; }
}

/// Where the packages of the plugins a binary links are on disk. Plugins are compiled into each
/// binary, so a binary built in an engine checkout finds them in that checkout's Code/Plugins; a
/// binary outside one (a distribution, the web) has none.
public static class PluginPackages
{
    /// The engine checkout's plugin packages a binary in its build directory was built from:
    /// &lt;checkout&gt;/Code/Plugins.
    ///
    /// THE WALK IS NOT THE BEEF'S, because the artifacts layout is
    /// `Bin/bin/&lt;Project&gt;/&lt;config&gt;` where the Beef's was
    /// `Code/build/&lt;Config&gt;_&lt;Platform&gt;/&lt;Project&gt;`: Bin is a sibling of Code rather
    /// than a folder inside it, so the checkout is four folders above the binary and the packages
    /// are its Code/Plugins. Empty when there is none.
    public static string PackagesRootOf(string binaryDir)
    {
        if (string.IsNullOrEmpty(binaryDir))
        {
            return string.Empty;
        }

        string? current = binaryDir.TrimEnd('/', '\\');
        for (int i = 0; (i < 4) && !string.IsNullOrEmpty(current); i++)
        {
            current = IoPath.GetDirectoryName(current);
        }

        if (string.IsNullOrEmpty(current))
        {
            return string.Empty;
        }

        string root = IoPath.Join(current, "Code", "Plugins");
        return FileSystem.DirectoryExists(root) ? root : string.Empty;
    }

    /// The package folder under `packagesRoot` whose Plugin.xml is plugin `id`'s.
    public static bool FindPackage(string packagesRoot, string id, out string outDir)
    {
        outDir = string.Empty;
        if (string.IsNullOrEmpty(packagesRoot))
        {
            return false;
        }

        List<string> names = [];
        _ = FileSystem.ListDirectory(packagesRoot, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                names.Add(name.ToString());
            }
        });

        foreach (string name in names)
        {
            string dir = IoPath.Join(packagesRoot, name);
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(dir, manifest).IsOk && (manifest.Id == id))
            {
                outDir = dir;
                return true;
            }
        }

        return false;
    }

    /// The plugins the running binary links (PluginRegistry) whose package folder it can find,
    /// each once, sorted by id, appended to `outFolders`; none outside a checkout.
    public static void OwnPackageFolders(List<LinkedPluginFolder> outFolders)
    {
        ArgumentNullException.ThrowIfNull(outFolders);

        string root = PackagesRootOf(FileSystem.ExecutableDirectory);
        if (root.Length == 0)
        {
            return;
        }

        List<string> ids = [];
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            if (!ids.Contains(part.PluginId))
            {
                ids.Add(part.PluginId);
            }
        }

        ids.Sort(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            if (FindPackage(root, id, out string dir))
            {
                outFolders.Add(new LinkedPluginFolder(id, dir));
            }
        }
    }
}
