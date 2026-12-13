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
using Diligent.Textures.Pipeline;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// asset_delete: an unused asset goes; one the project still uses is refused with its users
/// named, and nothing changes; force deletes it anyway.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class AssetDeleteToolTests
{
    [Fact]
    public void AnUnusedAssetGoesAndAUsedOneIsRefusedUnlessForced()
    {
        string dir = Scratch("mcp_asset_delete");
        try
        {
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
            AssetDeleteTool.Register(server, session, builders, operations);

            string noProject = CallErr(server, "asset_delete",
                With(Obj(), "guid", "00000000-0000-0000-0000-000000000001"));
            Assert.Contains("project_open", noProject);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Deleting"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Guid main = AuthorScene(session, "main");
            Guid spare = AuthorScene(session, "spare");
            session.Project!.Settings.DefaultSceneId = main;
            ContentDatabase db = session.Project.SourceDb;

            // Unused: it goes.
            {
                JsonValue deleted = CallOk(server, "asset_delete",
                    With(Obj(), "guid", spare.ToString()));
                Assert.True(deleted.Get("deleted")!.AsBool());
                Assert.Equal("spare", deleted.Get("name")!.AsString());
                Assert.Null(db.GetInstance(spare));
            }

            // The default scene: refused, its user named, and still there.
            string refusal = CallErr(server, "asset_delete",
                With(Obj(), "guid", main.ToString()));
            Assert.Contains("defaultSceneId", refusal);
            Assert.Contains("Nothing was deleted", refusal);
            Assert.NotNull(db.GetInstance(main));

            // Forced: it goes, the reference left for the agent to fix.
            {
                JsonValue args = With(Obj(), "guid", main.ToString());
                args.Set("force", JsonValue.MakeBool(true));
                _ = CallOk(server, "asset_delete", args);
                Assert.Null(db.GetInstance(main));
            }

            Assert.Contains("no asset",
                CallErr(server, "asset_delete", With(Obj(), "guid", spare.ToString())));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// deleteSource: the asset's own file under Sources/ goes with it, so an asset made again
    /// takes its old name; a file another asset still names stays; without it, every file stays.
    [Fact]
    public void DeleteSourceRemovesAFileNoOtherAssetNames()
    {
        string dir = Scratch("mcp_delete_source_project");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            McpServer server = new McpServer();
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetDeleteTool.Register(server, session, builders, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "DeleteSource"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Group root = session.Project!.SourceDb.RootGroup;
            string sources = session.Project.SourcesRoot();
            _ = CreateDirectory(sources);

            // Four textures over three files: "own.png" one asset's, "shared.png" two assets'.
            Guid own = Texture(root, sources, "own", "own.png");
            Guid sharedA = Texture(root, sources, "sharedA", "shared.png");
            Guid sharedB = Texture(root, sources, "sharedB", "shared.png");
            Guid kept = Texture(root, sources, "kept", "kept.png");

            // Its own file: removed.
            JsonValue removed = CallOk(server, "asset_delete", WithSource(own));
            Assert.Equal("own.png", removed.Get("sourceDeleted")!.AsString());
            Assert.False(FileExists(Diligent.Core.IO.Path.Join(sources, "own.png")));

            // A file another asset names: kept, saying so; once the last one goes, removed.
            JsonValue shared = CallOk(server, "asset_delete", WithSource(sharedA));
            Assert.StartsWith("shared.png", shared.Get("sourceKept")!.AsString());
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(sources, "shared.png")));
            _ = CallOk(server, "asset_delete", WithSource(sharedB));
            Assert.False(FileExists(Diligent.Core.IO.Path.Join(sources, "shared.png")));

            // Without deleteSource: the file stays, as the Assets browser leaves it.
            JsonValue plain = CallOk(server, "asset_delete",
                With(Obj(), "guid", kept.ToString()));
            Assert.False(plain.Has("sourceDeleted"));
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(sources, "kept.png")));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static JsonValue WithSource(Guid id)
    {
        JsonValue args = With(Obj(), "guid", id.ToString());
        args.Set("deleteSource", JsonValue.MakeBool(true));
        return args;
    }

    private static Guid Texture(Group root, string sources, string name, string file)
    {
        Assert.True(WriteFile(Diligent.Core.IO.Path.Join(sources, file),
            System.Text.Encoding.UTF8.GetBytes("png")).IsOk);
        Instance instance = root.CreateInstance(name, typeof(TextureAsset).FullName!)!;
        Assert.NotNull(instance);
        TextureAsset asset = new TextureAsset();
        asset.FileName.Set(file);
        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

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
