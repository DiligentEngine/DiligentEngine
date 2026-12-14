using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Engine.DefaultApp;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Integration.Plugins;

/// The official plugin packages' data files: each package's Data/ is laid over the engine's data
/// root, and a path two of them hold, or one of them and the data root, is refused when it is laid.
/// This keeps the tree free of such clashes, so no host ever meets one.
[Collection("ProcessPlugins")]
public class PluginDataTests
{
    /// The checkout's official packages, Code/Plugins/&lt;Name&gt;, beside the data root it found.
    private static List<string> OfficialPackages(string dataRoot)
    {
        List<string> packages = [];
        string plugins = IoPath.Join(IoPath.GetDirectoryName(dataRoot), "Code", "Plugins");
        _ = FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                packages.Add(IoPath.Join(plugins, name.ToString()));
            }
        });
        return packages;
    }

    [Fact]
    public void TheOfficialPackagesDataHoldsNoPathTheDataRootOrAnotherPackageHolds()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        LayeredFileSystem data = new LayeredFileSystem(new NativeFileSystem(dataRoot),
            "the data root");
        List<string> packages = OfficialPackages(dataRoot);
        Assert.NotEmpty(packages);
        foreach (string package in packages)
        {
            string folder = IoPath.Join(package, "Data");
            if (!FileSystem.DirectoryExists(folder))
            {
                continue;
            }

            bool laid = data.AddLayer(IoPath.GetFileName(package), new NativeFileSystem(folder),
                out string refusal).IsOk;
            Assert.True(laid, refusal);
        }

        // The dialogue plugin's page markup is in its package, read at the path it had under the
        // data root.
        Assert.False(FileSystem.FileExists(IoPath.Join(dataRoot, "Editor/Dialogue/CastPage.xml")));
        Assert.True(data.Exists("Editor/Dialogue/CastPage.xml"));
    }

    [Fact]
    public void AHostLaysTheDataOfEachPluginItLinksFromItsCheckout()
    {
        PluginParts.Link();
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        LayeredFileSystem data = new LayeredFileSystem(new NativeFileSystem(dataRoot),
            "the data root");
        PluginData.LayOwn(data, dataRoot);
        List<LinkedPluginFolder> folders = [];
        PluginPackages.OwnPackageFolders(folders);
        Assert.True(folders.Count != 0,
            "a test binary in the checkout's build finds its plugins' packages");
        foreach (LinkedPluginFolder plugin in folders)
        {
            Assert.True(data.HasLayer(plugin.Id)
                == FileSystem.DirectoryExists(IoPath.Join(plugin.PackageDir, "Data")), plugin.Id);
        }
    }
}
