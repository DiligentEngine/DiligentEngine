using System.Text;
using Diligent.Core;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Runtime.Tests;

/// Where a binary's plugin packages are: its checkout's Code/Plugins, four folders above its build
/// folder (Bin/bin/&lt;Project&gt;/&lt;config&gt;), and in it the package whose manifest names a
/// plugin.
public class PluginPackagesTests
{
    private static void WritePackage(string dir, string id)
    {
        Assert.True(CreateDirectory(dir));
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Name = id,
            Version = "1.0.0",
        };
        Result<string> xml = manifest.Write();
        Assert.True(xml.IsOk);
        Assert.True(WriteFile(IoPath.Join(dir, PluginManifest.FileName),
            Encoding.UTF8.GetBytes(xml.Value)).IsOk);
    }

    [Fact]
    public void ABinaryInACheckoutsBuildFindsItsPackagesByManifest()
    {
        string root = IoPath.Join(CurrentDirectory, "scratch_plugin_packages");
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string binary = IoPath.Join(root, "Bin/bin/Player/debug");
            Assert.True(CreateDirectory(binary));
            string packages = IoPath.Join(root, "Code/Plugins");
            WritePackage(IoPath.Join(packages, "Lamp"), "lamp");
            WritePackage(IoPath.Join(packages, "Torch"), "torch");

            Assert.Equal(packages, PluginPackages.PackagesRootOf(binary));
            Assert.Equal(packages, PluginPackages.PackagesRootOf($"{binary}/")); // the same folder
            Assert.True(PluginPackages.FindPackage(packages, "torch", out string dir));
            Assert.Equal(IoPath.Join(packages, "Torch"), dir);
            Assert.False(PluginPackages.FindPackage(packages, "candle", out _), "no package names it");
            Assert.False(PluginPackages.FindPackage("", "torch", out _), "no packages folder");

            // A binary not in a checkout's build has none.
            string outside = IoPath.Join(root, "Games/Lamp/bin");
            Assert.True(CreateDirectory(outside));
            Assert.Empty(PluginPackages.PackagesRootOf(outside));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
