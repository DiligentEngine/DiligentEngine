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

/// A plugin's data folder: the files it reads at the paths they would have under the data root.
public sealed class PluginDataFolder
{
    public PluginDataFolder(string id, string folder)
    {
        Id = id;
        Folder = folder;
    }

    public string Id { get; }

    public string Folder { get; }
}

/// Where the packages of the plugins a binary links are on disk. Plugins are compiled into each
/// binary, so a binary built in an engine checkout finds them in that checkout's Code/Plugins; a
/// binary outside one (a distribution, the web) has none.
public static class PluginPackages
{
    /// Where an editor distribution keeps the official plugins' files, under its data root: each
    /// plugin's under `Plugins/&lt;id&gt;/` (its data files in `Plugins/&lt;id&gt;/Data`), since no
    /// package folder is there.
    public const string DistributionPluginsFolder = "Plugins";

    /// The marker an editor distribution writes beside its data root's .dataroot: in one, the
    /// official plugins' files are copies under Plugins/&lt;id&gt;/ and their content is read-only.
    public const string DistributionMarker = ".distribution";

    /// Whether the data root `dataRoot` is an editor distribution's (it holds the marker).
    public static bool IsDistribution(string dataRoot) =>
        !string.IsNullOrEmpty(dataRoot)
        && FileSystem.FileExists(IoPath.Join(dataRoot, DistributionMarker));

    /// The engine checkout's plugin packages a binary in its build directory was built from:
    /// &lt;checkout&gt;/Code/Plugins.
    ///
    /// THE WALK IS NOT THE BEEF'S, because the artifacts layout is
    /// `Bin/bin/&lt;Project&gt;/&lt;config&gt;` where the Beef's was
    /// `Code/build/&lt;Config&gt;_&lt;Platform&gt;/&lt;Project&gt;`: Bin is a sibling of Code
    /// rather than a folder inside it, so the checkout is four folders above the binary and the
    /// packages are its Code/Plugins. Empty when there is none.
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

    /// The folder holding plugin `id`'s files (Data/, Content/, Sources/): its package as `listed`
    /// names it (a source checkout's), else the copy an editor distribution keeps under `dataRoot`
    /// (`Plugins/&lt;id&gt;`); empty when neither is there.
    public static string FindPluginPackageFolder(string dataRoot, string id,
        IReadOnlyList<LinkedPluginFolder> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);

        foreach (LinkedPluginFolder plugin in listed)
        {
            if ((plugin.Id == id) && FileSystem.DirectoryExists(plugin.PackageDir))
            {
                return plugin.PackageDir;
            }
        }

        if (string.IsNullOrEmpty(dataRoot))
        {
            return string.Empty;
        }

        string copied = IoPath.Join(dataRoot, DistributionPluginsFolder, id);
        return FileSystem.DirectoryExists(copied) ? copied : string.Empty;
    }

    /// Where plugin `id`'s data files are: the Data/ of the folder FindPluginPackageFolder finds;
    /// empty when it has none.
    public static string FindPluginDataFolder(string dataRoot, string id,
        IReadOnlyList<LinkedPluginFolder> listed)
    {
        string package = FindPluginPackageFolder(dataRoot, id, listed);
        if (package.Length == 0)
        {
            return string.Empty;
        }

        string folder = IoPath.Join(package, "Data");
        return FileSystem.DirectoryExists(folder) ? folder : string.Empty;
    }

    /// Every plugin data folder the running binary has, appended to `outFolders`: each of its
    /// packages' Data/ (a source checkout's), and each copy an editor distribution keeps under
    /// `dataRoot`.
    public static void FindOwnPluginDataFolders(string dataRoot, List<PluginDataFolder> outFolders)
    {
        ArgumentNullException.ThrowIfNull(outFolders);

        List<LinkedPluginFolder> listed = [];
        OwnPackageFolders(listed);
        foreach (LinkedPluginFolder plugin in listed)
        {
            string folder = IoPath.Join(plugin.PackageDir, "Data");
            if (FileSystem.DirectoryExists(folder))
            {
                outFolders.Add(new PluginDataFolder(plugin.Id, folder));
            }
        }

        if (string.IsNullOrEmpty(dataRoot))
        {
            return;
        }

        string copies = IoPath.Join(dataRoot, DistributionPluginsFolder);
        List<string> ids = [];
        _ = FileSystem.ListDirectory(copies, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                ids.Add(name.ToString());
            }
        });
        ids.Sort(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            bool known = false;
            foreach (PluginDataFolder plugin in outFolders)
            {
                known |= plugin.Id == id;
            }

            string folder = IoPath.Join(copies, id, "Data");
            if (known || !FileSystem.DirectoryExists(folder))
            {
                continue;
            }

            outFolders.Add(new PluginDataFolder(id, folder));
        }
    }

    /// The official plugins' data folders in the source checkout at `checkout`
    /// (Code/Plugins/&lt;Name&gt;/Data), each under its manifest's id, appended to `outFolders`,
    /// sorted by package folder. For what reads a checkout's files by path rather than through a
    /// host's data mount: the suites, a sample.
    public static void FindSourcePluginDataFolders(string checkout,
        List<PluginDataFolder> outFolders)
    {
        ArgumentNullException.ThrowIfNull(outFolders);

        string plugins = IoPath.Join(checkout, "Code", "Plugins");
        List<string> names = [];
        _ = FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                names.Add(name.ToString());
            }
        });
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            string package = IoPath.Join(plugins, name);
            string folder = IoPath.Join(package, "Data");
            PluginManifest manifest = new PluginManifest();
            if (!FileSystem.DirectoryExists(folder)
                || PluginManifest.Load(package, manifest).IsError)
            {
                continue;
            }

            outFolders.Add(new PluginDataFolder(manifest.Id, folder));
        }
    }

    /// The file a data-relative path names in the source checkout at `checkout`, as a host's data
    /// mount would read it: `&lt;checkout&gt;/Data/&lt;relative&gt;`, else the official plugin
    /// package that holds it (Code/Plugins/&lt;Name&gt;/Data/&lt;relative&gt;); empty when neither
    /// does. For the suites, which read a checkout's files by path.
    public static string FindSourceDataFile(string checkout, string relative)
    {
        string engine = IoPath.Join(checkout, "Data", relative);
        if (FileSystem.FileExists(engine))
        {
            return engine;
        }

        List<PluginDataFolder> folders = [];
        FindSourcePluginDataFolders(checkout, folders);
        foreach (PluginDataFolder plugin in folders)
        {
            string file = IoPath.Join(plugin.Folder, relative);
            if (FileSystem.FileExists(file))
            {
                return file;
            }
        }

        return string.Empty;
    }
}
