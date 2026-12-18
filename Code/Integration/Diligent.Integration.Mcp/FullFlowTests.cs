using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Physics.Pipeline;
using Diligent.ModelImporter;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Diligent.VG.Pipeline;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// ONE sequence through the tools in the order the guide teaches: create, open, import a real
/// source, cook it clean, write a scene from a real save, validate it by guid, and read the
/// project as sound with nothing dirty and nothing failed.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class FullFlowTests
{
    [Fact]
    public void TheFullAgentFlow()
    {
        string dir = Scratch("mcp_full_project");

        // A REAL SOURCE A VECTOR IMAGE, where the Beef imported a script starter: the scripting
        // is dropped, and this is still a file on disk routed by its extension, imported and
        // cooked.
        string sourcePath = Diligent.Core.IO.Path.Join(CurrentDirectory,
            "mcp_full_starter.svg");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);

            // The flow runs over the SHARED engine surface (what every host serves) plus the
            // stdio host's project_create and project_open.
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            EditorLogBuffer logBuffer = new EditorLogBuffer();
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            EngineTools.Register(server, session, builders, importers,
                new AssetCreatorRegistry(), logBuffer, new EngineToolPaths(), operations);
            ProjectOpenTools.Register(server, session, owner);

            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Full"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            const string Svg = """
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 16">
                  <rect x="2" y="2" width="12" height="12" fill="#3a7"/>
                </svg>
                """;
            Assert.True(WriteFile(sourcePath, System.Text.Encoding.UTF8.GetBytes(Svg)).IsOk);
            JsonValue imported = CallOk(server, "asset_import",
                With(With(Obj(), "source", sourcePath), "group", "art"));
            Assert.Equal(typeof(VectorImageAsset).FullName, imported.Get("type")!.AsString());

            JsonValue cooked = CallOk(server, "asset_cook", Obj());
            Assert.True(cooked.Get("cooked")!.AsInt() >= 1);
            Assert.Equal(0, cooked.Get("failed")!.AsInt());

            // A scene from a real save, written through the tool and validated by guid.
            string xml;
            {
                using Scene authored = new Scene("hub");
                EngineSceneComposition.AddAllSceneManagers(authored);
                EntityHandle root = authored.CreateEntity("root");
                authored.SetParent(authored.CreateEntity("child"), root);
                Instance seed = session.Project!.SourceDb.RootGroup.CreateInstance("seed",
                    McpTools.SceneDocument)!;
                Assert.True(SceneStorage.SaveScene(authored, seed).IsOk);
                Assert.True(McpTools.ReadSceneStream(seed, out xml));
                Assert.True(session.Project.SourceDb.DeleteInstance(seed.Id).IsOk);
            }

            JsonValue written = CallOk(server, "scene_write",
                With(With(Obj(), "xml", xml), "name", "hub"));
            JsonValue valid = CallOk(server, "scene_validate",
                With(Obj(), "guid", written.Get("guid")!.AsString()));
            Assert.True(valid.Get("valid")!.AsBool());
            Assert.Equal("full", valid.Get("componentValidation")!.AsString());

            JsonValue health = CallOk(server, "project_health", Obj());
            Assert.True(health.Get("sound")!.AsBool());
            Assert.Equal(0, health.Get("dirty")!.AsInt());
            Assert.Equal(0, health.Get("failedCooks")!.AsInt());

            owner.Close(session);
        }
        finally
        {
            _ = DeleteFile(sourcePath);
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// EngineTools registers exactly EngineToolCount tools: the surface every host serves, and
    /// only that.
    [Fact]
    public void EngineToolsRegistersExactlyTheSharedSurface()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry builders = new BuilderRegistry();
        ImporterRegistry importers = new ImporterRegistry();
        EditorLogBuffer logBuffer = new EditorLogBuffer();
        ProjectSession session = new ProjectSession();

        McpServer server = new McpServer();

        // The suite's scratch folder, as a host allows its own.
        AllowScratch(server);
        InlineProjectOperations operations = new InlineProjectOperations(session, builders,
            string.Empty);
        EngineTools.Register(server, session, builders, importers, new AssetCreatorRegistry(),
            logBuffer, new EngineToolPaths(), operations);
        Assert.Equal(EngineTools.EngineToolCount, server.ToolCount);

        JsonValue listed = Ask(server, """{"jsonrpc":"2.0","id":1,"method":"tools/list"}""");
        JsonValue tools = listed.Get("result")!.Get("tools")!;

        // Spot checks across the families the root gathers ... (THE SCRIPT TOOLS ARE GONE with
        // the scripting; `behavior_list` is what stands in their place.)
        Assert.NotNull(Named(tools, "name", "type_list"));
        Assert.NotNull(Named(tools, "name", "behavior_list"));
        Assert.NotNull(Named(tools, "name", "project_info"));
        Assert.NotNull(Named(tools, "name", "asset_cook"));
        Assert.NotNull(Named(tools, "name", "scene_write"));
        Assert.NotNull(Named(tools, "name", "project_export"));
        Assert.NotNull(Named(tools, "name", "export_presets"));
        Assert.NotNull(Named(tools, "name", "export_preset_set"));
        Assert.NotNull(Named(tools, "name", "asset_delete"));
        Assert.NotNull(Named(tools, "name", "asset_rename"));
        Assert.NotNull(Named(tools, "name", "known_issues"));

        // ... and what a HOST adds itself: never part of the shared surface.
        Assert.Null(Named(tools, "name", "project_open"));
        Assert.Null(Named(tools, "name", "project_create"));
        Assert.Null(Named(tools, "name", "host_info"));
    }

    /// LocateShippingDocs walks up to the checkout layout, accepts the distribution layout, and
    /// leaves a miss empty.
    [Fact]
    public void LocateShippingDocsFindsTheCheckoutAndTheDistribution()
    {
        _ = RemoveDirectoryRecursive("mcp_docs_checkout");
        _ = RemoveDirectoryRecursive("mcp_docs_dist");
        try
        {
            foreach (string d in (string[])["mcp_docs_checkout", "mcp_docs_checkout/Documentation",
                "mcp_docs_checkout/Documentation/Shipping", "mcp_docs_checkout/Bin",
                "mcp_docs_checkout/Bin/Debug", "mcp_docs_dist", "mcp_docs_dist/tool"])
            {
                _ = CreateDirectory(d);
            }

            Write("mcp_docs_checkout/Documentation/Shipping/KnownIssues.md", "# known");
            Write("mcp_docs_checkout/Documentation/Shipping/McpGuide.md", "# guide");
            Write("mcp_docs_dist/KnownIssues.md", "# staged");

            // The engine checkout: the executable sits under Bin, the docs two levels up.
            {
                EngineToolPaths paths = new EngineToolPaths();
                paths.LocateShippingDocs(["mcp_docs_checkout/Bin/Debug"]);
                Assert.Equal("mcp_docs_checkout/Documentation/Shipping", paths.ShippingDocsDir);
                Assert.Equal("mcp_docs_checkout/Documentation/Shipping/KnownIssues.md",
                    paths.KnownIssues);
            }

            // A distribution: KnownIssues.md staged beside the tool, no docs directory at all.
            {
                EngineToolPaths paths = new EngineToolPaths();
                paths.LocateShippingDocs(["mcp_docs_dist/tool"]);
                Assert.Equal("mcp_docs_dist/KnownIssues.md", paths.KnownIssues);
                Assert.Equal(string.Empty, paths.ShippingDocsDir);
            }

            // A later start fills what an earlier one could not.
            {
                EngineToolPaths paths = new EngineToolPaths();
                paths.LocateShippingDocs(["mcp_docs_dist/tool", "mcp_docs_checkout/Bin/Debug"]);

                // The first hit stands.
                Assert.Equal("mcp_docs_dist/KnownIssues.md", paths.KnownIssues);
                Assert.Equal("mcp_docs_checkout/Documentation/Shipping", paths.ShippingDocsDir);
            }

            // Nowhere: both fields stay empty and nothing is invented.
            {
                EngineToolPaths paths = new EngineToolPaths();
                paths.LocateShippingDocs(["mcp_docs_nowhere/q"]);
                Assert.Equal(string.Empty, paths.KnownIssues);
                Assert.Equal(string.Empty, paths.ShippingDocsDir);
            }
        }
        finally
        {
            _ = RemoveDirectoryRecursive("mcp_docs_checkout");
            _ = RemoveDirectoryRecursive("mcp_docs_dist");
        }
    }

    /// The write tools ride a host's operations: not finished until the host says so, then the
    /// shared result shape; a refusal is the tool's error.
    [Fact]
    public void TheWriteToolsRideAHostsOperations()
    {
        string dir = Scratch("mcp_slow_project");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllImporters(importers);

            // Physics' part of a model import, which its plugin's Pipeline part adds as a tool
            // loads it: the collision option below is that part's.
            PhysicsModelContributors.Register();

            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            SlowOperations slow = new SlowOperations();
            ProjectOpenTools.Register(server, session, owner);
            AssetWriteTools.Register(server, session, importers, slow);
            ProjectExportTool.Register(server, session, slow);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Slow"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // asset_cook: two not yet re-entries with the SAME line, then the counts.
            string cook = ToolCallLine("asset_cook", """{"force":true}""");
            Assert.Equal(LineState.NotFinished, server.HandleLine(cook, out _));
            Assert.Equal(LineState.NotFinished, server.HandleLine(cook, out _));
            {
                JsonValue result = Answered(server, cook).Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false);
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal(7, payload.Get("planned")!.AsInt());
            }

            Assert.Equal(3, slow.CookEntries);

            // asset_import: the routing refusal never reaches the operations; a routed file does.
            Assert.True(Answered(server,
                ToolCallLine("asset_import", """{"source":"nothing.zzz"}"""))
                .Get("result")!.Get("isError")!.AsBool());
            Assert.Equal(0, slow.ImportEntries);

            // A vector image: the tool's routing is under test.
            string import = ToolCallLine("asset_import", """{"source":"Mover.svg"}""");
            Assert.Equal(LineState.NotFinished, server.HandleLine(import, out _));
            Assert.Equal(LineState.NotFinished, server.HandleLine(import, out _));
            {
                JsonValue result = Answered(server, import).Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false);
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal("Mover", payload.Get("name")!.AsString());
                Assert.False(payload.Has("options"),
                    "the vector image importer has no options");
            }

            Assert.False(slow.SawModelOptions);

            // The importer's options: the dialog's toggles by label, case and spaces ignored; the
            // rest keep their defaults, and the result lists them all.
            {
                JsonValue result = Answered(server, ToolCallLine("asset_import",
                    """{"source":"Hero.gltf","options":{"generateCollision":true}}"""))
                    .Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false,
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.True(payload.Get("options")!.Get("Generate collision")!.AsBool());
                Assert.True(payload.Get("options")!.Get("Generate prefab")!.AsBool(),
                    "a default kept");
                Assert.True(slow.SawModelOptions && slow.SawCollision && slow.SawPrefab);
            }

            {
                string text = Answered(server, ToolCallLine("asset_import",
                    """{"source":"Hero.gltf","options":{"wings":true}}"""))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString();
                Assert.StartsWith(
                    "the Model importer has no option 'wings'; its options are: Scale, Up axis, Textures, Materials",
                    text);
                Assert.EndsWith("its options are: none", Answered(server,
                    ToolCallLine("asset_import", """{"source":"Mover.svg","options":{"x":true}}"""))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());
            }

            // A texture's usage brings its colour space; a colour space asked for as well is kept
            // as asked.
            {
                JsonValue result = Answered(server, ToolCallLine("asset_import",
                    """{"source":"wall.png","importer":"Texture","options":{"Usage":"Mask"}}"""))
                    .Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false,
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal("Mask", payload.Get("options")!.Get("Usage")!.AsString());
                Assert.Equal("Linear", payload.Get("options")!.Get("Colour space")!.AsString());
            }

            {
                JsonValue result = Answered(server, ToolCallLine("asset_import",
                    """{"source":"wall.png","importer":"Texture","options":{"Usage":"Mask","Colour space":"Srgb"}}"""))
                    .Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false,
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal("Srgb", payload.Get("options")!.Get("Colour space")!.AsString());
            }

            // A number, and a choice by its case's name; the result lists them so.
            {
                JsonValue result = Answered(server, ToolCallLine("asset_import",
                    """{"source":"Hero.gltf","options":{"Scale":0.01,"up axis":"Z"}}"""))
                    .Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false,
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.True(System.Math.Abs(payload.Get("options")!.Get("Scale")!.AsNumber() - 0.01)
                    < 1e-6);
                Assert.Equal("Z", payload.Get("options")!.Get("Up axis")!.AsString());
                Assert.True(MathF.Abs(slow.SawScale - 0.01f) < 1e-6f);
                Assert.Equal(ModelUpAxis.Z, slow.SawUpAxis);
            }

            {
                Assert.Equal("option 'Up axis' takes Y, Z", Answered(server,
                    ToolCallLine("asset_import",
                        """{"source":"Hero.gltf","options":{"Up axis":"X"}}"""))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal("option 'Scale' takes a number", Answered(server,
                    ToolCallLine("asset_import",
                        """{"source":"Hero.gltf","options":{"Scale":true}}"""))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());
            }

            // A part's own settings: a clip by its name in the file, a setting by its label; the
            // import gets the clip on its selection with them, and the result lists them.
            {
                string root = DataRoot.FindDataRoot();
                Assert.True(root.Length != 0);
                string copied = Diligent.Core.IO.Path.Join(dir, "Fox.gltf");
                Copy(DataRoot.DataPath(root, "Tests/Models/FoxNested/glTF/Fox.gltf"), copied);
                Copy(DataRoot.DataPath(root, "Tests/Models/FoxNested/glTF/Fox.bin"),
                    Diligent.Core.IO.Path.Join(dir, "Fox.bin"));
                string source = copied.Replace("\\", "/", StringComparison.Ordinal);
                JsonValue result = Answered(server, ToolCallLine("asset_import",
                    "{\"source\":\"" + source + "\",\"parts\":{\"Run\":{\"loop\":true,\"Root travel\":false}}}"))
                    .Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false,
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.True(payload.Get("parts")!.Get("Run")!.Get("Loop")!.AsBool());
                Assert.False(payload.Get("parts")!.Get("Run")!.Get("Root travel")!.AsBool());
                _ = Assert.Single(slow.SawClips);
                Assert.True(slow.SawClips["Run"].Loop);
                Assert.False(slow.SawClips["Run"].Travel);

                Assert.StartsWith("this file has no part 'Jump' with settings; its parts that have them are: ",
                    Answered(server, ToolCallLine("asset_import",
                        "{\"source\":\"" + source + "\",\"parts\":{\"Jump\":{\"Loop\":true}}}"))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.StartsWith("part 'Run' has no setting 'Wings'; its settings are: Loop",
                    Answered(server, ToolCallLine("asset_import",
                        "{\"source\":\"" + source + "\",\"parts\":{\"Run\":{\"Wings\":true}}}"))
                    .Get("result")!.Get("content")!.At(0)!.Get("text")!.AsString());
            }

            // project_export: the preset is resolved by the tool (the synthesized host preset
            // here), the work by the operations.
            string export = ToolCallLine("project_export", "{}");
            Assert.Equal(LineState.NotFinished, server.HandleLine(export, out _));
            Assert.Equal(LineState.NotFinished, server.HandleLine(export, out _));
            {
                JsonValue result = Answered(server, export).Get("result")!;
                Assert.False(result.Get("isError")?.AsBool() ?? false);
                JsonValue payload = JsonValue.Parse(
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
                Assert.Equal(1, payload.Get("filesStaged")!.AsInt());
            }

            Assert.Equal(3, slow.ExportEntries);

            // A refusal from the operations is the tool's error text, at once.
            slow.RefuseCook = true;
            {
                JsonValue result = Answered(server, cook).Get("result")!;
                Assert.True(result.Get("isError")!.AsBool());
                Assert.Equal("a cook is already running (the editor's build lock)",
                    result.Get("content")!.At(0)!.Get("text")!.AsString());
            }

            owner.Close(session);
        }
        finally
        {
            PhysicsModelContributors.Unregister();
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// The stdio host's import is the editor's path run inline: the worker prepare, the placement
    /// with a deferred list, then the flush, each timed, and the bulk lands.
    [Fact]
    public void TheInlineImportRunsTheTwoPhasePath()
    {
        string dir = Scratch("mcp_inline_import");
        try
        {
            Assert.True(EditorProject.Create(dir, "Inline").IsOk);
            using EditorProject project = EditorProject.Open(dir)!;
            Assert.NotNull(project);
            ProjectSession session = new ProjectSession
            {
                Project = project,
            };

            BuilderRegistry builders = new BuilderRegistry();
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            TwoPhaseImporter importer = new TwoPhaseImporter();
            ImportRequest request = new ImportRequest
            {
                Source = "anything.two",
                Importer = importer,
            };

            ImportOutcome outcome = new ImportOutcome();
            StringBuilder error = new StringBuilder();
            Assert.True(operations.Import(new ToolCall(), request, outcome, error)
                == OperationStep.Finished, error.ToString());
            Assert.Equal(1, importer.Prepares);
            Assert.True(importer.SawPrepared, "placement received the worker's payload");
            Assert.Equal(1, outcome.DeferredWrites);
            Assert.Equal("Imported", outcome.Name);
            Assert.Equal("Tests", outcome.TypeNamespace);
            Instance? instance = project.SourceDb.GetInstance(outcome.Id);
            Assert.NotNull(instance);
            Diligent.Core.IO.IStream? bulk = instance!.ReadData("bulk");
            Assert.True(bulk != null, "the deferred write was flushed");
            Assert.Equal(2L, bulk!.Size());
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static void Copy(string from, string to)
    {
        List<byte> bytes = [];
        Assert.True(ReadFile(from, bytes).IsOk, from);
        Assert.True(WriteFile(to, bytes.ToArray()).IsOk, to);
    }

    private static void Write(string path, string text) =>
        Assert.True(WriteFile(path, System.Text.Encoding.UTF8.GetBytes(text)).IsOk);

    private static string ToolCallLine(string tool, string argumentsJson) =>
        $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{{\"name\":\"{tool}\",\"arguments\":{argumentsJson}}}}}";

    /// Handles a line expected to be answered: the parsed response.
    private static JsonValue Answered(McpServer server, string line)
    {
        Assert.Equal(LineState.Answered, server.HandleLine(line, out string reply));
        return JsonValue.Parse(reply);
    }

    /// A host whose operations take several pumps: every step answers not yet until the
    /// configured entry, then the outcome. The shape of the editor's background services, minus
    /// the services.
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(
        "Matches the interface's own annotation; this stand in reads nothing by reflection.")]
    private sealed class SlowOperations : IProjectOperations
    {
        public int AnswerOnEntry { get; } = 3;

        public int CookEntries { get; private set; }

        public int ImportEntries { get; private set; }

        public int ExportEntries { get; private set; }

        public bool RefuseCook { get; set; }

        /// What the last import's model options said, when it had them.
        public bool SawModelOptions { get; private set; }

        public bool SawCollision { get; private set; }

        public bool SawPrefab { get; private set; }

        public float SawScale { get; private set; } = 1.0f;

        /// The clips on the last model import's selection, with their own settings.
        public Dictionary<string, ClipImportSettings> SawClips { get; } = [];

        public ModelUpAxis SawUpAxis { get; private set; } = ModelUpAxis.Y;

        public OperationStep Cook(ToolCall call, bool force, ref CookOutcome outOutcome,
            StringBuilder outError)
        {
            CookEntries++;
            if (RefuseCook)
            {
                _ = outError.Append("a cook is already running (the editor's build lock)");
                return OperationStep.Failed;
            }

            if (CookEntries < AnswerOnEntry)
            {
                return OperationStep.NotYet;
            }

            outOutcome.Planned = force ? 7 : 2;
            outOutcome.Cooked = outOutcome.Planned;
            return OperationStep.Finished;
        }

        public OperationStep Import(ToolCall call, ImportRequest request,
            ImportOutcome outOutcome, StringBuilder outError)
        {
            ImportEntries++;
            if (request.Options is ModelImportOptions model)
            {
                SawModelOptions = true;
                // Physics' setting, beside the model's.
                ImportSetting? collision = model.FindBoolSetting("GenerateCollision");
                SawCollision = (collision != null) && (bool)collision.Value.GetValue()!;
                SawPrefab = model.GeneratePrefab;
                SawScale = model.Scale;
                SawUpAxis = model.UpAxis;
                SawClips.Clear();
                foreach (ImportPlanEntry entry in model.Selection.Entries)
                {
                    if (entry.Settings is ClipImportSettings clip)
                    {
                        SawClips[entry.SourceName] = clip;
                    }
                }
            }

            if (ImportEntries < AnswerOnEntry)
            {
                return OperationStep.NotYet;
            }

            outOutcome.Name = "Mover";
            return OperationStep.Finished;
        }

        public OperationStep Export(ToolCall call, ExportRequest request, ExportResult outResult,
            StringBuilder outError)
        {
            ExportEntries++;
            if (ExportEntries < AnswerOnEntry)
            {
                return OperationStep.NotYet;
            }

            outResult.OutputDirectory = Diligent.Core.IO.Path.Join(request.OutRoot,
                request.Preset!.Name);
            outResult.FilesStaged = 1;
            return OperationStep.Finished;
        }

        public OperationStep Create(ToolCall call, CreateRequest request,
            CreateOutcome outOutcome, StringBuilder outError)
        {
            _ = outError.Append("not used here");
            return OperationStep.Failed;
        }

        public OperationStep Delete(ToolCall call, Guid id, StringBuilder outError)
        {
            _ = outError.Append("not used here");
            return OperationStep.Failed;
        }

        public OperationStep Rename(ToolCall call, Guid id, string name, StringBuilder outError)
        {
            _ = outError.Append("this host renames nothing");
            return OperationStep.Failed;
        }
    }

    /// A two phase importer: the worker "reads" the file into a payload, placement puts the asset
    /// in the group, and one deferred stream write carries the bulk.
    private sealed class TwoPhaseImporter : IFileImporter
    {
        public int Prepares { get; private set; }

        public bool SawPrepared { get; private set; }

        public string Label => "TwoPhase";

        public bool WantsWorkerPrepare => true;

        public bool Accepts(string extension) => extension == "two";

        public object? PrepareOnWorker(string sourcePath)
        {
            Prepares++;
            return new object();
        }

        public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
            ImportOptions? options, object? prepared,
            List<DeferredImportWrite>? deferredWrites)
        {
            SawPrepared = prepared != null;
            Instance instance = group.CreateInstance("Imported", "Tests.Blob")!;
            if (deferredWrites != null)
            {
                DeferredImportWrite write = new DeferredImportWrite
                {
                    Instance = instance,
                    StreamName = "bulk",
                };

                write.Owned.Add(7);
                write.Owned.Add(9);
                deferredWrites.Add(write);
            }

            return Result<Instance>.Ok(instance);
        }
    }
}
