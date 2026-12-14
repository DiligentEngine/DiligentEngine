using System;
using Diligent.Audio.Pipeline;
using Diligent.Content;
using Diligent.Editor.Mcp;
using Diligent.Engine.Composition;
using Diligent.Engine.Render;
using Diligent.Json;
using Diligent.Materials.Pipeline;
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

/// asset_uses across every edge kind on a real project: an asset to asset edge (a material's
/// texture, through the builder's ScanDependencies), a scene to asset edge (a mesh component's
/// Ref, through the full manager load and the factory less collector) and a project settings
/// edge; then project_health finding what broke and healing.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class AssetUsesTests
{
    [Fact]
    public void AssetUsesFindsEveryEdgeKind()
    {
        string dir = Scratch("mcp_uses_project");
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
            ProjectInfoTool.Register(server, session);
            AssetUsesTool.Register(server, session, builders);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Uses"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Group root = session.Project!.SourceDb.RootGroup;

            // The target: a texture.
            Instance tex = root.CreateInstance("stone", typeof(TextureAsset).FullName!)!;
            Assert.NotNull(tex);
            Assert.True(tex.WriteObject(new TextureAsset()).IsOk);
            string texGuid = tex.Id.ToString();

            // User 1, asset to asset: a material whose slot names the texture.
            Instance mat = root.CreateInstance("wall", typeof(MaterialAsset).FullName!)!;
            {
                MaterialAsset asset = new MaterialAsset();
                asset.Source.TextureSlots.Add("albedo");
                asset.Source.TextureIds.Add(tex.Id);
                Assert.True(mat.WriteObject(asset).IsOk);
            }

            string matGuid = mat.Id.ToString();

            // User 2, scene to asset: a mesh component's Ref carrying the texture's guid (any
            // guid a component Ref holds is a scene resource edge).
            string sceneGuid;
            {
                using Scene authored = new Scene("arena");
                EngineSceneComposition.AddAllSceneManagers(authored);
                EntityHandle e = authored.CreateEntity("wall");
                MeshComponentManager? meshes = authored.GetSystem<MeshComponentManager>();
                Assert.NotNull(meshes);
                meshes!.Add(e).Mesh.SetId(tex.Id);
                Instance instance = root.CreateInstance("arena", McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
                sceneGuid = instance.Id.ToString();
            }

            JsonValue uses = CallOk(server, "asset_uses", With(Obj(), "guid", texGuid));
            Assert.Equal(2, uses.Get("useCount")!.AsInt());
            JsonValue? matUse = Named(uses.Get("usedBy")!, "guid", matGuid);
            Assert.True((matUse != null) && HasEdge(matUse!, "references"));
            JsonValue? sceneUse = Named(uses.Get("usedBy")!, "guid", sceneGuid);
            Assert.True((sceneUse != null) && HasEdge(sceneUse!, "scene-resource"));
            Assert.Equal(0, uses.Get("projectSettingsUses")!.Count);

            // The project settings edge: the default scene.
            session.Project.Settings.DefaultSceneId = Guid.Parse(sceneGuid);
            JsonValue sceneUses = CallOk(server, "asset_uses", With(Obj(), "guid", sceneGuid));
            Assert.Equal(0, sceneUses.Get("useCount")!.AsInt());
            Assert.True((sceneUses.Get("projectSettingsUses")!.Count == 1)
                && (sceneUses.Get("projectSettingsUses")!.At(0)!.AsString() == "defaultSceneId"));

            // Nothing uses the material: empty, honestly.
            Assert.Equal(0,
                CallOk(server, "asset_uses", With(Obj(), "guid", matGuid)).Get("useCount")!
                    .AsInt());

            // The refusals carry reasons.
            Assert.Contains("invalid guid",
                CallErr(server, "asset_uses", With(Obj(), "guid", "not-a-guid")));
            Assert.Contains("asset_list", CallErr(server, "asset_uses",
                With(Obj(), "guid", "00000000-0000-0000-0000-000000000001")));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ProjectHealthFindsWhatBrokeAndHealing()
    {
        string dir = Scratch("mcp_health_project");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());

            // The sound cue's builder, which warns.
            AudioPipelineAsLoaded.AddTo(builders, null, null);
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            ProjectHealthTool.Register(server, session, builders);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Health"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Group root = session.Project!.SourceDb.RootGroup;

            // An empty project is sound.
            JsonValue clean = CallOk(server, "project_health", Obj());
            Assert.True(clean.Get("sound")!.AsBool() && (clean.Get("dirty")!.AsInt() == 0)
                && (clean.Get("danglingRefs")!.Count == 0));

            // Intact references while dirty: still sound.
            Instance tex = root.CreateInstance("stone", typeof(TextureAsset).FullName!)!;
            Assert.True(tex.WriteObject(new TextureAsset()).IsOk);
            Instance mat = root.CreateInstance("wall", typeof(MaterialAsset).FullName!)!;
            WriteMaterial(mat, tex.Id);
            JsonValue intact = CallOk(server, "project_health", Obj());
            Assert.True(intact.Get("sound")!.AsBool() && (intact.Get("dirty")!.AsInt() >= 2)
                && (intact.Get("danglingRefs")!.Count == 0));

            // An empty cue is a WARNING its builder flags, not a break; a cue with a clip is not
            // flagged.
            Instance emptyCue = root.CreateInstance("silence",
                typeof(SoundCueAsset).FullName!)!;
            Assert.True(emptyCue.WriteObject(new SoundCueAsset()).IsOk);
            Instance filledCue = root.CreateInstance("footstep",
                typeof(SoundCueAsset).FullName!)!;
            {
                SoundCueAsset asset = new SoundCueAsset();
                asset.Slots[0].ClipId = tex.Id;
                Assert.True(filledCue.WriteObject(asset).IsOk);
            }

            JsonValue withCues = CallOk(server, "project_health", Obj());
            Assert.True(withCues.Get("sound")!.AsBool());
            Assert.True((withCues.Get("warnings")!.Count == 1)
                && (withCues.Get("warnings")!.At(0)!.Get("name")!.AsString() == "silence"));
            Assert.Contains("no clip",
                withCues.Get("warnings")!.At(0)!.Get("message")!.AsString(),
                StringComparison.Ordinal);

            // Break three things at once: a material referencing a missing texture, a scene
            // component Ref to the same missing guid, and the default scene pointing at it.
            Guid missing = Guid.Parse("00000000-0000-0000-0000-00000000dead");
            Instance badMat = root.CreateInstance("cracked", typeof(MaterialAsset).FullName!)!;
            WriteMaterial(badMat, missing);
            Instance brokenScene = root.CreateInstance("ruin", McpTools.SceneDocument)!;
            WriteSceneWithMesh(brokenScene, missing);
            session.Project.Settings.DefaultSceneId = missing;

            JsonValue broken = CallOk(server, "project_health", Obj());
            Assert.False(broken.Get("sound")!.AsBool());
            Assert.Equal(2, broken.Get("danglingRefs")!.Count);
            bool sawReferences = false;
            bool sawSceneResource = false;
            for (int i = 0; i < broken.Get("danglingRefs")!.Count; i++)
            {
                JsonValue d = broken.Get("danglingRefs")!.At(i)!;
                Assert.Equal(missing.ToString(), d.Get("to")!.AsString());
                sawReferences |= d.Get("edge")!.AsString() == "references";
                sawSceneResource |= d.Get("edge")!.AsString() == "scene-resource";
            }

            Assert.True(sawReferences && sawSceneResource);
            Assert.True((broken.Get("projectSettingsDangling")!.Count == 1)
                && (broken.Get("projectSettingsDangling")!.At(0)!.AsString()
                    == "defaultSceneId"));

            // Healing flips it back.
            session.Project.Settings.DefaultSceneId = Guid.Empty;
            WriteMaterial(badMat, tex.Id);
            WriteSceneWithMesh(brokenScene, tex.Id);
            JsonValue healed = CallOk(server, "project_health", Obj());
            Assert.True(healed.Get("sound")!.AsBool()
                && (healed.Get("danglingRefs")!.Count == 0));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static bool HasEdge(JsonValue use, string kind) => HasString(use.Get("edges")!, kind);

    private static void WriteMaterial(Instance instance, Guid texture)
    {
        MaterialAsset asset = new MaterialAsset();
        asset.Source.TextureSlots.Add("albedo");
        asset.Source.TextureIds.Add(texture);
        Assert.True(instance.WriteObject(asset).IsOk);
    }

    private static void WriteSceneWithMesh(Instance instance, Guid mesh)
    {
        using Scene authored = new Scene("ruin");
        EngineSceneComposition.AddAllSceneManagers(authored);
        EntityHandle e = authored.CreateEntity("wall");
        authored.GetSystem<MeshComponentManager>()!.Add(e).Mesh.SetId(mesh);
        Assert.True(SceneStorage.SaveScene(authored, instance).IsOk);
    }
}
