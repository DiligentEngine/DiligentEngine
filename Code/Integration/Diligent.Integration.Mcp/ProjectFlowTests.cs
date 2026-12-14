using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Engine.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Mcp.Reflection;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The agent shaped project flow, headless, through the tools in the order the guide teaches:
/// create, open, inspect, import, cook, and the project's settings, with no device anywhere.
///
/// THE TWO SCRIPT API CASES ARE GONE with the scripting: they read `script_api` over the
/// pipeline's script surface, and neither the tool nor the surface exists here.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class ProjectFlowTests
{
    [Fact]
    public void AnAgentCreatesOpensAndInspectsAProject()
    {
        string dir = Scratch("mcp_fixture_project");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ReflectionTools.Register(server);
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);

            // The surface an agent lists before guessing.
            JsonValue listed = Ask(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
            Assert.True(listed.Get("result")!.Get("tools")!.Count >= 5);

            JsonValue created = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Fixture"));
            Assert.True(created.Get("created")!.AsBool());
            JsonValue opened = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.Equal("Fixture", opened.Get("name")!.AsString());
            JsonValue info = CallOk(server, "project_info", Obj());
            Assert.Equal("Fixture", info.Get("name")!.AsString());
            Assert.NotEqual(string.Empty, info.Get("directory")!.AsString());
            Assert.NotEqual(string.Empty, info.Get("sourcesRoot")!.AsString());

            // The settings group as the Project Settings dialog's tabs: every setting in one
            // category, General first.
            JsonValue? categories = info.Get("settingCategories");
            Assert.True((categories != null) && (categories!.Count > 1));
            Assert.Equal("General", categories!.KeyAt(0).ToString());
            int grouped = 0;
            bool levelsOnQuality = false;
            for (int i = 0; i < categories.Count; i++)
            {
                string category = categories.KeyAt(i).ToString();
                JsonValue names = categories.Get(category)!;
                grouped += names.Count;
                for (int n = 0; n < names.Count; n++)
                {
                    levelsOnQuality |= (category == "Quality")
                        && (names.At(n)!.AsString() == "qualityLevelIds");
                }
            }

            Assert.Equal(info.Get("settings")!.Count, grouped);
            Assert.True(levelsOnQuality);
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir, "Project.xml")));

            // A second create at the same place is a tool error with real text, not a fault.
            Assert.Contains("could not create", CallErr(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Again")));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// project_create seeds the editor's starter content: Snowline, made over MCP, had no default
    /// UI font, so its exported game showed no text (the engine's built-in font is not in a dist).
    [Fact]
    public void ProjectCreateSeedsTheDefaultUiFontTheSkyAndThePrimitives()
    {
        string dir = Scratch("mcp_seeded_project");
        try
        {
            string dataRoot = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, dataRoot);
            PipelineRegistration.RegisterPipelineTypes();

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner, dataRoot);
            JsonValue created = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Seeded"));
            Assert.True(created.Get("seeded")!.AsBool());

            owner.Close(session);

            using EditorProject project = EditorProject.Open(dir)!;
            Assert.NotNull(project);
            Guid font = project.Settings.DefaultUiFontId;
            Assert.True(font != Guid.Empty, "a default UI font");
            Instance? fontInstance = project.SourceDb.GetInstance(font);
            Assert.NotNull(fontInstance);
            Diligent.Fonts.Pipeline.FontAsset? asset = fontInstance!.ReadObject()
                as Diligent.Fonts.Pipeline.FontAsset;
            Assert.NotNull(asset);
            Assert.Equal("Roboto", asset!.Family);
            Assert.Equal(Diligent.Fonts.Pipeline.FontBakeMode.DistanceField, asset.Mode);
            Group root = project.SourceDb.RootGroup;
            Assert.NotNull(root.GetGroup("Environment"));
            Assert.NotNull(root.GetGroup("Environment")!.GetInstance("Sky"));

            // Each in its group's folder.
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Sources/Environment/kloofendal_48d_partly_cloudy_puresky_1k.hdr")));
            Assert.False(FileExists(Diligent.Core.IO.Path.Join(dir, "Sources/BlueSky.hdr")),
                "the large one no more");

            // Every primitive, not only the first three.
            Group? meshes = root.GetGroup("Meshes");
            Assert.NotNull(meshes);
            foreach (string name in (string[])["Cube", "Sphere", "Plane", "Cylinder", "Cone",
                "Torus"])
            {
                Assert.True(meshes!.GetInstance(name) != null, name);
            }

            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Sources/Fonts/Roboto-Regular.ttf")));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ProjectInfoBeforeAnyProjectIsOpenIsAToolError()
    {
        McpServer server = new McpServer();

        // The suite's scratch folder, as a host allows its own.
        AllowScratch(server);
        ProjectSession session = new ProjectSession();
        ProjectOwner owner = new ProjectOwner();
        ProjectOpenTools.Register(server, session, owner);
        ProjectInfoTool.Register(server, session);
        Assert.Contains("project_open", CallErr(server, "project_info", Obj()));
    }

    [Fact]
    public void AssetListAndInfoReadTheOpenProjectsDatabase()
    {
        string dir = Scratch("mcp_asset_project");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            AssetTools.Register(server, session);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Assets"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Assert.Equal(0, CallOk(server, "asset_list", Obj()).Get("count")!.AsInt());

            // Seeded straight into the source database, read back through the tools.
            Guid id = Guid.Parse("12345678-1234-1234-1234-1234567890ab");
            _ = session.Project!.SourceDb.RootGroup.CreateGroup("art")!
                .CreateInstanceWithId(id, "hero", "Diligent.Textures.Pipeline.TextureAsset");
            JsonValue list = CallOk(server, "asset_list", Obj());
            Assert.Equal(1, list.Get("count")!.AsInt());
            JsonValue first = list.Get("assets")!.At(0)!;
            Assert.Equal("hero", first.Get("name")!.AsString());
            Assert.Equal("Diligent.Textures.Pipeline.TextureAsset",
                first.Get("type")!.AsString());
            Assert.Equal("art", first.Get("group")!.AsString());
            JsonValue seen = CallOk(server, "asset_info",
                With(Obj(), "guid", "12345678-1234-1234-1234-1234567890ab"));
            Assert.Equal("hero", seen.Get("name")!.AsString());
            Assert.Equal("art", seen.Get("group")!.AsString());

            // A well formed but absent guid, and a malformed one, are tool errors with text.
            Assert.Contains("no asset", CallErr(server, "asset_info",
                With(Obj(), "guid", "00000000-0000-0000-0000-000000000000")));
            Assert.Contains("invalid guid",
                CallErr(server, "asset_info", With(Obj(), "guid", "not-a-guid")));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A REAL SOURCE ON DISK imported and cooked, where the Beef imported an AngelScript class:
    /// the scripting is dropped, so this is a texture, and the half of the Beef's case about a
    /// script landing in the project's Code/ folder went with it (nothing here is code yet: the
    /// behaviour class cook is the greenfield Editor.Behavior row).
    [Fact]
    public void AnAgentImportsAndCooksASource()
    {
        string dir = Scratch("mcp_write_project");
        string sourcePath = Diligent.Core.IO.Path.Join(CurrentDirectory,
            "mcp_write_pixel.png");
        try
        {
            // The host assembles the registries once, from the composition root.
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            AssetTools.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetWriteTools.Register(server, session, importers, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Write"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Assert.True(WriteFile(sourcePath, OnePixelPng()).IsOk);

            JsonValue imported = CallOk(server, "asset_import",
                With(With(With(Obj(), "source", sourcePath), "importer", "Texture"), "group",
                    "art"));
            Assert.Equal("Diligent.Textures.Pipeline.TextureAsset",
                imported.Get("type")!.AsString());
            Assert.Equal("mcp_write_pixel", imported.Get("name")!.AsString());
            Assert.Equal("Texture", imported.Get("importer")!.AsString());
            Assert.Equal("Diligent.Textures.Pipeline",
                imported.Get("typeNamespace")!.AsString());
            foreach (string timing in (string[])["deferredWrites", "prepareMs", "mainMs",
                "flushMs"])
            {
                Assert.True(imported.Get(timing) != null, $"the result reports {timing}");
            }

            string guid = imported.Get("guid")!.AsString();
            JsonValue list = CallOk(server, "asset_list", Obj());
            Assert.Equal(1, list.Get("count")!.AsInt());
            Assert.Equal("art", list.Get("assets")!.At(0)!.Get("group")!.AsString());

            // Not code: it lands under Sources/, in its group's folder, with its envelope beside
            // the content.
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Sources/art/mcp_write_pixel.png")));
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Content/art/mcp_write_pixel.xasset")), "the source envelope");

            JsonValue cooked = CallOk(server, "asset_cook", Obj());
            Assert.Equal(1, cooked.Get("planned")!.AsInt());
            Assert.Equal(1, cooked.Get("cooked")!.AsInt());
            Assert.Equal(0, cooked.Get("failed")!.AsInt());
            Assert.True(FileExists(Diligent.Core.IO.Path.Join(dir,
                "Cooked/art/mcp_write_pixel.rasset")), "the product");

            // The product answers in the cooked database by the source's guid.
            Assert.Equal(guid, CallOk(server, "asset_info",
                With(With(Obj(), "guid", guid), "database", "cooked")).Get("guid")!.AsString());

            // A second cook finds nothing to do.
            JsonValue again = CallOk(server, "asset_cook", Obj());
            Assert.Equal(0, again.Get("planned")!.AsInt());
            Assert.Equal(1, again.Get("upToDate")!.AsInt());

            owner.Close(session);
        }
        finally
        {
            _ = DeleteFile(sourcePath);
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// The importer disambiguation ruling: .png is claimed by three importers; the first is the
    /// default and the result names the others, a hint picks one, a bad hint lists them.
    [Fact]
    public void AnAmbiguousExtensionNamesItsClaimantsAndAHintChooses()
    {
        string dir = Scratch("mcp_import_hint_project");
        string sourcePath = Diligent.Core.IO.Path.Join(CurrentDirectory,
            "mcp_hint_pixel.png");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetWriteTools.Register(server, session, importers, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Hint"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            Assert.True(WriteFile(sourcePath, OnePixelPng()).IsOk);

            JsonValue unhinted = CallOk(server, "asset_import",
                With(Obj(), "source", sourcePath));
            JsonValue? alternatives = unhinted.Get("alsoClaimableBy");
            Assert.True(alternatives != null, "the alternatives are named");
            Assert.True(alternatives!.Count >= 1);
            string chosen = alternatives.At(0)!.AsString();
            Assert.NotEqual(unhinted.Get("importer")!.AsString(), chosen);

            JsonValue hinted = CallOk(server, "asset_import",
                With(With(With(Obj(), "source", sourcePath), "importer", chosen), "group",
                    "hinted"));
            Assert.Equal(chosen, hinted.Get("importer")!.AsString());

            string bad = CallErr(server, "asset_import",
                With(With(Obj(), "source", sourcePath), "importer", "Nonsense"));
            Assert.Contains("claimants are", bad);
            Assert.Contains(chosen, bad);

            owner.Close(session);
        }
        finally
        {
            _ = DeleteFile(sourcePath);
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void AnAgentCreatesAssetsThatCook()
    {
        string dir = Scratch("mcp_create_project");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);
            PipelineRegistration.RegisterAllCreators(creators);

            // The sound cue's creator, as with the plugin enabled.
            AudioPipelineAsLoaded.AddTo(builders, importers, creators);

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            AssetTools.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetWriteTools.Register(server, session, importers, operations);
            AssetCreateTools.Register(server, session, creators, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Create"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            JsonValue listed = CallOk(server, "asset_creators", Obj());
            Assert.Equal(creators.Count, listed.Get("count")!.AsInt());
            JsonValue? inputMap = Named(listed.Get("creators")!, "label", "Input Map");
            Assert.True((inputMap != null)
                && inputMap!.Get("type")!.AsString().EndsWith("InputMapAsset",
                    StringComparison.Ordinal));
            Assert.Equal("Materials", Named(listed.Get("creators")!, "label", "PBR Material")!
                .Get("defaultGroup")!.AsString());

            // By label, named, in a group made on the way.
            JsonValue controls = CallOk(server, "asset_create",
                With(With(With(Obj(), "creator", "Input Map"), "name", "Controls"), "group",
                    "Input"));
            Assert.True((controls.Get("name")!.AsString() == "Controls")
                && (controls.Get("path")!.AsString() == "Input/Controls"));

            // By type, where one creator makes it; the creator's own name.
            JsonValue cue = CallOk(server, "asset_create", With(Obj(), "type",
                typeof(Diligent.Audio.Pipeline.SoundCueAsset).FullName!));
            Assert.Equal("SoundCue", cue.Get("path")!.AsString());

            // A label in any case; no group lands in the creator's folder.
            JsonValue material = CallOk(server, "asset_create",
                With(Obj(), "creator", "pbr material"));
            Assert.Equal("Materials/Material", material.Get("path")!.AsString());

            // Refused: a taken name, an unknown creator, a type two creators make.
            Assert.Contains("already exists", CallErr(server, "asset_create",
                With(With(With(Obj(), "creator", "Input Map"), "name", "Controls"), "group",
                    "Input")));
            Assert.Contains("no creator",
                CallErr(server, "asset_create", With(Obj(), "creator", "Nope")));
            Assert.Contains("no single creator", CallErr(server, "asset_create",
                With(Obj(), "type", typeof(Diligent.Materials.Pipeline.MaterialAsset).FullName!)));

            // What was made cooks.
            JsonValue cooked = CallOk(server, "asset_cook", Obj());
            Assert.Equal(0, cooked.Get("failed")!.AsInt());
            Assert.Equal(3, cooked.Get("cooked")!.AsInt());

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// asset_data_read hands out an asset's envelope; asset_data_write takes an edited one back
    /// only when it loads, as the engine's own reader reads it: an input map gets a Jump binding,
    /// and a foreign guid, a misspelled key and a changed type are each refused with the stored
    /// file untouched.
    [Fact]
    public void AnAgentEditsADataAssetThroughItsEnvelope()
    {
        string dir = Scratch("mcp_asset_data");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllCreators(creators);

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetCreateTools.Register(server, session, creators, operations);
            AssetDataTools.Register(server, session);
            int announced = 0;
            session.OnAssetWritten = id => announced++;
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Data"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            JsonValue made = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Input Map"), "name", "Controls"));
            string guid = made.Get("guid")!.AsString();
            JsonValue read = CallOk(server, "asset_data_read", With(Obj(), "guid", guid));
            string original = read.Get("xml")!.AsString();
            Assert.Contains(
                "<string name=\"typeName\">Diligent.Input.Pipeline.InputMapAsset</string>",
                original);
            int jumpAt = original.IndexOf("<string name=\"name\">Jump</string>",
                StringComparison.Ordinal);
            Assert.True(jumpAt > 0);
            const string EmptyBindings = "<array name=\"bindings\" count=\"0\"/>";
            int bindingsAt = original.IndexOf(EmptyBindings, jumpAt, StringComparison.Ordinal);
            Assert.True(bindingsAt > jumpAt);

            // Jump on Space: the key binding as the input map page writes one.
            string edited = original.Remove(bindingsAt, EmptyBindings.Length)
                .Insert(bindingsAt, $"""
                    <array name="bindings" count="1">
                    <u8 name="source">0</u8>
                    <u32 name="code">{(uint)Diligent.Shell.KeyCode.Space}</u32>
                    <u32 name="modifiers">0</u32>
                    <i32 name="device">-1</i32>
                    <f32 name="deadZone">0.15</f32>
                    <f32 name="scale">1</f32>
                    <bool name="invert">false</bool>
                    <bool name="normalize">true</bool>
                    <u32 name="negX">0</u32>
                    <u32 name="posX">0</u32>
                    <u32 name="negY">0</u32>
                    <u32 name="posY">0</u32>
                    <f32 name="regionX">0</f32>
                    <f32 name="regionY">0</f32>
                    <f32 name="regionW">1</f32>
                    <f32 name="regionH">1</f32>
                    <f32 name="stickRadius">0.15</f32>
                    </array>
                    """);

            Instance stored = session.Project!.SourceDb.GetInstance(Guid.Parse(guid))!;
            string before = Envelope(stored);

            // Refusals: each leaves the stored envelope exactly as it was, and announces nothing.
            {
                string otherGuid = edited.Replace(guid,
                    "00000000-0000-0000-0000-000000000001");
                Assert.Contains("is not this asset's", CallErr(server, "asset_data_write",
                    With(With(Obj(), "guid", guid), "xml", otherGuid)));
                string misspelled = edited.Replace("<u8 name=\"source\">",
                    "<u8 name=\"sauce\">");
                string refused = CallErr(server, "asset_data_write",
                    With(With(Obj(), "guid", guid), "xml", misspelled));
                Assert.Contains("the payload did not read", refused);
                Assert.Contains("no u8 'source' at payload/", refused);
                string retyped = edited.Replace("Diligent.Input.Pipeline.InputMapAsset",
                    "Diligent.Audio.Pipeline.SoundCueAsset");
                Assert.Contains("typeName", CallErr(server, "asset_data_write",
                    With(With(Obj(), "guid", guid), "xml", retyped)));
                Assert.Equal(before, Envelope(stored));
                Assert.Equal(0, announced);
            }

            JsonValue written = CallOk(server, "asset_data_write",
                With(With(Obj(), "guid", guid), "xml", edited));
            Assert.True(written.Get("written")!.AsBool());
            Assert.Equal(1, announced);
            Diligent.Input.Pipeline.InputMapAsset? map = stored.ReadObject()
                as Diligent.Input.Pipeline.InputMapAsset;
            Assert.NotNull(map);
            Diligent.Input.InputAction? jump = null;
            foreach (Diligent.Input.InputAction action in map!.Map.Sets[0].Actions)
            {
                if (action.Name == "Jump")
                {
                    jump = action;
                }
            }

            Assert.True((jump != null) && (jump!.Bindings.Count == 1));
            Assert.Equal((uint)Diligent.Shell.KeyCode.Space, jump!.Bindings[0].Code);
            Assert.Equal(Diligent.Input.BindingSource.Key, jump.Bindings[0].Source);

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// project_settings_set: the settings the Project Settings dialog edits, typed like its
    /// pickers, checked in full first, saved to the manifest, and read back by project_info.
    [Fact]
    public void AnAgentSetsTheProjectsSettings()
    {
        string dir = Scratch("mcp_settings");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllCreators(creators);

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ProjectInfoTool.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetCreateTools.Register(server, session, creators, operations);
            int changed = 0;
            session.OnSettingsChanged = () => changed++;
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Settings"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            string mapId = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Input Map"), "name", "Controls"))
                .Get("guid")!.AsString();
            string sceneId = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Scene"), "name", "Level1"))
                .Get("guid")!.AsString();

            // A scene where an input map goes is refused, and the scene given beside it with it.
            Assert.StartsWith(
                "`defaultInputMapId` takes an asset of type InputMapAsset; 'Level1' is of type",
                CallErr(server, "project_settings_set",
                    With(With(Obj(), "defaultInputMapId", sceneId), "defaultSceneId", sceneId)));
            Assert.Equal(0, changed);
            {
                JsonValue info = CallOk(server, "project_info", Obj());
                Assert.True(info.Get("settings")!.Get("defaultSceneId")!.IsNull,
                    "nothing changed");
                Assert.Equal(0, info.Get("settings")!.Get("guiStyleSheetIds")!.Count);
            }

            // The engine GUI's sheets take the whole list, in order.
            {
                // The GUI's creators name no default group, so the sheets land at the root.
                JsonValue shared = CallOk(server, "asset_create",
                    With(With(Obj(), "creator", "GUI Style Sheet"), "name", "Shared"));
                JsonValue game = CallOk(server, "asset_create",
                    With(With(Obj(), "creator", "GUI Style Sheet"), "name", "Game"));
                JsonValue sheets = JsonValue.MakeArray();
                sheets.Add(JsonValue.MakeString(shared.Get("guid")!.AsString()));
                sheets.Add(JsonValue.MakeString(game.Get("guid")!.AsString()));
                JsonValue arguments = Obj();
                arguments.Set("guiStyleSheetIds", sheets);
                JsonValue set = CallOk(server, "project_settings_set", arguments);
                JsonValue listed = set.Get("settings")!.Get("guiStyleSheetIds")!;
                Assert.True((listed.Count == 2)
                    && (listed.At(0)!.Get("path")!.AsString() == "Shared")
                    && (listed.At(1)!.Get("path")!.AsString() == "Game"));
                Assert.True((session.Project!.Settings.GuiStyleSheetIds.Count == 2)
                    && (changed == 1));
                changed = 0;
            }

            // A name that is no setting is refused with the list, not ignored: the server's
            // refusal of an argument the schema does not declare.
            {
                Assert.StartsWith(
                    "project_settings_set: no argument 'defaultScene' (it takes: name, defaultSceneId, defaultInputMapId,",
                    CallRefusedArgument(server, "project_settings_set",
                        With(With(Obj(), "defaultScene", sceneId), "defaultSceneId", sceneId)));

                // The MSAA count is a quality level's now: no setting of the project's.
                Assert.StartsWith("project_settings_set: no argument 'renderMsaaSamples'",
                    CallRefusedArgument(server, "project_settings_set",
                        With(Obj(), "renderMsaaSamples", 4)));
                Assert.Equal(0, changed);
            }

            JsonValue applied = CallOk(server, "project_settings_set",
                With(With(Obj(), "defaultInputMapId", mapId), "defaultSceneId", sceneId));
            Assert.Equal(1, changed);
            Assert.Equal("Controls",
                applied.Get("settings")!.Get("defaultInputMapId")!.Get("path")!.AsString());
            Assert.Equal("Scenes/Level1",
                applied.Get("settings")!.Get("defaultSceneId")!.Get("path")!.AsString());
            Assert.Null(applied.Get("settings")!.Get("renderMsaaSamples"));
            Assert.Equal("Scenes/Level1", session.Project!.Settings.DefaultScene);

            // Saved: a reopen reads it from the manifest; then "" clears one and leaves the rest.
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.Equal(mapId, CallOk(server, "project_info", Obj()).Get("settings")!
                .Get("defaultInputMapId")!.Get("guid")!.AsString());
            JsonValue cleared = CallOk(server, "project_settings_set",
                With(Obj(), "defaultInputMapId", string.Empty));
            Assert.True(cleared.Get("settings")!.Get("defaultInputMapId")!.IsNull);
            Assert.Equal(sceneId,
                cleared.Get("settings")!.Get("defaultSceneId")!.Get("guid")!.AsString());

            // The display: the render resolution and fit, the window, choices by their cases'
            // names; a bad name or size is refused whole.
            {
                JsonValue display = CallOk(server, "project_settings_set",
                    With(With(With(With(With(Obj(), "renderWidth", 640), "renderHeight", 360),
                        "renderFit", "IntegerScale"), "windowMode", "Borderless"),
                        "windowWidth", 1920));
                JsonValue settings = display.Get("settings")!;
                Assert.True((settings.Get("renderWidth")!.AsInt() == 640)
                    && (settings.Get("renderHeight")!.AsInt() == 360)
                    && (settings.Get("renderFit")!.AsString() == "IntegerScale"));
                Assert.True((settings.Get("windowMode")!.AsString() == "Borderless")
                    && (settings.Get("windowWidth")!.AsInt() == 1920)
                    && (settings.Get("windowHeight")!.AsInt() == 720));
                Assert.True((session.Project!.Settings.RenderFit == FitMode.IntegerScale)
                    && (session.Project.Settings.WindowMode == WindowMode.Borderless));
                Assert.Contains("`windowWidth` takes 1 to 16384",
                    CallErr(server, "project_settings_set",
                        With(With(Obj(), "windowWidth", 0), "renderWidth", 100)));

                // A choice outside its cases is refused by the schema, which lists them.
                Assert.NotNull(CallResponse(server, "project_settings_set",
                    With(With(Obj(), "windowMode", "borderless"), "renderWidth", 100))
                    .Get("error"));

                // The check itself refuses one too, naming the cases, for a caller with no
                // schema.
                {
                    List<FieldInfo> fields = [];
                    SettingFields.Of(typeof(ProjectSettings), fields);
                    List<ReflectedFields.Change> changes = [];
                    StringBuilder error = new StringBuilder();
                    Assert.False(ReflectedFields.Check(With(Obj(), "windowMode", "borderless"),
                        fields, session.Project.SourceDb, changes, error));
                    Assert.Equal("`windowMode` takes Windowed, Fullscreen, Borderless",
                        error.ToString());
                }

                Assert.Equal(640u, session.Project.Settings.RenderWidth);
            }

            // The quality levels: Render Quality assets made by asset_create, listed in an options
            // menu's order, and a default that must be one of them (as the list stands after the
            // call).
            {
                changed = 0;
                string low = CallOk(server, "asset_create",
                    With(With(Obj(), "creator", "Render Quality"), "name", "Low"))
                    .Get("guid")!.AsString();
                string high = CallOk(server, "asset_create",
                    With(With(Obj(), "creator", "Render Quality"), "name", "High"))
                    .Get("guid")!.AsString();

                Assert.StartsWith("`defaultQualityId` must be one of `qualityLevelIds`",
                    CallErr(server, "project_settings_set", Quality([low], high)));
                Assert.StartsWith(
                    "`qualityLevelIds[1]` takes an asset of type RenderQualityAsset",
                    CallErr(server, "project_settings_set",
                        Quality([low, sceneId], string.Empty)));
                Assert.Equal(0, changed);

                JsonValue levels = CallOk(server, "project_settings_set",
                    Quality([low, high], high));
                JsonValue listed = levels.Get("settings")!.Get("qualityLevelIds")!;
                Assert.True((listed.Count == 2)
                    && (listed.At(0)!.Get("guid")!.AsString() == low));
                Assert.Equal(high, levels.Get("settings")!.Get("defaultQualityId")!
                    .Get("guid")!.AsString());
                Assert.Equal(1, changed);

                // Taking the default's level out of the list alone is refused; clearing both is
                // not.
                JsonValue lowOnly = JsonValue.MakeArray();
                lowOnly.Add(JsonValue.MakeString(low));
                JsonValue alone = Obj();
                alone.Set("qualityLevelIds", lowOnly);
                Assert.StartsWith("`defaultQualityId` must be one of",
                    CallErr(server, "project_settings_set", alone));
                Assert.Equal(2, session.Project!.Settings.QualityLevelIds.Count);
                JsonValue none = CallOk(server, "project_settings_set",
                    Quality([], string.Empty));
                Assert.Equal(0, none.Get("settings")!.Get("qualityLevelIds")!.Count);
                Assert.True(none.Get("settings")!.Get("defaultQualityId")!.IsNull);
            }

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// Every enum an input map stores as a number is one type_info names the cases of: an agent
    /// editing bindings through asset_data_write reads the codes against these.
    [Fact]
    public void TypeInfoNamesEveryInputCode()
    {
        McpServer server = new McpServer();

        // The suite's scratch folder, as a host allows its own.
        AllowScratch(server);

        // The catalogs these codes live in, composed THE WAY A HOST COMPOSES THEM rather than by
        // naming the two: the codes ride on the input domain, and the engine composition root is
        // what a host calls. Naming them here is what hid the gap, since the test passed while
        // no host composed anything.
        EngineComposition.RegisterReflectionCatalogs();
        ReflectionTools.Register(server);
        (string Type, string Namespace, string SomeCase)[] expected =
        [
            ("KeyCode", "Diligent.Shell", "Space"),
            ("MouseButton", "Diligent.Shell", "Left"),
            ("GamepadButton", "Diligent.Shell", "South"),
            ("GamepadAxis", "Diligent.Shell", "LeftX"),
            ("StickCode", "Diligent.Input", "Right"),
            ("MouseAxisCode", "Diligent.Input", "Wheel"),
            ("BindingSource", "Diligent.Input", "Composite2D"),
        ];

        foreach ((string Type, string Namespace, string SomeCase) entry in expected)
        {
            JsonValue info = CallOk(server, "type_info",
                With(With(Obj(), "type", entry.Type), "namespace", entry.Namespace));
            JsonValue? cases = info.Get("enum");
            Assert.True(cases != null, $"{entry.Namespace}.{entry.Type} lists no cases");
            Assert.True(Named(cases!, "name", entry.SomeCase) != null,
                $"{entry.Type} has no case '{entry.SomeCase}'");
        }
    }

    /// THE TOOL SURFACE DESCRIBES THE ENGINE, which is what registering the engine tools has to
    /// leave true and did not: nothing composed the generated catalogs, so a live editor or
    /// headless host answered type_list with an empty array and type_info with "no such type"
    /// about every type in the tree.
    ///
    /// Through EngineTools.Register, the one list both hosts come through, so this is the
    /// surface a connected agent actually gets.
    [Fact]
    public void TheEngineToolsDescribeTheEngineSTypes()
    {
        McpServer server = new McpServer();
        AllowScratch(server);
        ProjectSession session = new ProjectSession();
        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        InlineProjectOperations operations = new InlineProjectOperations(session, builders,
            string.Empty, string.Empty);
        EngineTools.Register(server, session, builders, importers, new AssetCreatorRegistry(),
            new EditorLogBuffer(), new EngineToolPaths(), operations);

        JsonValue listed = CallOk(server, "type_list", Obj());
        JsonValue types = listed.Get("types")!;
        Assert.True(types.Count > 50, $"{types.Count} types described");

        // A spread across the tiers, because each comes a different way: an engine domain's own
        // catalog, a Foundation library a domain answers for, the shell's codes under input, and
        // the pipeline's import options, which no domain owns and the pipeline root registers (the
        // audio import options are the audio plugin's, described while it is enabled).
        (string Type, string Namespace, string Member)[] expected =
        [
            ("CameraComponent", "Diligent.Engine.Render", "Projection"),
            ("GuiCanvasComponent", "Diligent.Engine.GUI", "Document"),
            ("EntityRef", "Diligent.Scenes", "Id"),
            ("ModelImportOptions", "Diligent.ModelImporter", "Scale"),
            ("TextureImportOptions", "Diligent.Textures.Pipeline", "Compression"),
        ];

        foreach ((string Type, string Namespace, string Member) entry in expected)
        {
            JsonValue info = CallOk(server, "type_info",
                With(With(Obj(), "type", entry.Type), "namespace", entry.Namespace));
            JsonValue? properties = info.Get("properties");
            Assert.True(properties != null, $"{entry.Namespace}.{entry.Type} has no properties");
            Assert.True(Named(properties!, "name", entry.Member) != null,
                $"{entry.Type} has no member '{entry.Member}'");
        }
    }

    /// A model imported through the headless host gets its prefab, as in the editor: the host runs
    /// PipelineRegistration.AfterImport after every import. With the prefab option off it gets
    /// none, and the scene option adds a scene.
    [Fact]
    public void AHeadlessModelImportGeneratesItsPrefab()
    {
        string dir = Scratch("mcp_model_prefab");
        try
        {
            string dataRoot = DataRoot.FindDataRoot();
            Assert.NotEqual(string.Empty, dataRoot);
            string duck = Diligent.Core.IO.Path.Join(dataRoot,
                "Samples/Models/Duck/glTF/Duck.gltf");
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, dataRoot);
            PipelineRegistration.RegisterAllImporters(importers);

            McpServer server = new McpServer();

            // The scratch folder and the engine's data (the duck), as a host allows them.
            AllowScratch(server, true);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            AssetTools.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty)
            {
                OnImported = PipelineRegistration.AfterImport,
            };

            AssetWriteTools.Register(server, session, importers, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Models"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            _ = CallOk(server, "asset_import",
                With(With(Obj(), "source", duck), "group", "Plain"));
            Assert.Equal(1, CountOfType(server, ".PrefabDocument"));
            Assert.Equal(0, CountOfType(server, ".SceneDocument"));

            JsonValue noPrefab = With(With(Obj(), "source", duck), "group", "Bare");
            JsonValue options = JsonValue.MakeObject();
            options.Set("Generate prefab", JsonValue.MakeBool(false));
            options.Set("Generate scene", JsonValue.MakeBool(true));
            noPrefab.Set("options", options);
            _ = CallOk(server, "asset_import", noPrefab);
            Assert.Equal(1, CountOfType(server, ".PrefabDocument"));
            Assert.Equal(1, CountOfType(server, ".SceneDocument"));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A path a tool takes is used only inside the folders the host allows: the project it opened
    /// and the folders it named. Elsewhere the call is refused before anything is read or written,
    /// naming what is allowed; a plugin's package stays inside the project. The tools that reach
    /// outside the project say so with openWorldHint.
    [Fact]
    public void APathOutsideTheAllowedFoldersIsRefused()
    {
        string dir = Scratch("mcp_path_policy");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllImporters(importers);
            McpServer server = new McpServer();
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetWriteTools.Register(server, session, importers, operations);
            ProjectExportTool.Register(server, session, operations);
            PluginTools.Register(server, session);

            // Nothing allowed yet: not even the scratch folder.
            Assert.Contains("outside the folders this host allows",
                CallErr(server, "project_create",
                    With(With(Obj(), "directory", dir), "name", "Policy")));
            Assert.False(DirectoryExists(dir), "nothing was created");

            AllowScratch(server);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Policy"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.Equal(Diligent.Core.IO.Path.NormalizeLexically(dir), server.Paths.Project);

            string refused = CallErr(server, "asset_import",
                With(Obj(), "source", "/mcp_outside_folder/rock.png"));
            Assert.Contains("'/mcp_outside_folder/rock.png' is outside", refused);
            Assert.Contains("--allow-path", refused);
            Assert.Contains("is outside the folders this host allows",
                CallErr(server, "project_export",
                    With(Obj(), "out", "/mcp_outside_folder/Dist")));
            Assert.Contains("'../Elsewhere' is not a path inside the project",
                CallErr(server, "plugin_enable",
                    With(With(Obj(), "id", "game"), "path", "../Elsewhere")));
            Assert.Null(session.Project!.Settings.FindPlugin("game"));

            JsonValue listed = Ask(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
            JsonValue tools = listed.Get("result")!.Get("tools")!;
            foreach (string name in (string[])["project_create", "project_open", "asset_import",
                "project_export"])
            {
                JsonValue? tool = Named(tools, "name", name);
                Assert.True((tool != null)
                    && tool!.Get("annotations")!.Get("openWorldHint")!.AsBool(),
                    $"{name} says it reaches outside the project");
            }

            Assert.False(Named(tools, "name", "asset_cook")!.Get("annotations")!
                .Get("openWorldHint")!.AsBool());

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A project lists folders outside it for its tools (a game's sources beside it). Opened by an
    /// agent through the headless host, which has no one to ask, it reaches only those the user
    /// approved in the editor, and says which it does not.
    [Fact]
    public void ProjectOpenReachesTheMcpFoldersTheUserApprovedAndNamesTheRest()
    {
        string answersDir = Scratch("mcp_open_folders_answers");
        string dir = Scratch("mcp_open_folders_project");
        try
        {
            Assert.True(CreateDirectory(answersDir));
            Assert.True(EditorProject.Create(dir, "Folders").IsOk);
            List<string> listed = [];
            {
                using EditorProject project = EditorProject.Open(dir)!;
                Assert.NotNull(project);
                project.Settings.McpFolders.Add("../mcp_open_folders_game");
                project.Settings.McpFolders.Add("../mcp_open_folders_art");
                Assert.True(project.SaveSettings().IsOk);
                McpFolders.Resolve(project.Directory, project.Settings, listed);
                Diligent.Settings.Settings store = new Diligent.Settings.Settings();
                string projectKey = McpFolders.ProjectKey(project.Directory);
                store.Section<McpFolderAnswers>().Record(projectKey, listed[0], true);
                Assert.True(McpFolders.Save(new NativeFileSystem(answersDir), store).IsOk);
            }

            Assert.Equal(2, listed.Count);

            McpServer server = new McpServer();

            // The project alone: the folders beside it are the answers' to give.
            server.Paths.AddFolder(dir);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner, string.Empty, answersDir);
            JsonValue opened = CallOk(server, "project_open", With(Obj(), "directory", dir));
            Assert.Equal(1, opened.Get("mcpFolders")!.Count);
            Assert.Equal(listed[0], opened.Get("mcpFolders")!.At(0)!.AsString());
            Assert.Equal(1, opened.Get("mcpFoldersNotApproved")!.Count);
            Assert.Equal(listed[1], opened.Get("mcpFoldersNotApproved")!.At(0)!.AsString());
            Assert.True(server.Paths.Check(
                Diligent.Core.IO.Path.Join(listed[0], "generated/Hud.xml"), out _,
                out string refusal), refusal);
            Assert.False(server.Paths.Check(
                Diligent.Core.IO.Path.Join(listed[1], "Rock.glb"), out _, out _));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
            _ = RemoveDirectoryRecursive(answersDir);
        }
    }

    private static JsonValue Quality(string[] ids, string startsAt)
    {
        JsonValue list = JsonValue.MakeArray();
        foreach (string id in ids)
        {
            list.Add(JsonValue.MakeString(id));
        }

        JsonValue arguments = Obj();
        arguments.Set("qualityLevelIds", list);
        arguments.Set("defaultQualityId", JsonValue.MakeString(startsAt));
        return arguments;
    }

    private static int CountOfType(McpServer server, string suffix)
    {
        JsonValue listed = CallOk(server, "asset_list", Obj());
        int count = 0;
        JsonValue assets = listed.Get("assets")!;
        for (int i = 0; i < assets.Count; i++)
        {
            if (assets.At(i)!.Get("type")!.AsString().EndsWith(suffix,
                StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    private static string Envelope(Instance instance)
    {
        Diligent.Core.IO.IStream? envelope = instance.OpenEnvelope();
        Assert.NotNull(envelope);
        Assert.True(McpTools.ReadAllText(envelope!, out string text));
        return text;
    }

    /// A 1x1 PNG, the smallest valid one.
    private static byte[] OnePixelPng() =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48,
        0x44, 0x52, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00,
        0x00, 0x90, 0x77, 0x53, 0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41, 0x54, 0x08,
        0xD7, 0x63, 0xF8, 0xCF, 0xC0, 0x00, 0x00, 0x03, 0x01, 0x01, 0x00, 0x18, 0xDD, 0x8D,
        0xB0, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];
}
