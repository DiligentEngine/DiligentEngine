using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Behavior;
using Diligent.Engine.Run;
using Diligent.Input;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Resource;
using Diligent.Runtime;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Dialogue;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Plugins;

/// The dialogue plugin's assets cooked through the standalone MCP host's tools, as an agent or
/// the editor cooks them. A project enables the plugin; its dialogue files each name their cast
/// and dialogue assets. A file that names only what the project has cooks to its compiled
/// conversations, one with an error (a jump to a conversation the other file lacks among them)
/// fails the cook, and File > New's three creators make their assets, a new dialogue file taking
/// the settings' default cast and dialogue assets. The plugin's MCP tools check every file or one
/// without cooking (dialogue_validate) and read one's conversations (dialogue_read).
/// Conversation ids are a file's own: two files may share one, and a jump into another file names
/// it by its dialogue asset.
[Collection("ProcessPlugins")]
public class DialogueCookTests
{
    [Fact]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "An importer's and a plugin's settings are read by reflection; a suite is never trimmed.")]
    public void ADialogueFileCooksToItsConversationsOneWithAnErrorDoesNotAndFileNewMakesTheAssets()
    {
        PluginParts.Link();

        string cwd = System.IO.Directory.GetCurrentDirectory();
        string dir = System.IO.Path.Combine(cwd, "scratch_plugins_dialogue_cook");
        try
        {
            Guid gate = MakeProject(dir, out Guid lane, out Guid castId, out Guid assetsId);

            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            McpPluginServices pluginTools = new McpPluginServices();
            McpServer server = new McpServer();
            server.Paths.AddFolder(cwd);
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner
            {
                PluginRegistries = new PipelineRegistries(builders, importers, creators),
                PluginTools = pluginTools,
            };

            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            AssetWriteTools.Register(server, session, importers, operations);
            AssetCreateTools.Register(server, session, creators, operations);
            ProjectOpenTools.Register(server, session, owner);
            PluginTools.Register(server, session);
            pluginTools.AttachServer(server, session);

            Assert.True(Call(server, "project_open", Arguments("directory", dir),
                out string text), text);
            Assert.True((session.Plugins != null) && session.Plugins.IsLoaded("dialogue"));
            Assert.NotNull(builders.Find(typeof(DialogueAsset)));
            Assert.NotNull(builders.Find(typeof(DialogueCastAsset)));

            // The clean file cooks: its conversation compiled, its texts by line id; the cast
            // cooks too.
            Assert.True(Call(server, "asset_cook", JsonValue.MakeObject(), out text), text);
            Assert.Equal(0, JsonValue.Parse(text).Get("failed")!.AsInt());

            {
                DialogueSource? source = session.Project!.CookedDb!.ReadObject(gate)
                    as DialogueSource;
                Assert.True((source != null) && (source!.Conversations.Count == 1));
                Assert.True(source!.Cast == castId, "the runner loads it for the lines' speakers");
                DialogueConversation conversation = source.Conversations[0];
                Assert.Equal("gate", conversation.Id);
                Assert.Equal(DialogueStepKind.Line, conversation.Steps[0].Kind);
                Assert.Equal(DialogueStepKind.End, conversation.Steps[^1].Kind);
                DialogueStep jump = conversation.Steps[^2];
                Assert.Equal(DialogueStepKind.Jump, jump.Kind);
                Assert.Equal("lane", jump.Name);
                Assert.Equal(lane, jump.Asset);
                bool cue = false;
                foreach (DialogueStep step in conversation.Steps)
                {
                    cue |= (step.Kind == DialogueStepKind.Command) && (step.Name == "cue");
                }

                Assert.True(cue);
                bool nobody = false;
                foreach (DialogueLineText line in source.Lines)
                {
                    nobody |= (line.Id == "nobody") && (line.Text == "Nobody.");
                }

                Assert.True(nobody);
            }

            {
                DialogueSource? source = session.Project!.CookedDb!.ReadObject(lane)
                    as DialogueSource;
                Assert.True((source != null) && (source!.Conversations.Count == 2));
                DialogueStep selfJump = source!.Conversations[0].Steps[1];
                Assert.True((selfJump.Kind == DialogueStepKind.Jump) && (selfJump.File == "lane"));
                Assert.True(selfJump.Asset == Guid.Empty,
                    "a jump into its own file by its own name takes no asset");
            }

            {
                // Loaded, the resource names the cast; an export takes the cast and every
                // dialogue asset but the file itself.
                DialogueResource? resource = new DialogueFactory().Create(null!,
                    session.Project!.CookedDb!.GetInstance(gate)!) as DialogueResource;
                Assert.True((resource != null) && (resource!.Cast == castId));
                DialogueAsset? asset = session.Project.SourceDb.ReadObject(gate) as DialogueAsset;
                Assert.NotNull(asset);
                AssetBuildContext context = new AssetBuildContext
                {
                    SourceDatabase = session.Project.SourceDb,
                    Source = session.Project.SourceDb.GetInstance(gate),
                };

                AssetDependencies deps = new AssetDependencies();
                builders.Find(typeof(DialogueAsset))!.ScanDependencies(asset!, context, deps);
                Assert.Contains(castId, deps.References);
                Assert.Contains(lane, deps.References);
                Assert.DoesNotContain(gate, deps.References);

                // The other file is its text, not a read: two files reading each other would be
                // a cycle.
                Assert.Contains(castId, deps.Reads);
                Assert.Contains(assetsId, deps.Reads);
                Assert.DoesNotContain(lane, deps.Reads);
                Assert.DoesNotContain(gate, deps.Reads);
                bool laneText = false;
                foreach (SourcePath file in deps.Files)
                {
                    laneText |= file.Value == "Dialogue/Lane.dialogue";
                }

                Assert.True(laneText, "the other file's text");
            }

            PlayTheCookedFile(session, gate);

            // A file naming a mood the keeper lacks does not cook, nor one jumping to a
            // conversation the other file lacks.
            _ = AddDialogueFile(session.Project!, "Wrong",
                "conversation wrong\n"
                + "@ keeper angry: Out!\n", castId, assetsId);
            _ = AddDialogueFile(session.Project, "Astray",
                "conversation astray\n"
                + "@ visitor: This way.\n"
                + "jump nowhere in lane\n", castId, assetsId);
            Assert.True(Call(server, "asset_cook", JsonValue.MakeObject(), out text), text);
            Assert.Equal(2, JsonValue.Parse(text).Get("failed")!.AsInt());

            ReadAndSetItsSettings(server, session, out text);
            CheckAndReadTheFiles(server, session, gate, castId, assetsId, out text);
            FileNewMakesTheThreeAssets(server, session, castId, assetsId);

            // The owner lets go: the session cleared, the plugins, then the project, so the
            // scratch folder is removable below.
            owner.Close(session);
            pluginTools.DetachServer(server);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// The levels a conversation names load from the source database into a scratch scene: their
    /// entities' names, each level loaded once; a level that is not there gives none.
    [Fact]
    public void ALevelsEntitiesAreReadFromItsScene()
    {
        string cwd = System.IO.Directory.GetCurrentDirectory();
        string dir = System.IO.Path.Combine(cwd, "scratch_plugins_dialogue_level");
        _ = RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "Dialogue Level").IsOk);
            using EditorProject project = EditorProject.Open(dir)!;
            Instance instance = project.SourceDb.RootGroup.CreateInstance("Village",
                typeof(SceneDocument).FullName!)!;
            using (Scene scene = new Scene("Village"))
            {
                _ = scene.CreateEntity("Keeper");
                _ = scene.CreateEntity("Well");
                Assert.True(SceneStorage.SaveScene(scene, instance).IsOk);
            }

            LoadedLevels levels = new LoadedLevels(project.SourceDb);
            IReadOnlyList<string>? names = levels.EntityNames(instance.Id);
            Assert.True((names != null) && (names!.Count == 2));
            Assert.Contains("Keeper", names!);
            Assert.Contains("Well", names);
            Assert.Same(names, levels.EntityNames(instance.Id));
            Assert.Null(levels.EntityNames(new Guid(9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9)));
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    /// A run's runner plays the cooked file through the application's resources, its cast's names
    /// on the line it publishes on the run's bus; its host labels an action with what the
    /// player's map binds it to.
    private static void PlayTheCookedFile(ProjectSession session, Guid gate)
    {
        using ResourceManager resources = new ResourceManager(session.Project!.CookedDb!);
        resources.AddFactory(new DialogueFactory());
        resources.AddFactory(new DialogueCastFactory());
        using ApplicationRun run = new ApplicationRun();
        run.Get<BehaviorRunHost>()!.SetService(new ResourceSource(() => resources));
        DialogueSettings settings = new DialogueSettings();
        DialogueRunService runner = run.Add(new DialogueRunService(settings, run));
        int lines = 0;
        _ = run.Events.Subscribe(new StringHash(DialogueEvents.Line), payload =>
        {
            DialogueLineNotice? notice = payload as DialogueLineNotice;
            Assert.NotNull(notice);
            Assert.True((notice!.ShownName == "The Keeper") && (notice.Mood == "worried"),
                "the cast's, through the run's resources");
            Assert.Equal("Who goes there?", notice.Text);
            lines++;
        });

        Assert.True(runner.Play(gate, "gate"));
        Assert.Equal(DialogueWait.Line, runner.Waiting);
        run.Events.Drain();
        Assert.Equal(1, lines);
        runner.Stop();
        run.Events.Drain();

        InputMap map = new InputMap();
        ActionSet set = new ActionSet
        {
            Name = "gameplay",
        };

        map.Sets.Add(set);
        InputAction action = new InputAction
        {
            Name = "Interact",
        };

        Binding key = new Binding
        {
            Source = BindingSource.Key,
            Code = (uint)Diligent.Shell.KeyCode.E,
        };

        action.Bindings.Add(key);
        set.Actions.Add(action);
        run.Get<ActionRuntime>()!.SetMap(map);
        System.Text.StringBuilder described = new System.Text.StringBuilder();
        BindingNames.DescribeBinding(key, described);
        string expected = described.ToString();
        Assert.NotEqual(string.Empty, expected);
        DialogueRunHost runHost = new DialogueRunHost(new DialogueSettings(), run);
        Assert.Equal(expected, runHost.ActionLabel("Interact"));
        Assert.Equal(string.Empty, runHost.ActionLabel("Missing"));
    }

    /// Its settings as the MCP tools read and set them: numbers and colours too.
    private static void ReadAndSetItsSettings(McpServer server, ProjectSession session,
        out string text)
    {
        Assert.True(Call(server, "plugin_list", JsonValue.MakeObject(), out text), text);
        {
            // After audio's backend and audio.
            JsonValue settings = JsonValue.Parse(text).Get("plugins")!.At(2)!.Get("settings")!;
            Assert.Equal(40.0, settings.Get("typingSpeed")?.AsNumber());
            Assert.Equal(0.5, settings.Get("fadeSeconds")?.AsNumber());
            Assert.Equal(4, settings.Get("fadeColor")?.Count);
            Assert.Equal(1.0, settings.Get("fadeColor")!.At(3)!.AsNumber());
        }

        Assert.False(SetSettings(server, "fadeSeconds", JsonValue.MakeNumber(50.0), out text));
        Assert.Contains("`fadeSeconds` takes a number from 0 to 10", text);
        Assert.False(SetSettings(server, "fadeSeconds", JsonValue.MakeString("slow"), out text));
        Assert.False(SetSettings(server, "fadeColor", JsonValue.MakeString("white"), out text));
        Assert.Contains("`fadeColor` takes a colour as [r, g, b] or [r, g, b, a], each 0 to 1",
            text);
        Assert.False(SetSettings(server, "fadeColor", Channels(1.0, 1.0), out text),
            "too few channels");
        Assert.False(SetSettings(server, "fadeColor", Channels(1.0, 1.0, 2.0), out text),
            "a channel past 1");
        Assert.True(SetSettings(server, "fadeSeconds", JsonValue.MakeNumber(2.0), out text), text);
        Assert.True(SetSettings(server, "fadeColor", Channels(1.0, 0.5, 0.25), out text), text);

        DialogueSettings? held = session.Plugins!.Settings("dialogue") as DialogueSettings;
        Assert.NotNull(held);
        Assert.Equal(2.0f, held!.FadeSeconds);
        Assert.True((held.FadeColor.X == 1.0f) && (held.FadeColor.Y == 0.5f)
            && (held.FadeColor.Z == 0.25f));
        Assert.True(held.FadeColor.W == 1.0f, "three channels: opaque");
    }

    /// The plugin's tools: the checks over every file, without cooking, and one file's
    /// conversations.
    private static void CheckAndReadTheFiles(McpServer server, ProjectSession session, Guid gate,
        Guid castId, Guid assetsId, out string text)
    {
        Assert.True(Call(server, DialogueToolingPart.ValidateTool, JsonValue.MakeObject(),
            out text), text);
        {
            JsonValue validated = JsonValue.Parse(text);
            JsonValue files = validated.Get("files")!;

            // Gate, Lane, Wrong, Astray.
            Assert.Equal(4, files.Count);
            Assert.Equal(2, validated.Get("errors")!.AsInt());
            bool wrongTold = false;
            for (int i = 0; i < files.Count; i++)
            {
                JsonValue file = files.At(i)!;
                string name = file.Get("name")!.AsString();
                Assert.True(file.Get("ok")!.AsBool() == ((name != "Wrong") && (name != "Astray")),
                    name);
                if (name != "Wrong")
                {
                    continue;
                }

                JsonValue problems = file.Get("problems")!;
                Assert.Equal(1, problems.Count);
                Assert.Equal(2, problems.At(0)!.Get("line")!.AsInt());
                Assert.Equal("error", problems.At(0)!.Get("severity")!.AsString());
                Assert.Contains("no mood `angry`", problems.At(0)!.Get("message")!.AsString());
                wrongTold = true;
            }

            Assert.True(wrongTold);
        }

        string gateText = gate.ToString();
        Assert.True(Call(server, DialogueToolingPart.ValidateTool, Arguments("asset", gateText),
            out text), text);
        {
            JsonValue validated = JsonValue.Parse(text);
            Assert.Equal(1, validated.Get("files")!.Count);
            Assert.Equal("Gate", validated.Get("files")!.At(0)!.Get("name")!.AsString());
            Assert.True(validated.Get("files")!.At(0)!.Get("ok")!.AsBool());
            Assert.Equal(0, validated.Get("errors")!.AsInt());
        }

        Assert.True(Call(server, DialogueToolingPart.ReadTool, Arguments("asset", gateText),
            out text), text);
        {
            JsonValue read = JsonValue.Parse(text);
            Assert.Equal("Gate", read.Get("name")!.AsString());
            Assert.Equal(0, read.Get("problems")!.Count);
            JsonValue conversations = read.Get("conversations")!;
            Assert.Equal(1, conversations.Count);
            JsonValue talk = conversations.At(0)!;
            Assert.Equal("gate", talk.Get("id")!.AsString());
            JsonValue lines = talk.Get("lines")!;
            Assert.Equal(2, lines.Count);
            Assert.Equal("keeper", lines.At(0)!.Get("speaker")!.AsString());
            Assert.Equal("worried", lines.At(0)!.Get("mood")!.AsString());
            Assert.Equal("Who goes there?", lines.At(0)!.Get("text")!.AsString());
            Assert.Equal(2, lines.At(0)!.Get("line")!.AsInt());
            Assert.Equal("visitor", lines.At(1)!.Get("speaker")!.AsString());
            Assert.Null(lines.At(1)!.Get("mood"));
            JsonValue choices = talk.Get("choices")!;
            Assert.Equal(1, choices.Count);
            JsonValue answers = choices.At(0)!.Get("answers")!;
            Assert.Equal(2, answers.Count);
            Assert.Equal("A friend.", answers.At(0)!.Get("text")!.AsString());
            Assert.Equal("nobody", answers.At(1)!.Get("id")!.AsString());
            Assert.Equal("Nobody.", answers.At(1)!.Get("text")!.AsString());
            JsonValue commands = talk.Get("commands")!;
            Assert.Equal(1, commands.Count);
            Assert.Equal("cue", commands.At(0)!.Get("name")!.AsString());
            Assert.Equal("lights dim",
                commands.At(0)!.Get("arguments")!.Get("event")!.AsString());
            Assert.Equal(1, talk.Get("jumps")!.Count);
            Assert.Equal("lane in lane", talk.Get("jumps")!.At(0)!.AsString());
            Assert.Equal(1, talk.Get("flagsWritten")!.Count);
            Assert.Equal("friendly", talk.Get("flagsWritten")!.At(0)!.AsString());
            Assert.Equal(1, talk.Get("flagsRead")!.Count);
            Assert.Equal("seen_gate", talk.Get("flagsRead")!.At(0)!.AsString());
        }

        // A jump within the file names no file; a file whose source is gone reads as an error.
        Guid loop = AddDialogueFile(session.Project!, "Loop",
            "conversation loop\n"
            + "@ visitor: Round again.\n"
            + "jump loop\n", castId, assetsId);
        Assert.True(Call(server, DialogueToolingPart.ReadTool, Arguments("asset", loop.ToString()),
            out text), text);
        Assert.Equal("loop", JsonValue.Parse(text).Get("conversations")!.At(0)!.Get("jumps")!
            .At(0)!.AsString());

        Assert.True(DeleteFile(session.Project!.SourceFile("Dialogue/Loop.dialogue")));
        Assert.False(Call(server, DialogueToolingPart.ReadTool,
            Arguments("asset", loop.ToString()), out text), "its source is gone");
        Assert.Contains("missing", text);
        Assert.True(Call(server, DialogueToolingPart.ValidateTool,
            Arguments("asset", loop.ToString()), out text), text);
        {
            JsonValue validated = JsonValue.Parse(text);
            Assert.False(validated.Get("files")!.At(0)!.Get("ok")!.AsBool());
            Assert.Equal(1, validated.Get("errors")!.AsInt());
            Assert.Contains("missing", validated.Get("files")!.At(0)!.Get("error")!.AsString());
        }

        Assert.False(Call(server, DialogueToolingPart.ReadTool, Arguments("asset", string.Empty),
            out text), "no asset named");
        Assert.Contains("guid", text);
        Assert.False(Call(server, DialogueToolingPart.ReadTool,
            Arguments("asset", castId.ToString()), out text), "the cast is no dialogue file");
        Assert.False(Call(server, DialogueToolingPart.ValidateTool,
            Arguments("asset", castId.ToString()), out text), "the cast is no dialogue file");
    }

    /// File > New: the three creators make their types.
    private static void FileNewMakesTheThreeAssets(McpServer server, ProjectSession session,
        Guid castId, Guid assetsId)
    {
        Guid village = Create(server, DialogueCreators.DialogueCreator, "Village",
            typeof(DialogueAsset));
        DialogueAsset? asset = session.Project!.SourceDb.ReadObject(village) as DialogueAsset;
        Assert.NotNull(asset);
        Assert.True((asset!.Cast == castId) && (asset.Assets == assetsId),
            "the settings' defaults");

        _ = Create(server, DialogueCreators.DialogueCastCreator, "Second Cast",
            typeof(DialogueCastAsset));
        _ = Create(server, DialogueCreators.DialogueAssetsCreator, "More Assets",
            typeof(DialogueAssetListAsset));
    }

    private static Guid Create(McpServer server, string creator, string name, Type type)
    {
        JsonValue arguments = Arguments("creator", creator);
        arguments.Set("name", JsonValue.MakeString(name));
        Assert.True(Call(server, "asset_create", arguments, out string made), made);
        JsonValue result = JsonValue.Parse(made);
        Assert.Equal(type.FullName, result.Get("type")!.AsString());
        return Guid.Parse(result.Get("guid")!.AsString());
    }

    private static bool SetSettings(McpServer server, string name, JsonValue value,
        out string text)
    {
        JsonValue values = JsonValue.MakeObject();
        values.Set(name, value);
        JsonValue arguments = Arguments("id", "dialogue");
        arguments.Set("settings", values);
        return Call(server, "plugin_settings_set", arguments, out text);
    }

    private static JsonValue Channels(params double[] values)
    {
        JsonValue array = JsonValue.MakeArray();
        foreach (double value in values)
        {
            array.Add(JsonValue.MakeNumber(value));
        }

        return array;
    }

    /// A dialogue file in the project's sources and its asset, naming `cast` and `assets`; its
    /// guid.
    /// A dialogue file in Sources/Dialogue/ and its asset in the Dialogue group, whose folder
    /// that is, so opening the project leaves it where it is.
    private static Guid AddDialogueFile(EditorProject project, string name, string text,
        Guid cast, Guid assets)
    {
        Group root = project.SourceDb.RootGroup;
        Group? group = root.GetGroup("Dialogue") ?? root.CreateGroup("Dialogue");
        Assert.NotNull(group);
        string fileName = $"Dialogue/{name}.dialogue";
        string path = project.SourceFile(fileName);
        _ = CreateDirectory(Diligent.Core.IO.Path.Parent(path).ToString());
        Assert.True(WriteFile(path, System.Text.Encoding.UTF8.GetBytes(text)).IsOk);
        Instance instance = group.CreateInstance(name, typeof(DialogueAsset).FullName!)!;
        Assert.NotNull(instance);
        DialogueAsset asset = new DialogueAsset
        {
            Cast = cast,
            Assets = assets,
        };

        asset.FileName.Set(fileName);

        Assert.True(instance.WriteObject(asset).IsOk);
        return instance.Id;
    }

    /// A scratch project enabling dialogue: its cast (a keeper and a visitor), its dialogue
    /// assets (the second file, as `lane`) and two clean dialogue files naming them, the first
    /// jumping into the second, both with a conversation `gate`, the second jumping within itself
    /// by its own name; the settings declare a command and a provided flag, and name the cast and
    /// the assets as a new file's defaults. The first file's guid.
    private static Guid MakeProject(string dir, out Guid lane, out Guid castId, out Guid assetsId)
    {
        _ = RemoveDirectoryRecursive(dir);

        // No script language and no physics: it uses neither.
        Assert.True(EditorProject.Create(dir, "Dialogue Cook", [], []).IsOk);
        using EditorProject project = EditorProject.Open(dir)!;
        Group root = project.SourceDb.RootGroup;

        Instance castInstance = root.CreateInstance("Cast",
            typeof(DialogueCastAsset).FullName!)!;
        DialogueCastAsset cast = new DialogueCastAsset();
        DialogueSpeaker keeper = new DialogueSpeaker
        {
            Id = "keeper",
            ShownName = "The Keeper",
        };

        keeper.Moods.Add(new DialogueMood("neutral", default));
        keeper.Moods.Add(new DialogueMood("worried", default));
        cast.Speakers.Add(keeper);
        cast.Speakers.Add(new DialogueSpeaker { Id = "visitor" });
        Assert.True(castInstance.WriteObject(cast).IsOk);

        Instance listInstance = root.CreateInstance("Dialogue Assets",
            typeof(DialogueAssetListAsset).FullName!)!;

        Guid gate = AddDialogueFile(project, "Gate",
            "conversation gate\n"
            + "@ keeper worried: Who goes there?\n"
            + "choice\n"
            + "> A friend.\n"
            + "  set friendly\n"
            + "> Nobody. #line:nobody\n"
            + "end\n"
            + "if seen_gate\n"
            + "  @ visitor: Again.\n"
            + "end\n"
            + "cue lights dim\n"
            + "jump lane in lane\n",
            castInstance.Id, listInstance.Id);
        lane = AddDialogueFile(project, "Lane",
            "conversation gate\n"
            + "@ visitor: The other gate.\n"
            + "jump lane in lane\n"
            + "conversation lane\n"
            + "@ visitor: Down the lane.\n",
            castInstance.Id, listInstance.Id);
        DialogueAssetListAsset list = new DialogueAssetListAsset();
        list.Entries.Add(new DialogueAssetEntry("lane", lane));

        // The first file's own, which it does not refer to.
        list.Entries.Add(new DialogueAssetEntry("gate", gate));
        Assert.True(listInstance.WriteObject(list).IsOk);
        castId = castInstance.Id;
        assetsId = listInstance.Id;

        DialogueSettings settings = new DialogueSettings
        {
            Cast = castInstance.Id,
            Assets = listInstance.Id,
        };

        settings.Commands.Add("cue <event:text>");
        settings.ProvidedFlags.Add("seen_*");
        EnabledPlugin entry = new EnabledPlugin
        {
            Id = "dialogue",
        };

        Assert.True(EnabledPlugin.WriteSettings(settings, entry.Settings).IsOk);

        // Dialogue depends on audio.
        DialoguePluginTests.EnableAudio(project.Settings.Plugins);
        project.Settings.Plugins.Add(entry);
        Assert.True(project.SaveSettings().IsOk);
        return gate;
    }

    private static JsonValue Arguments(string key, string value)
    {
        JsonValue arguments = JsonValue.MakeObject();
        arguments.Set(key, JsonValue.MakeString(value));
        return arguments;
    }

    /// A tools/call through the real JSON-RPC path; the tool's text into `outText`, true when it
    /// succeeded.
    private static bool Call(McpServer server, string tool, JsonValue arguments,
        out string outText)
    {
        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", arguments);
        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        Assert.True(server.HandleLine(request.ToString(), out string line) == LineState.Answered,
            "a call gets a reply");
        JsonValue response = JsonValue.Parse(line);
        Assert.Null(response.Get("error"));
        JsonValue result = response.Get("result")!;
        outText = result.Get("content")!.At(0)!.Get("text")!.AsString();
        return !(result.Get("isError")?.AsBool() ?? false);
    }
}
