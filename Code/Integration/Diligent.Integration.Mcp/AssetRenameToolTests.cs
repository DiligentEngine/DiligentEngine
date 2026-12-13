using System;
using Diligent.Content;
using Diligent.Editor.Mcp;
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

/// asset_rename, the Assets browser's Rename for an agent: the asset keeps its guid, so what used
/// it still does, and the default scene's path follows; a name the rule refuses or one taken in
/// the group is refused, saying why.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class AssetRenameToolTests
{
    [Fact]
    public void ItKeepsTheGuidTheDefaultScenesPathFollowsBadAndTakenNamesRefused()
    {
        string dir = Scratch("mcp_asset_rename");
        try
        {
            // NO TEARDOWN, where the Beef unregistered the pipeline's types after the case: the
            // registry is global and registration idempotent here, as every ported suite that
            // registers it relies on.
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetRenameTool.Register(server, session, operations);

            string noProject = CallErr(server, "asset_rename",
                With(With(Obj(), "guid", "00000000-0000-0000-0000-000000000001"), "name", "x"));
            Assert.Contains("project_open", noProject);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Renaming"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Guid level = AuthorScene(session, "level");
            Guid spare = AuthorScene(session, "spare");
            session.Project!.Settings.DefaultSceneId = level;
            session.Project.Settings.DefaultScene = "level";
            ContentDatabase db = session.Project.SourceDb;

            // Renamed, the guid kept.
            {
                JsonValue renamed = CallOk(server, "asset_rename", Rename(spare, "granite"));
                Assert.Equal("granite", renamed.Get("name")!.AsString());
                Assert.Equal("granite", renamed.Get("path")!.AsString());
                Assert.True((db.GetInstance(spare) != null)
                    && (db.GetInstance(spare)!.Name == "granite"));
                Assert.Null(db.GetInstanceByPath("spare"));
            }

            // The default scene's path follows its rename.
            _ = CallOk(server, "asset_rename", Rename(level, "Level1"));
            Assert.Equal(level, session.Project.Settings.DefaultSceneId);
            Assert.Equal("Level1", session.Project.Settings.DefaultScene);

            // Refused, saying why; nothing renamed.
            string taken = CallErr(server, "asset_rename", Rename(level, "granite"));
            Assert.StartsWith("an asset named 'granite' already exists", taken);
            Assert.Equal("A name cannot hold /.",
                CallErr(server, "asset_rename", Rename(level, "a/b")));
            Assert.Equal("A name cannot start or end with a space, or end with a dot.",
                CallErr(server, "asset_rename", Rename(level, "level.")));
            Assert.Equal("Level1", db.GetInstance(level)!.Name);
            string unknown = CallErr(server, "asset_rename",
                Rename(new Guid(0x31, 0x32, 0, 0, 0, 0, 0, 0, 0, 0, 0), "x"));
            Assert.StartsWith("no asset with guid", unknown);
            string bad = CallErr(server, "asset_rename",
                With(With(Obj(), "guid", "not-a-guid"), "name", "x"));
            Assert.Contains("invalid guid", bad);

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static JsonValue Rename(Guid id, string name) =>
        With(With(Obj(), "guid", id.ToString()), "name", name);

    private static Guid AuthorScene(ProjectSession session, string name)
    {
        using Scene authored = new Scene(name);
        EngineSceneComposition.AddAllSceneManagers(authored);
        _ = authored.CreateEntity("anchor");
        Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance(name,
            McpTools.SceneDocument)!;
        Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
        return instance.Id;
    }
}
