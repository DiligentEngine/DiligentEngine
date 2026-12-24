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
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
    public void AProjectsOwnPackageLoadsInAToolByItsRole()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        using EditorProject project =
            EditorProject.Open(IoPath.Join(dataRoot, "SampleProjects", "NativeSample"))!;
        Assert.NotNull(project);
        Assert.Empty(KindsOf(Id));

        // A cook takes the Engine and Pipeline parts: the note's builder is the project's own.
        Diligent.Behavior.Pipeline.BehaviorAssemblyHost code = LoadAndUnload(project,
            HostRole.Cook, [PluginPartKind.Engine, PluginPartKind.Pipeline]);

        // Gone with the tool's plugins: nothing the load registered still holds the code, so a
        // rebuild's assemblies would replace it rather than load beside it.
        Assert.Empty(KindsOf(Id));
        Assert.True(code.UnloadCompleted(), "the project's code did not unload");

        // The MCP host takes the Tooling part as well, and still no Editor part.
        using (ToolPlugins mcp = new ToolPlugins(HostRole.Mcp, project))
        {
            Assert.Contains(Id, mcp.Report.Loaded);
            Assert.Equal([PluginPartKind.Engine, PluginPartKind.Pipeline, PluginPartKind.Tooling],
                KindsOf(Id));
        }

        Assert.Empty(KindsOf(Id));
    }

    /// The project's code and its package loaded by a tool of `role`, the parts it takes checked,
    /// and let go of: in a method of its own, so nothing of the tool outlives it in a local.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
    private static Diligent.Behavior.Pipeline.BehaviorAssemblyHost LoadAndUnload(
        EditorProject project, HostRole role, List<PluginPartKind> kinds)
    {
        using ToolPlugins tool = new ToolPlugins(role, project);
        Assert.Contains(Id, tool.Report.Loaded);
        Assert.Null(tool.Report.FindRefusal(Id));
        Assert.Equal(kinds, KindsOf(Id));
        Assert.NotNull(tool.Code);
        return tool.Code!;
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
