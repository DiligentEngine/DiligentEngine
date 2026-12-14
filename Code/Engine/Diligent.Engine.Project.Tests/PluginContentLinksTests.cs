using System;
using System.Collections.Generic;
using Diligent.Runtime;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using IoPath = System.IO.Path;

namespace Diligent.Engine.Project.Tests;

/// Where an enabled plugin's content is linked from, and whether it may be edited. An official
/// plugin's is its package in a source checkout and the copy under the data root in an editor
/// distribution, read-only there; a project package's is its folder, always editable.
public class PluginContentLinksTests
{
    [Fact]
    public void AnOfficialPluginsInADistributionIsReadOnlyAProjectPackagesEditable()
    {
        string root = IoPath.Join(CurrentDirectory, "scratch_project_plugin_content");
        _ = RemoveDirectoryRecursive(root);
        try
        {
            string data = IoPath.Join(root, "Data");
            string project = IoPath.Join(root, "Game");
            Assert.True(CreateDirectory(IoPath.Join(data, "Plugins/torch/Content")));
            Assert.True(CreateDirectory(IoPath.Join(data, "Plugins/torch/Sources")));
            Assert.True(CreateDirectory(IoPath.Join(data, "Plugins/plain"))); // no content
            Assert.True(CreateDirectory(IoPath.Join(project, "Plugins/Lamp/Content")));
            {
                PluginManifest manifest = new PluginManifest { Id = "lamp", Version = "2.1.0" };
                Assert.True(WriteFile(
                    IoPath.Join(project, $"Plugins/Lamp/{PluginManifest.FileName}"),
                    System.Text.Encoding.UTF8.GetBytes(manifest.Write().Value)).IsOk);
            }

            ProjectSettings settings = new ProjectSettings();
            foreach (string id in new[] { "torch", "plain", "lamp" })
            {
                EnabledPlugin entry = new EnabledPlugin { Id = id };
                if (id == "lamp")
                {
                    entry.Path = "Plugins/Lamp";
                }

                settings.Plugins.Add(entry);
            }

            // Without the distribution's marker, the copy is editable (as a checkout's package
            // is).
            List<PluginContentLink> links = [];
            PluginContentLinks.Find(project, settings, data, links);
            Assert.Equal(2, links.Count);
            Assert.Equal("torch", links[0].Id);
            Assert.Equal("Plugins/torch", links[0].Path);
            Assert.Equal(IoPath.Join(data, "Plugins/torch/Content"), links[0].Content);
            Assert.Equal(IoPath.Join(data, "Plugins/torch/Sources"), links[0].Sources);
            Assert.False(links[0].ReadOnly);
            Assert.Equal("lamp", links[1].Id);
            Assert.Equal(IoPath.Join(project, "Plugins/Lamp/Content"), links[1].Content);
            Assert.Empty(links[1].Sources);
            Assert.False(links[1].ReadOnly);
            Assert.True(links[0].Official);
            Assert.False(links[1].Official);

            // From the package's manifest; its cook key takes it.
            Assert.Equal("2.1.0", links[1].Version);

            // In a distribution the official plugin's content is read-only; the project's own
            // package stays editable.
            Assert.True(WriteFile(IoPath.Join(data, PluginPackages.DistributionMarker),
                ReadOnlySpan<byte>.Empty).IsOk);
            links.Clear();
            PluginContentLinks.Find(project, settings, data, links);
            Assert.Equal(2, links.Count);
            Assert.True(links[0].ReadOnly);
            Assert.False(links[1].ReadOnly);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(root);
        }
    }
}
