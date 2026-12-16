using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Behavior.Pipeline;
using Diligent.Editor.Project;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Integration.Plugins;

/// The player an export generates, published: NativeSample's, its game compiled in, links the
/// plugins its project enables and its own package, and runs.
[Collection("ProcessPlugins")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "A test describes a game's own assembly as the cook does; tests are never trimmed.")]
public class PlayerPublishTests
{
    private const string Scratch = "scratch_player_publish";

    [Fact]
    public void AGeneratedPlayerPublishesWithTheGameAndThePluginsItsProjectEnables()
    {
        string dataRoot = DataRoot.FindDataRoot();
        Assert.True(ProjectBuild.FindCheckout(dataRoot, out string checkout));
        string projectDirectory = IoPath.Join(dataRoot, "SampleProjects", "NativeSample");
        using EditorProject project = EditorProject.Open(projectDirectory)!;
        Assert.NotNull(project);

        // The game's classes, as the cook describes them.
        List<string> engineParts = [];
        ProjectCode.PartProjects(projectDirectory, project.Settings, HostRole.Player, engineParts);
        Assert.Single(engineParts);
        BehaviorAssemblyDescription description = BehaviorProjectCache.Describe(engineParts[0]);
        Assert.Equal(string.Empty, description.Fault);
        List<PlayerBehaviorClass> classes = [];
        foreach (BehaviorClassDescription described in description.Classes)
        {
            if (!described.IsFaulted)
            {
                classes.Add(new PlayerBehaviorClass(described.ClassName, described.FullName));
            }
        }

        Assert.Equal(3, classes.Count);

        string platform = PluginHost.HostPlatform;
        Assert.True(PlayerProject.Generate(projectDirectory, project.Settings, checkout, platform,
            "NativeSample", classes, out string projectFile, out string error).IsOk, error);

        string output = IoPath.GetFullPath(Scratch);
        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        BehaviorBuildResult published = BehaviorProjectBuilder.Publish(projectFile, "Debug",
            PlayerProject.RuntimeIdentifier(platform), output,
            cancel: TestContext.Current.CancellationToken);
        Assert.True(published.Succeeded, published.Output);

        // The game beside the player, and the player linking every plugin the project enables:
        // the parts registered themselves when the generated Main loaded them.
        Assert.True(File.Exists(IoPath.Join(output, "NativeSample.Engine.dll")));
        string player = IoPath.Join(output, OperatingSystem.IsWindows() ? "NativeSample.exe" : "NativeSample");
        Assert.True(File.Exists(player), "the player is named after the export's player");
        List<TemplatePlugin> linked = [];
        ExportTemplates.ReadPlayerPlugins(player, linked);
        List<string> ids = linked.ConvertAll(p => p.Id);
        foreach (string id in new[] { "nativesample", "particles", "terrain", "navigation",
            "physics", "physics_jolt" })
        {
            Assert.Contains(id, ids);
        }

        Directory.Delete(output, recursive: true);
    }
}
