using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Registration;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// export_presets and export_preset_set: a project starts with the synthesized host preset, a new
/// preset is written beside it with only what was given changed, a template this machine lacks is
/// kept and reported as unresolved, and a refusal changes nothing.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class ExportPresetToolsTests
{
    [Fact]
    public void PresetsAreListedCreatedChangedAndRemoved()
    {
        string dir = Scratch("mcp_export_presets");
        try
        {
            McpServer server = new McpServer();

            // The suite's scratch folder, as a host allows its own.
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            ProjectOpenTools.Register(server, session, owner);
            ExportPresetTools.Register(server, session);

            Assert.Contains("project_open", CallErr(server, "export_presets", Obj()));
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Presets"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // No file: the synthesized host preset, and the host template beside it.
            {
                JsonValue listed = CallOk(server, "export_presets", Obj());
                Assert.True(listed.Get("synthesized")!.AsBool());
                Assert.Equal(1, listed.Get("presets")!.Count);
                Assert.Equal(BuildLayout.HostPlatformName,
                    listed.Get("presets")!.At(0)!.Get("platform")!.AsString());
                bool host = false;
                JsonValue templates = listed.Get("templates")!;
                for (int i = 0; i < templates.Count; i++)
                {
                    host |= templates.At(i)!.Get("host")!.AsBool();
                }

                Assert.True(host, "the host template is always there");
            }

            // Refusals leave nothing written.
            Assert.Contains("Linux64", CallErr(server, "export_preset_set",
                With(With(Obj(), "name", "Deck"), "platform", "Amiga")));
            Assert.Contains("16384", CallErr(server, "export_preset_set",
                With(With(Obj(), "name", "Deck"), "renderWidth", 99999)));
            Assert.StartsWith(
                "export_preset_set: no argument 'renderSize' (it takes: name, platform,",
                CallRefusedArgument(server, "export_preset_set",
                    With(With(Obj(), "name", "Deck"), "renderSize", 99)));
            Assert.Contains("Debug, Release, Test", CallErr(server, "export_preset_set",
                With(With(Obj(), "name", "Deck"), "config", "Shipping")));
            Assert.Contains("name", CallErr(server, "export_preset_set",
                With(Obj(), "platform", "Linux64")));
            Assert.Contains("no preset", CallErr(server, "export_preset_set",
                WithBool(With(Obj(), "name", "Deck"), "remove", true)));
            Assert.False(
                FileExists(Diligent.Core.IO.Path.Join(dir, ExportPresetsFile.FileName)),
                "a refusal writes nothing");

            // A new preset: kept beside the synthesized one, its overrides as given, and a
            // template this machine does not have kept but reported unresolved.
            {
                JsonValue args = With(With(With(Obj(), "name", "Deck"), "platform", "Linux64"),
                    "templateId", "assiduousengine-nosuch-release-0.0.0");
                args = WithBool(args, "overridesRender", true);
                args = With(With(With(args, "renderWidth", 1280), "renderHeight", 800),
                    "renderFit", "Letterbox");
                args = With(WithBool(args, "overridesWindow", true), "windowMode", "Fullscreen");
                JsonValue set = CallOk(server, "export_preset_set", args);
                Assert.False(set.Get("synthesized")!.AsBool());
                JsonValue presets = set.Get("presets")!;
                Assert.Equal(2, presets.Count);
                JsonValue? deck = Named(presets, "name", "Deck");
                Assert.NotNull(deck);
                Assert.Equal("assiduousengine-nosuch-release-0.0.0",
                    deck!.Get("templateId")!.AsString());
                Assert.True(deck.Get("template")!.IsNull,
                    "a template this machine lacks does not resolve");
                Assert.Equal(string.Empty, deck.Get("config")!.AsString());
                Assert.True(deck.Get("overridesRender")!.AsBool()
                    && (deck.Get("renderWidth")!.AsInt() == 1280)
                    && (deck.Get("renderHeight")!.AsInt() == 800));
                Assert.True((deck.Get("renderFit")!.AsString() == "Letterbox")
                    && (deck.Get("windowMode")!.AsString() == "Fullscreen"));
                Assert.True(
                    FileExists(Diligent.Core.IO.Path.Join(dir, ExportPresetsFile.FileName)));
            }

            // A change touches only what is given: the render override survives a rename of the
            // output directory, and the file round trips it.
            {
                _ = CallOk(server, "export_preset_set",
                    With(With(Obj(), "name", "Deck"), "outputSubdir", "SteamDeck"));
                JsonValue listed = CallOk(server, "export_presets", Obj());
                JsonValue deck = Named(listed.Get("presets")!, "name", "Deck")!;
                Assert.Equal("SteamDeck", deck.Get("outputSubdir")!.AsString());
                Assert.Equal(1280, deck.Get("renderWidth")!.AsInt());
            }

            // An Android preset has its app's fields, which no other preset shows or takes.
            {
                JsonValue args = With(With(Obj(), "name", "Phone"), "platform", "Android64");
                args = With(With(With(args, "androidApplicationId", "com.studio.presets"),
                    "androidVersionCode", 3), "androidPackaging", "Both");
                JsonValue set = CallOk(server, "export_preset_set", args);
                JsonValue presets = set.Get("presets")!;
                Assert.Equal(3, presets.Count);
                JsonValue phone = Named(presets, "name", "Phone")!;
                Assert.Equal("Android64", phone.Get("platform")!.AsString());
                Assert.Equal("com.studio.presets",
                    phone.Get("androidApplicationId")!.AsString());
                Assert.Equal(3, phone.Get("androidVersionCode")!.AsInt());
                Assert.Equal("Both", phone.Get("androidPackaging")!.AsString());
                Assert.Null(Named(presets, "name", "Deck")!.Get("androidApplicationId"));
            }

            Assert.StartsWith("`androidLabel` is an Android64 preset's alone",
                CallErr(server, "export_preset_set",
                    With(With(Obj(), "name", "Deck"), "androidLabel", "Deck")));
            Assert.StartsWith("`androidApplicationId`: 'presets' is not an application id",
                CallErr(server, "export_preset_set",
                    With(With(Obj(), "name", "Phone"), "androidApplicationId", "presets")));
            _ = CallOk(server, "export_preset_set",
                WithBool(With(Obj(), "name", "Phone"), "remove", true));

            Assert.Contains("only", CallErr(server, "export_preset_set",
                WithBool(With(With(Obj(), "name", "Deck"), "platform", "Win64"), "remove",
                    true)));
            {
                JsonValue removed = CallOk(server, "export_preset_set",
                    WithBool(With(Obj(), "name", "Deck"), "remove", true));
                Assert.Equal(1, removed.Get("presets")!.Count);
                Assert.Null(Named(removed.Get("presets")!, "name", "Deck"));
            }

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A preset's quality level: one of the project's levels, or refused (the export would ship a
    /// level the game's options menu does not know); "" is the project's default.
    [Fact]
    public void APresetsQualityLevelIsOneOfTheProjects()
    {
        string dir = Scratch("mcp_export_preset_quality");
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
            ExportPresetTools.Register(server, session);
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty, string.Empty);
            AssetCreateTools.Register(server, session, creators, operations);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Levels"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            string low = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Render Quality"), "name", "Low"))
                .Get("guid")!.AsString();
            string high = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Render Quality"), "name", "High"))
                .Get("guid")!.AsString();
            {
                JsonValue listed = JsonValue.MakeArray();
                listed.Add(JsonValue.MakeString(low));
                JsonValue arguments = Obj();
                arguments.Set("qualityLevelIds", listed);
                _ = CallOk(server, "project_settings_set", arguments);
            }

            Assert.StartsWith(
                "preset 'Deck' starts at a quality level the project does not list",
                CallErr(server, "export_preset_set",
                    With(With(Obj(), "name", "Deck"), "qualityLevelId", high)));
            Assert.False(
                FileExists(Diligent.Core.IO.Path.Join(dir, ExportPresetsFile.FileName)),
                "a refusal writes nothing");

            JsonValue set = CallOk(server, "export_preset_set",
                With(With(Obj(), "name", "Deck"), "qualityLevelId", low));
            JsonValue? deck = Named(set.Get("presets")!, "name", "Deck");
            Assert.NotNull(deck);
            Assert.Equal(low, deck!.Get("qualityLevelId")!.Get("guid")!.AsString());
            Assert.Equal("Quality/Low", deck.Get("qualityLevelId")!.Get("path")!.AsString());

            // "" is the project's default again.
            JsonValue cleared = CallOk(server, "export_preset_set",
                With(With(Obj(), "name", "Deck"), "qualityLevelId", string.Empty));
            Assert.True(Named(cleared.Get("presets")!, "name", "Deck")!.Get("qualityLevelId")!
                .IsNull);

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static JsonValue WithBool(JsonValue arguments, string key, bool value)
    {
        arguments.Set(key, JsonValue.MakeBool(value));
        return arguments;
    }
}
