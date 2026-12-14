using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Runtime;
using Diligent.VFS;

namespace Diligent.Engine.DefaultApp;

/// A plugin package's data files: its `Data/` folder laid over the data mount under the plugin's
/// id, so a file it holds is read at the path it would have under the data root.
public static class PluginData
{
    /// Lays the plugin's data folder `folder` (its package's Data/) over `data` under `id`. True
    /// when laid, or when there is no such folder or it is laid already; false, logged naming both,
    /// when a file in it is already in the mount.
    public static bool Lay(LayeredFileSystem data, string id, string folder)
    {
        System.ArgumentNullException.ThrowIfNull(data);

        if (!FileSystem.DirectoryExists(folder) || data.HasLayer(id))
        {
            return true;
        }

        if (data.AddLayer(id, new NativeFileSystem(folder), out string refusal).IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"plugin '{id}': its data files are not laid over the data root: {refusal}");
            return false;
        }

        GlobalLogger.Log(LogLevel.Information,
            $"plugin '{id}': data files laid over the data root from {folder}");
        return true;
    }

    /// Lays the data folder of every plugin the running binary has: its packages in its checkout,
    /// and the copies an editor distribution keeps under `dataRoot` (Plugins/&lt;id&gt;/Data).
    public static void LayOwn(LayeredFileSystem data, string dataRoot)
    {
        List<PluginDataFolder> folders = [];
        PluginPackages.FindOwnPluginDataFolders(dataRoot, folders);
        foreach (PluginDataFolder plugin in folders)
        {
            _ = Lay(data, plugin.Id, plugin.Folder);
        }
    }
}
