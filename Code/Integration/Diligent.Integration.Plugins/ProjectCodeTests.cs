using System.Collections.Generic;
using Diligent.Editor.Project;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Integration.Plugins;

/// A project's own plugin package in a headless tool: NativeSample's package (its game, under
/// Code/NativeSample) loads with the project in the cook and the MCP host, each taking the parts
/// its role takes, built from the project's sources, and leaves the plugin registry as the tool
/// lets the project go.
[Collection("ProcessPlugins")]
public class ProjectCodeTests
{
    private const string Id = "nativesample";

    [Fact]
    public void AProjectsOwnPackageLoadsInAToolByItsRole()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        using EditorProject project =
            EditorProject.Open(IoPath.Join(dataRoot, "SampleProjects", "NativeSample"))!;
        Assert.NotNull(project);
        Assert.Empty(KindsOf(Id));

        // A cook takes the Engine and Pipeline parts: the note's builder is the project's own.
        using (ToolPlugins cook = new ToolPlugins(HostRole.Cook, project))
        {
            Assert.Contains(Id, cook.Report.Loaded);
            Assert.Null(cook.Report.FindRefusal(Id));
            Assert.Equal([PluginPartKind.Engine, PluginPartKind.Pipeline], KindsOf(Id));
        }

        Assert.Empty(KindsOf(Id));

        // The MCP host takes the Tooling part as well, and still no Editor part.
        using (ToolPlugins mcp = new ToolPlugins(HostRole.Mcp, project))
        {
            Assert.Contains(Id, mcp.Report.Loaded);
            Assert.Equal([PluginPartKind.Engine, PluginPartKind.Pipeline, PluginPartKind.Tooling],
                KindsOf(Id));
        }

        Assert.Empty(KindsOf(Id));
    }

    /// The kinds of `id`'s parts the plugin registry holds, sorted.
    private static List<PluginPartKind> KindsOf(string id)
    {
        List<PluginPartKind> kinds = [];
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            if (part.PluginId == id)
            {
                kinds.Add(part.Kind);
            }
        }

        kinds.Sort();
        return kinds;
    }
}
