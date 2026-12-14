using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Runtime;
using Diligent.VFS;
using IoPath = System.IO.Path;

namespace Diligent.Engine.DefaultApp;

/// A plugin package's data files: its `Data/` folder laid over the data mount under the plugin's
/// id, so a file it holds is read at the path it would have under the data root.
public static class PluginData
{
    /// Lays the `Data/` folder of the plugin package `packageDir` over `data` under `id`. True when
    /// laid, or when the package has no Data/ or is laid already; false, logged naming both, when a
    /// file in it is already in the mount.
    public static bool Lay(LayeredFileSystem data, string id, string packageDir)
    {
        System.ArgumentNullException.ThrowIfNull(data);

        string folder = IoPath.Join(packageDir, "Data");
        if (!FileSystem.DirectoryExists(folder) || data.HasLayer(id))
        {
            return true;
        }

        if (data.AddLayer(id, new NativeFileSystem(folder), out string refusal).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"plugin '{id}': its Data/ is not laid over the data root: {refusal}");
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"plugin '{id}': Data/ laid over the data root from {folder}");
        return true;
    }

    /// Lays the Data/ of every plugin the running binary links whose package its checkout holds
    /// (PluginPackages.OwnPackageFolders; outside a checkout, none).
    public static void LayLinked(LayeredFileSystem data)
    {
        List<LinkedPluginFolder> folders = [];
        PluginPackages.OwnPackageFolders(folders);
        foreach (LinkedPluginFolder plugin in folders)
        {
            _ = Lay(data, plugin.Id, plugin.PackageDir);
        }
    }
}
