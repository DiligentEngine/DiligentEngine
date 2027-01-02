namespace Diligent.Integration.Mcp;

using System;
using System.Collections.Generic;
using Diligent.Behavior.Resource;
using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Net.Replication;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

/// The scene tools as an agent uses them: author, validate, write, read back byte for byte, and
/// the real refusals, over XML a REAL SaveScene wrote so the tools are proven against the
/// editor's own text. Then host_info's live state.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class SceneFlowTests
{
    [Fact]
    public void SceneToolsAuthorValidateReadBackAndRefuse()
    {
        string dir = Scratch("mcp_scene_project");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            SceneTools.Register(server, session, BehaviorClassCatalog.Shared);
            ProjectResources.Register(server, session);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "SceneFix"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // The seed: two entities, one the other's child, and a REAL component record on the
            // full manager set, exactly the set the validate scratch carries, so validation
            // exercises a genuine component payload end to end.
            string seedGuid;
            {
                using Scene authored = new Scene("arena");
                EngineSceneComposition.AddAllSceneManagers(authored);
                EntityHandle hero = authored.CreateEntity("hero");
                EntityHandle torch = authored.CreateEntity("torch");
                authored.SetParent(torch, hero);
                _ = authored.GetSystem<NetworkComponentManager>()!.Add(hero);
                Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance("seed",
                    McpTools.SceneDocument)!;
                Assert.NotNull(instance);
                Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
                seedGuid = instance.Id.ToString();
            }

            JsonValue read = CallOk(server, "scene_read", With(Obj(), "guid", seedGuid));
            Assert.Equal("seed", read.Get("name")!.AsString());
            string seedXml = read.Get("xml")!.AsString();
            Assert.NotEqual(string.Empty, seedXml);
            Assert.Contains("net.Network", seedXml);

            // scene_validate on the raw xml confirms the structure AND the payload: FULL.
            JsonValue valid = CallOk(server, "scene_validate", With(Obj(), "xml", seedXml));
            Assert.True(valid.Get("valid")!.AsBool());
            Assert.Equal("arena", valid.Get("sceneName")!.AsString());
            Assert.Equal(2, valid.Get("entityCount")!.AsInt());
            Assert.Equal(1, valid.Get("rootCount")!.AsInt());
            Assert.Equal("full", valid.Get("componentValidation")!.AsString());
            Assert.Equal(0, valid.Get("warnings")!.Count);

            // A record of a GENUINELY unknown component type is kept unread with a captured
            // warning: still valid, and the agent is told what this host has no code for. The
            // check's binary pass cannot carry the record, but a write keeps it, so the report
            // says that rather than that it was dropped.
            {
                string mangled = seedXml.Replace("net.Network", "bogus.NoSuchComponent");
                JsonValue report = CallOk(server, "scene_validate",
                    With(Obj(), "xml", mangled));
                Assert.True(report.Get("valid")!.AsBool());
                JsonValue warnings = report.Get("warnings")!;
                Assert.True(warnings.Count >= 1, "the unread record is reported");
                bool kept = false;
                for (int i = 0; i < warnings.Count; i++)
                {
                    string line = warnings.At(i)!.AsString();
                    Assert.DoesNotContain("dropping", line);
                    kept |= line.StartsWith(
                        "1 component record(s) of types this host has no code for: a write keeps them",
                        StringComparison.Ordinal);
                }

                Assert.True(kept, "what a write and a cook by this host do with it");
            }

            // Every successful write announces the asset to the host (the editor host tells the
            // open pages editing it); a refused write announces nothing.
            List<Guid> announced = [];
            session.OnAssetWritten = announced.Add;

            // scene_write creates a new scene from the xml; a scene as the editor saved it (what
            // scene_read gives) is stored byte identical.
            JsonValue written = CallOk(server, "scene_write",
                With(With(With(Obj(), "xml", seedXml), "name", "authored"), "group", "levels"));
            Assert.True(written.Get("written")!.AsBool());
            string newGuid = written.Get("guid")!.AsString();
            Assert.Single(announced);
            Assert.Equal(Guid.Parse(newGuid), announced[0]);
            JsonValue readBack = CallOk(server, "scene_read", With(Obj(), "guid", newGuid));
            Assert.Equal(seedXml, readBack.Get("xml")!.AsString());

            // The same scene as a generator writes it, laid out its own way and with its numbers
            // its own way (1.0 for 1), is stored as the editor saves it, so the file reads like
            // one the editor saved and a later save rewrites nothing.
            {
                string scripted = seedXml.Replace("><", ">\n\t<");
                int before = scripted.Length;
                scripted = scripted.Replace(">1</f32>", ">1.0</f32>");
                Assert.True(scripted.Length > before, "the seed has a 1 to write as 1.0");
                JsonValue compact = CallOk(server, "scene_write",
                    With(With(Obj(), "xml", scripted), "name", "scripted"));
                JsonValue stored = CallOk(server, "scene_read",
                    With(Obj(), "guid", compact.Get("guid")!.AsString()));
                Assert.Equal(seedXml, stored.Get("xml")!.AsString());
            }

            Assert.True(CallOk(server, "scene_validate", With(Obj(), "guid", newGuid))
                .Get("valid")!.AsBool());

            // The refusals, each with its reason.
            Assert.Contains("refused", CallErr(server, "scene_write",
                With(With(Obj(), "xml", "<not a scene>"), "name", "broken")));
            Assert.Contains("scene_read",
                CallErr(server, "prefab_read", With(Obj(), "guid", newGuid)));
            string taken = CallErr(server, "scene_write",
                With(With(Obj(), "xml", seedXml), "name", "seed"));
            Assert.True(taken.Contains("is already a scene") && taken.Contains(seedGuid)
                && taken.Contains("`guid`"),
                "a new asset never overwrites a same named one; the refusal names it and its guid");
            Assert.Contains("exactly one", CallErr(server, "scene_validate", Obj()));
            Assert.Contains("exactly one", CallErr(server, "scene_validate",
                With(With(Obj(), "xml", "x"), "guid", newGuid)));
            Assert.Equal(2, announced.Count);

            // A single root scene is a legal prefab; two roots are refused with the reason.
            JsonValue okPrefab = CallOk(server, "prefab_write",
                With(With(Obj(), "xml", seedXml), "name", "goodprefab"));
            Assert.True(okPrefab.Get("written")!.AsBool());
            Assert.Equal(3, announced.Count);

            // `name` makes a new asset: a name already taken in the group is refused, and what
            // holds it is left as it was. Another type's name (the scene "authored" in levels) is
            // refused naming the type; the tool's own type's name points at `guid` to overwrite
            // it.
            {
                string otherType = CallErr(server, "prefab_write",
                    With(With(With(Obj(), "xml", seedXml), "name", "authored"), "group",
                        "levels"));
                Assert.True(otherType.Contains("SceneDocument") && otherType.Contains(newGuid),
                    otherType);
                Assert.Equal(seedXml,
                    CallOk(server, "scene_read", With(Obj(), "guid", newGuid)).Get("xml")!
                        .AsString());
                string sameType = CallErr(server, "prefab_write",
                    With(With(Obj(), "xml", seedXml), "name", "goodprefab"));
                Assert.True(sameType.Contains("is already a prefab")
                    && sameType.Contains("`guid`"), sameType);
                Assert.Equal(3, announced.Count);
            }

            {
                using Scene twoRoots = new Scene("pair");
                EngineSceneComposition.AddAllSceneManagers(twoRoots);
                _ = twoRoots.CreateEntity("a");
                _ = twoRoots.CreateEntity("b");
                Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance("pair",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(twoRoots, instance).IsOk);
                JsonValue pairRead = CallOk(server, "scene_read",
                    With(Obj(), "guid", instance.Id.ToString()));
                Assert.Contains("ONE root", CallErr(server, "prefab_write",
                    With(With(Obj(), "xml", pairRead.Get("xml")!.AsString()), "name",
                        "badprefab")));
            }

            // The scenes double as read only resources, listed LIVE from the source database: the
            // written scene appears with no re-registration, byte identical to scene_read.
            JsonValue listed = Ask(server,
                """{"jsonrpc":"2.0","id":7,"method":"resources/list"}""");
            JsonValue resources = listed.Get("result")!.Get("resources")!;
            string uri = $"project://scene/{newGuid}";
            JsonValue? entry = Named(resources, "uri", uri);
            Assert.True(entry != null, "the written scene is listed");
            Assert.Equal("application/xml", entry!.Get("mimeType")!.AsString());
            Assert.Equal("levels/authored", entry.Get("name")!.AsString());
            JsonValue fetched = Ask(server,
                $"{{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"resources/read\",\"params\":{{\"uri\":\"{uri}\"}}}}");
            Assert.Equal(seedXml,
                fetched.Get("result")!.Get("contents")!.At(0)!.Get("text")!.AsString());

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// Prefab instances are counted, apart from the scene's own entities, and one whose prefab is
    /// not a prefab of the project is a warning from validate and from write.
    [Fact]
    public void ValidationCountsPrefabInstancesAndWarnsOnAMissingPrefab()
    {
        string dir = Scratch("mcp_scene_prefabs");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            SceneTools.Register(server, session, BehaviorClassCatalog.Shared);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Prefabs"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // A one-entity prefab, written the agent's way.
            string prefabId;
            {
                using Scene block = new Scene("block");
                EngineSceneComposition.AddAllSceneManagers(block);
                _ = block.CreateEntity("block");
                Instance staging = session.Project!.SourceDb.RootGroup.CreateInstance("staging",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(block, staging).IsOk);
                JsonValue read = CallOk(server, "scene_read",
                    With(Obj(), "guid", staging.Id.ToString()));
                prefabId = CallOk(server, "prefab_write",
                    With(With(Obj(), "xml", read.Get("xml")!.AsString()), "name", "Block"))
                    .Get("guid")!.AsString();
            }

            // A level with one entity of its own and two instances: the prefab, and a guid that
            // names nothing.
            Guid missing = Guid.NewGuid();
            string levelXml;
            {
                using Scene level = new Scene("level");
                EngineSceneComposition.AddAllSceneManagers(level);
                _ = level.CreateEntity("sun");
                level.AddPendingPrefabInstance(new PendingPrefabInstance
                {
                    PrefabId = Guid.Parse(prefabId),
                });
                level.AddPendingPrefabInstance(new PendingPrefabInstance
                {
                    PrefabId = missing,
                });
                Instance instance = session.Project!.SourceDb.RootGroup.CreateInstance("level",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(level, instance).IsOk);
                levelXml = CallOk(server, "scene_read",
                    With(Obj(), "guid", instance.Id.ToString())).Get("xml")!.AsString();
            }

            JsonValue report = CallOk(server, "scene_validate", With(Obj(), "xml", levelXml));
            Assert.True(report.Get("valid")!.AsBool());
            Assert.Equal(1, report.Get("entityCount")!.AsInt());
            Assert.Equal(2, report.Get("prefabInstances")!.AsInt());
            JsonValue warnings = report.Get("warnings")!;
            Assert.Equal(1, warnings.Count);
            Assert.StartsWith($"prefab instance 1: {missing} is not a prefab in this project",
                warnings.At(0)!.AsString());

            JsonValue written = CallOk(server, "scene_write",
                With(With(Obj(), "xml", levelXml), "name", "authored"));
            Assert.Equal(1, written.Get("warnings")!.Count);

            // Written without their roots' ids, the instances are stored with ones, so the
            // entities they spawn have the same ids at every load.
            {
                Instance authored = session.Project!.SourceDb.GetInstance(
                    Guid.Parse(written.Get("guid")!.AsString()))!;
                using Scene stored = new Scene("stored");
                EngineSceneComposition.AddAllSceneManagers(stored);
                Assert.True(SceneStorage.LoadScene(authored, stored).IsOk);
                List<Guid> roots = [];
                stored.ForEachPendingPrefabInstance(pending => roots.Add(pending.RootLiveId));
                Assert.Equal(2, roots.Count);
                Assert.DoesNotContain(Guid.Empty, roots);
                Assert.NotEqual(roots[0], roots[1]);
            }

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void HostInfoReportsPidStampVersionsAndLiveState()
    {
        string dir = Scratch("mcp_host_project");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            server.SetServerInfo("test-host", "9.9.9");
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            McpHostInfo.Register(server, "stamp-abc123",
                outState => outState.Set("projectOpen", JsonValue.MakeBool(session.IsOpen)));
            JsonValue info = CallOk(server, "host_info", Obj());
            Assert.True(info.Get("pid")!.AsNumber() > 0);
            Assert.Equal("stamp-abc123", info.Get("buildStamp")!.AsString());
            Assert.Equal("test-host", info.Get("serverName")!.AsString());
            Assert.Equal("9.9.9", info.Get("serverVersion")!.AsString());
            Assert.NotEqual(string.Empty, info.Get("protocolVersion")!.AsString());
            Assert.False(info.Get("host")!.Get("projectOpen")!.AsBool());

            // LIVE, not captured at registration.
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "H"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.True(CallOk(server, "host_info", Obj()).Get("host")!.Get("projectOpen")!
                .AsBool());

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }
}
