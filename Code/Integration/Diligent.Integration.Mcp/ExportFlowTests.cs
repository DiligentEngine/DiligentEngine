using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Registration;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// project_export: a REAL dist from an authored project, the player staged from a stand in host
/// build, plus the refusals: no project, an unknown preset.
///
/// A COLLECTION of its own: it sets the export templates root in the environment, which is one
/// per process.
[Collection("ExportTemplates")]
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class ExportFlowTests
{
    [Fact]
    public void ProjectExportMakesARealDistFromAnAuthoredProject()
    {
        string dir = Scratch("mcp_export_project");

        // A stand in player directory beside the "host tool", as the build lays them out.
        string playerDir = Scratch("mcp_export_player");

        // An empty templates root, so the export takes the host template (this build's player and
        // its sidecars) and never a template installed on the machine running the suite.
        string templatesRoot = Scratch("mcp_export_templates");
        try
        {
            _ = CreateDirectory(templatesRoot);
            System.Environment.SetEnvironmentVariable(ExportTemplates.RootEnvironmentVariable,
                templatesRoot);
            _ = CreateDirectory(playerDir);
            _ = WriteFile(Diligent.Core.IO.Path.Join(playerDir,
                    BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
                System.Text.Encoding.UTF8.GetBytes("#!player\n"));
            _ = WriteFile(
                Diligent.Core.IO.Path.Join(playerDir, BuildLayout.ThirdPartyNotices),
                System.Text.Encoding.UTF8.GetBytes("notices\n"));
            string dataRoot = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, dataRoot);

            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, dataRoot);
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                dataRoot);
            ProjectExportTool.Register(server, session, operations);

            Assert.Contains("project_open", CallErr(server, "project_export", Obj()));

            // No script language, as the port's projects have none.
            JsonValue create = With(With(Obj(), "directory", dir), "name", "Exportable");
            create.Set("languages", JsonValue.MakeArray());
            _ = CallOk(server, "project_create", create);
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            // Nor physics, which a new project enables: the staged template's player links neither.
            session.Project!.Settings.Plugins.Clear();
            Assert.True(session.Project.SaveSettings().IsOk);

            {
                using Scene authored = new Scene("main");
                EngineSceneComposition.AddAllSceneManagers(authored);
                _ = authored.CreateEntity("anchor");
                Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance("main",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
            }

            Assert.Contains("available",
                CallErr(server, "project_export", With(Obj(), "preset", "NoSuchPreset")));

            JsonValue exported = CallOk(server, "project_export", Obj());
            Assert.True(exported.Get("exported")!.AsBool());
            Assert.True(exported.Get("scenesStaged")!.AsInt() >= 1);
            Assert.Equal(0, exported.Get("cookFailed")!.AsInt());
            string outputDir = exported.Get("outputDir")!.AsString();
            Assert.NotEqual(string.Empty, outputDir);
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(outputDir, "Content.pak")));
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(outputDir, "player.xml")));
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(outputDir,
                "Data/Engine/Shaders/shaders.dpak")), "the shader pack cooked from the data root");
            Assert.True(exported.Get("filesStaged")!.AsInt() >= 1, "the player staged");
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(outputDir,
                BuildLayout.ExecutableName(GamePackage.NameFor("Exportable")))),
                "the player named after the game");

            // The licences the player's binary carries go with it: a sidecar the build lists.
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(outputDir,
                BuildLayout.ThirdPartyNotices)), "the third-party notices arrive with the player");

            owner.Close(session);
        }
        finally
        {
            System.Environment.SetEnvironmentVariable(ExportTemplates.RootEnvironmentVariable,
                string.Empty);
            _ = RemoveDirectoryRecursive(templatesRoot);
            _ = RemoveDirectoryRecursive(playerDir);
            _ = RemoveDirectoryRecursive(dir);
        }
    }
}
