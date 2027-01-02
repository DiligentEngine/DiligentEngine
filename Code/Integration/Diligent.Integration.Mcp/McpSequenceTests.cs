namespace Diligent.Integration.Mcp;

using System;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

/// sequence_read and sequence_edit: an agent authors a cutscene through the real JSON-RPC path,
/// whatever the track kinds (each says what it holds), and reads it back; a refused edit refuses
/// the call and writes nothing.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class McpSequenceTests
{
    [Fact]
    public void AnAgentAuthorsACutsceneWithSequenceEditAndReadsItBack()
    {
        string dir = Scratch("mcp_sequence_project");
        try
        {
            // The domains' track kinds among them, and no teardown: the registry is global and
            // registration idempotent here.
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);
            AssetCreatorRegistry creators = new AssetCreatorRegistry();
            PipelineRegistration.RegisterAllCreators(creators);

            McpServer server = new McpServer();
            AllowScratch(server);
            EditorLogBuffer logBuffer = new EditorLogBuffer();
            ProjectSession session = new ProjectSession();
            ProjectOwner owner = new ProjectOwner();
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            EngineTools.Register(server, session, builders, importers, creators, logBuffer,
                new EngineToolPaths(), operations);
            ProjectOpenTools.Register(server, session, owner);
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Cut"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            JsonValue made = CallOk(server, "asset_create",
                With(With(Obj(), "creator", "Sequence"), "name", "Arrival"));
            string guid = made.Get("guid")!.AsString();
            int announced = 0;
            session.OnAssetWritten = id => announced++;

            JsonValue args = Which(guid);
            args.Set("edits", Edits("""
                [
                {"op":"add_part","name":"Hero"},
                {"op":"add_track","kind":"Property","part":"Hero","target":"Transform","property":"Position"},
                {"op":"key","track":0,"channel":"x","time":0,"value":0},
                {"op":"key","track":0,"channel":"x","time":2,"value":10},
                {"op":"add_track","kind":"Clip","part":"Hero"},
                {"op":"section","track":1,"start":0.5,"length":1,"fields":{"Speed":2,"Loop":true}},
                {"op":"add_track","kind":"EventSequenceTrack"},
                {"op":"key","track":2,"time":1.5},
                {"op":"set","track":2,"path":"Keys.0.Name","value":"cue"},
                {"op":"set","track":2,"path":"Keys.0.Value","value":"gate"},
                {"op":"marker","time":1,"name":"line","hold":true},
                {"op":"add_track","kind":"Property","source":"settings","target":"environment","property":"AmbientIntensity","valueKind":"Float"}
                ]
                """));
            JsonValue edited = CallOk(server, "sequence_edit", args);
            Assert.Equal(1, announced);
            Assert.Equal(0, edited.Get("results")!.At(5)!.Get("section")!.AsInt());

            JsonValue sequence = CallOk(server, "sequence_read", Which(guid));
            Assert.Equal("Hero", sequence.Get("parts")!.At(0)!.AsString());
            Assert.True(Math.Abs(sequence.Get("length")!.AsNumber() - 2.0) < 1e-4);
            Assert.Equal(4, sequence.Get("tracks")!.Count);
            JsonValue walk = sequence.Get("tracks")!.At(0)!;
            Assert.Equal("Property", walk.Get("kindName")!.AsString());
            Assert.Equal("Hero", walk.Get("part")!.AsString());
            Assert.Equal("component", walk.Get("source")!.AsString());
            Assert.Equal("Transform", walk.Get("target")!.AsString());

            // A scene's settings: a property track on no part.
            JsonValue light = sequence.Get("tracks")!.At(3)!;
            Assert.True(light.Get("part")!.IsNull);
            Assert.Equal("settings", light.Get("source")!.AsString());
            Assert.Equal("environment", light.Get("target")!.AsString());

            Assert.True(Math.Abs(walk.Get("channels")!.At(0)!.Get("keys")!.At(1)!.Get("value")!
                .AsNumber() - 10.0) < 1e-4);
            JsonValue clip = sequence.Get("tracks")!.At(1)!;
            Assert.Equal("ClipSequenceTrack", clip.Get("kind")!.AsString());
            Assert.True(Math.Abs(clip.Get("sections")!.At(0)!.Get("start")!.AsNumber() - 0.5)
                < 1e-4);
            Assert.True(Math.Abs(clip.Get("fields")!.Get("Sections")!.At(0)!.Get("Speed")!
                .AsNumber() - 2.0) < 1e-4);
            Assert.True(clip.Get("fields")!.Get("Sections")!.At(0)!.Get("Loop")!.AsBool());
            JsonValue cues = sequence.Get("tracks")!.At(2)!;
            Assert.True(cues.Get("part")!.IsNull);
            Assert.Equal("cue",
                cues.Get("fields")!.Get("Keys")!.At(0)!.Get("Name")!.AsString());
            Assert.True(sequence.Get("markers")!.At(0)!.Get("hold")!.AsBool());
            bool clipKind = false;
            for (int i = 0; i < sequence.Get("kinds")!.Count; i++)
            {
                clipKind |= sequence.Get("kinds")!.At(i)!.Get("kindName")!.AsString() == "Clip";
            }

            Assert.True(clipKind);

            // A refused edit (a field the kind does not have) refuses the call; the edits before
            // it in the same call are not written either.
            JsonValue bad = Which(guid);
            bad.Set("edits", Edits("""
                [{"op":"add_part","name":"Mentor"},
                {"op":"set","track":1,"path":"Sections.0.Nothing","value":1}]
                """));
            Assert.Contains("Nothing was written", CallErr(server, "sequence_edit", bad));
            Assert.Equal(1, announced);
            Assert.Equal(1, CallOk(server, "sequence_read", Which(guid)).Get("parts")!.Count);

            // A kind that plays on a part asks for one; an unknown kind names the known ones.
            JsonValue partless = Which(guid);
            partless.Set("edits", Edits("""[{"op":"add_track","kind":"Clip"}]"""));
            Assert.Contains("give `part`", CallErr(server, "sequence_edit", partless));

            // So does a property track of a component; a source nobody registered is named.
            JsonValue componentless = Which(guid);
            componentless.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","target":"Transform","property":"Position"}]
                """));
            Assert.Contains("give `part`", CallErr(server, "sequence_edit", componentless));
            JsonValue sourceless = Which(guid);
            sourceless.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","source":"weather","target":"rain","property":"Amount","valueKind":"Float"}]
                """));
            Assert.Contains("no target source 'weather'",
                CallErr(server, "sequence_edit", sourceless));

            // A component named by its shown name is refused, pointed at its type name; one named
            // by nothing too.
            JsonValue shownName = Which(guid);
            shownName.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"Light","property":"Intensity","valueKind":"Float"}]
                """));
            Assert.Contains("'LightComponent'", CallErr(server, "sequence_edit", shownName));
            JsonValue nameless = Which(guid);
            nameless.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"Lamp","property":"Intensity","valueKind":"Float"}]
                """));
            Assert.Contains("no component 'Lamp'", CallErr(server, "sequence_edit", nameless));
            JsonValue typeName = Which(guid);
            typeName.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"LightComponent","property":"Intensity","valueKind":"Float"}]
                """));

            // The type name is a component.
            _ = CallOk(server, "sequence_edit", typeName);

            // The field is looked up as playback finds it: one named in another case is corrected
            // to the real name, which the result reports, its kind the field's own; an unknown one
            // is refused with the target's animatable fields; a kind that is not the field's too.
            JsonValue lower = Which(guid);
            lower.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"LightComponent","property":"intensity"}]
                """));
            JsonValue corrected = CallOk(server, "sequence_edit", lower).Get("results")!.At(0)!;
            Assert.Equal("Intensity", corrected.Get("property")!.AsString());
            Assert.Equal("Float", corrected.Get("valueKind")!.AsString());
            Assert.Contains("'intensity' is the field 'Intensity'",
                corrected.Get("corrected")!.AsString(), StringComparison.Ordinal);
            JsonValue stored = CallOk(server, "sequence_read", Which(guid)).Get("tracks")!;
            Assert.Contains("Intensity", stored.At(stored.Count - 1)!.ToString(),
                StringComparison.Ordinal);
            JsonValue misnamed = Which(guid);
            misnamed.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"LightComponent","property":"Brightness","valueKind":"Float"}]
                """));
            string misnamedError = CallErr(server, "sequence_edit", misnamed);
            Assert.Contains("no animatable field 'Brightness'", misnamedError, StringComparison.Ordinal);
            Assert.Contains("Intensity", misnamedError, StringComparison.Ordinal);
            JsonValue wrongKind = Which(guid);
            wrongKind.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"LightComponent","property":"Intensity","valueKind":"Color"}]
                """));
            Assert.Contains("is a Float, not a Color", CallErr(server, "sequence_edit", wrongKind),
                StringComparison.Ordinal);
            JsonValue unknown = Which(guid);
            unknown.Set("edits", Edits("""[{"op":"add_track","kind":"Juggle"}]"""));
            Assert.Contains("Camera Cut", CallErr(server, "sequence_edit", unknown));

            // A key's interpolation and tangent are set by name and read back; a name that is
            // neither is refused.
            JsonValue eased = Which(guid);
            eased.Set("edits", Edits("""
                [{"op":"key","track":3,"time":0,"value":0.3,"tangent":"Flat"},
                {"op":"key","track":3,"time":2,"value":0.1,"tangent":"Flat","interpolation":"Constant"}]
                """));
            _ = CallOk(server, "sequence_edit", eased);
            JsonValue afterKeys = CallOk(server, "sequence_read", Which(guid));
            JsonValue keys = afterKeys.Get("tracks")!.At(3)!.Get("channels")!.At(0)!
                .Get("keys")!;
            Assert.Equal("Flat", keys.At(0)!.Get("tangent")!.AsString());
            Assert.Equal("Cubic", keys.At(0)!.Get("interpolation")!.AsString());
            Assert.Equal("Constant", keys.At(1)!.Get("interpolation")!.AsString());
            JsonValue wobbly = Which(guid);
            wobbly.Set("edits", Edits("""
                [{"op":"key","track":3,"time":1,"tangent":"Wobbly"}]
                """));
            Assert.Contains("Auto, Smooth, Flat", CallErr(server, "sequence_edit", wobbly));

            // A rotation keyed by its value or by degrees, read back both ways; an event named and
            // given its value with its key; a rotation on a channel of numbers is refused.
            JsonValue turned = Which(guid);
            turned.Set("edits", Edits("""
                [{"op":"add_track","kind":"Property","part":"Hero","target":"Transform","property":"Rotation"},
                {"op":"key","track":6,"time":0,"value":[0,0,0,1]},
                {"op":"key","track":6,"time":1,"degrees":{"yaw":90,"pitch":0,"roll":0}},
                {"op":"key","track":2,"time":0.5,"fields":{"Name":"door","Value":"open"}}]
                """));
            _ = CallOk(server, "sequence_edit", turned);
            JsonValue afterTurn = CallOk(server, "sequence_read", Which(guid));
            JsonValue rotations = afterTurn.Get("tracks")!.At(6)!.Get("channels")!.At(0)!
                .Get("keys")!;
            Assert.Equal(2, rotations.Count);
            Assert.True(Math.Abs(rotations.At(1)!.Get("degrees")!.Get("yaw")!.AsNumber() - 90.0)
                < 1e-3);
            Assert.True(Math.Abs(rotations.At(1)!.Get("value")!.At(1)!.AsNumber()
                - Math.Sqrt(0.5)) < 1e-4);
            JsonValue door = afterTurn.Get("tracks")!.At(2)!.Get("channels")!.At(0)!.Get("keys")!
                .At(0)!;
            Assert.Equal("door", door.Get("fields")!.Get("Name")!.AsString());
            Assert.Equal("open", door.Get("fields")!.Get("Value")!.AsString());
            JsonValue misturned = Which(guid);
            misturned.Set("edits", Edits("""
                [{"op":"key","track":0,"channel":"x","time":1,"value":[0,0,0,1]}]
                """));
            Assert.Contains("hold no rotation", CallErr(server, "sequence_edit", misturned));

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static JsonValue Edits(string text) => JsonValue.Parse(text);

    private static JsonValue Which(string guid) => With(Obj(), "guid", guid);
}
