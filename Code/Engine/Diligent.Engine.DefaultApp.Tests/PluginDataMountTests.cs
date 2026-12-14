using System.Collections.Generic;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using static Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Engine.DefaultApp.Tests;

/// The probe package's Engine part: nothing but a plugin to load.
public sealed class DataProbePart : PluginPart
{
    public override string PluginId => "data_probe";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
    }

    public override void Unload(PluginContext context)
    {
    }
}

/// A project's own package carries data files in its Data/, read at the paths they would have under
/// the data root: laid over the app's data mount once the plugin loads, and gone with its host.
[Collection("DefaultApp")]
public sealed class PluginDataMountTests
{
    private static void LoadProbe(DefaultApplication app, DataProbePart probe)
    {
        PluginHost? plugins = app.CreatePluginHost(HostRole.Player);
        Assert.NotNull(plugins);
        string xml = PluginHostWiringTests.ProbeManifest("data_probe");
        Assert.True(plugins.AddLinked(xml, [probe]).IsOk);
        PluginLoadReport report = new PluginLoadReport();
        plugins.Load(["data_probe"], report);
        Assert.True(report.Loaded.Count == 1,
            (report.Refused.Count > 0) ? report.Refused[0].Reason : "");
    }

    [Fact]
    public void AProjectPackagesDataIsInTheDataMountWhileItsPluginIsLoaded()
    {
        string project = IoPath.Join(CurrentDirectory, "scratch_defaultapp_plugin_data");
        _ = RemoveDirectoryRecursive(project);
        try
        {
            NativeFileSystem disk = new NativeFileSystem(project);
            Assert.True(disk.Save("Plugins/Probe/Data/Editor/Probe/Page.xml", [1]).IsOk);

            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.Configure(host);
            IFileSystem data = app.DataFileSystem!;
            Assert.False(data.Exists("Editor/Probe/Page.xml"));

            DataProbePart probe = new DataProbePart();
            List<EnabledPlugin> enabled =
            [
                new EnabledPlugin { Id = "data_probe", Path = "Plugins/Probe" },
            ];

            LoadProbe(app, probe);
            app.LayProjectPluginData(project, enabled);
            Assert.True(data.Exists("Editor/Probe/Page.xml"));
            Assert.True(data.Exists(".dataroot"), "the data root is still there beneath it");

            app.DestroyPluginHost();
            Assert.False(data.Exists("Editor/Probe/Page.xml"));

            // A package that holds a path the data root holds is not laid at all.
            Assert.True(disk.Save("Plugins/Probe/Data/.dataroot", [1]).IsOk);
            LoadProbe(app, probe);
            app.LayProjectPluginData(project, enabled);
            Assert.False(data.Exists("Editor/Probe/Page.xml"));
            app.DestroyPluginHost();

            host.Subsystems.Startup();
            app.OnStartup(host);
            host.Subsystems.Shutdown();
            app.OnShutdown(host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(project);
        }
    }

    /// An editor distribution has no package folders: it keeps the official plugins' data files
    /// under its data root, Plugins/&lt;id&gt;/Data, and its host lays them over the root as a
    /// checkout's are laid from the packages.
    [Fact]
    public void ADistributionsPluginDataUnderPluginsIsReadAtTheEnginesPaths()
    {
        string root = IoPath.Join(CurrentDirectory, "scratch_defaultapp_dist_data");
        _ = RemoveDirectoryRecursive(root);
        try
        {
            NativeFileSystem disk = new NativeFileSystem(root);
            Assert.True(disk.Save(".dataroot", [1]).IsOk);
            Assert.True(disk.Save("Plugins/torch/Data/Editor/Torch/Page.xml", [1]).IsOk);

            using StubHost host = new StubHost();
            using DefaultApplication app = new DefaultApplication();
            app.SetDataRoot(root);
            app.Configure(host);
            Assert.True(app.DataFileSystem!.Exists("Editor/Torch/Page.xml"));
            Assert.True(app.DataFileSystem.Exists("Plugins/torch/Data/Editor/Torch/Page.xml"),
                "the copy itself stays where it is");

            host.Subsystems.Startup();
            app.OnStartup(host);
            host.Subsystems.Shutdown();
            app.OnShutdown(host);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
