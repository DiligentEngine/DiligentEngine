using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Integration.Plugins;

/// Each sample game's scenes and prefabs are stored as the editor saves them now, with every
/// plugin the game enables loaded and its own code built: a component written at an older data
/// version still reads, through its migration, so nothing else notices when a version moves and the
/// samples stay behind. Resaving a scene (scene_read, then scene_write) brings it up to date.
[Collection("ProcessPlugins")]
public class SampleStorageTests
{
    [Fact]
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Reaches ToolPlugins.ToolPlugins, which reflects; see open question 6.")]
    public void EverySampleSceneAndPrefabIsStoredAsTheEditorSavesIt()
    {
        PluginParts.LinkSampleParts();
        string dataRoot = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(dataRoot));
        string samples = IoPath.Join(dataRoot, "SampleProjects");

        List<string> behind = [];
        int checkedCount = 0;
        foreach (string directory in System.IO.Directory.GetDirectories(samples))
        {
            if (!System.IO.File.Exists(IoPath.Join(directory, "Project.xml")))
            {
                continue;
            }

            using EditorProject? project = EditorProject.Open(directory);
            Assert.True(project != null, $"{directory} does not open");
            using ToolPlugins tool = new ToolPlugins(HostRole.Mcp, project);
            foreach (PluginRefusal refused in tool.Report.Refused)
            {
                Assert.Fail($"{directory}: a plugin did not load: {refused.Reason}");
            }

            List<Instance> documents = [];
            Collect(project.SourceDb.RootGroup, documents);
            foreach (Instance instance in documents)
            {
                Assert.True(McpTools.ReadSceneStream(instance, out string xml),
                    $"{instance.GetPath()} has no scene stream");
                SceneParseReport report = new SceneParseReport();
                SceneValidation.Parse(xml, report, out string stored, true,
                    McpTools.IsSceneDocument(instance));
                Assert.True(report.Valid, $"{instance.GetPath()}: {report.Error}");
                if (stored != xml)
                {
                    behind.Add(IoPath.GetFileName(directory) + "/" + instance.GetPath());
                }

                checkedCount++;
            }
        }

        Assert.True(checkedCount > 0, "no sample scenes found");
        StringBuilder said = new StringBuilder("not stored as the editor saves them (resave them):");
        foreach (string path in behind)
        {
            _ = said.Append(' ').Append(path);
        }

        Assert.True(behind.Count == 0, said.ToString());
    }

    private static void Collect(Group group, List<Instance> outDocuments)
    {
        foreach (Instance instance in group.Instances)
        {
            if (McpTools.IsSceneDocument(instance) || McpTools.IsPrefabDocument(instance))
            {
                outDocuments.Add(instance);
            }
        }

        foreach (Group child in group.Groups)
        {
            Collect(child, outDocuments);
        }
    }
}
