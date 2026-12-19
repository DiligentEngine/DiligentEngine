using System.Collections.Generic;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Run;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// An agent sets up play in editor's saves for a test, as a story is set just before a beat:
/// save_write writes a slot and the global store, save_list orders the slots as the game does,
/// save_read reads a store back, and what was written is what the game's saves open. A bad value
/// refuses the call and writes nothing; the writes wait while a run holds the saves; save_delete
/// takes a slot, or every save.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class McpSaveTests
{
    [Fact]
    public void AnAgentWritesPlayInEditorsSavesAndTheGamesSavesOpenWhatItWrote()
    {
        string dir = Scratch("mcp_saves");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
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
                With(With(Obj(), "directory", dir), "name", "Fair"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            // Nothing yet.
            {
                JsonValue listed = CallOk(server, "save_list", Obj());
                Assert.False(listed.Get("global")!.Get("exists")!.AsBool());
                Assert.Equal(0, listed.Get("slots")!.Count);
            }

            // A story set just before a beat, in slot 2, and an option in the global store.
            {
                JsonValue wrote = CallOk(server, "save_write", Args("""
                    {"slot":"Two","values":[{"key":"flag.dummies_done","kind":"bool","value":true},
                    {"key":"world.scene","kind":"text","value":"Hometown"},
                    {"key":"errands","kind":"int","value":3},
                    {"key":"ghost","kind":"floats","value":[1,2.5]}]}
                    """));
                Assert.True(wrote.Get("savedAt")!.AsNumber() > 0.0);
            }

            _ = CallOk(server, "save_write",
                Args("""{"values":[{"key":"textSpeed","kind":"float","value":1.5}]}"""));
            _ = CallOk(server, "save_write",
                Args("""{"slot":"one","values":[{"key":"x","kind":"int","value":1}]}"""));

            JsonValue listedBoth = CallOk(server, "save_list", Obj());
            Assert.True(listedBoth.Get("global")!.Get("exists")!.AsBool());
            Assert.Equal(2, listedBoth.Get("slots")!.Count);

            // Read back as written, the slot name folded.
            {
                JsonValue read = CallOk(server, "save_read", Args("""{"slot":"two"}"""));
                Assert.True(read.Get("exists")!.AsBool());
                Assert.Equal(4, read.Get("values")!.Count);
            }

            // What the game's saves open: the same folder under the project's Editor/.
            {
                RunSaves saves = new RunSaves();
                saves.Open(listedBoth.Get("folder")!.AsString());
                Assert.Equal(1.5f, saves.Global.Values.GetFloat("textSpeed", 0.0f));
                SaveFile? two = saves.Resolve(saves.OpenSlot("two"));
                Assert.NotNull(two);
                Assert.True(two!.Values.GetBool("flag.dummies_done", false));
                Assert.Equal("Hometown", two.Values.GetText("world.scene", string.Empty));
                Assert.Equal(3, two.Values.GetInt("errands", 0));
                List<float> ghost = [];
                Assert.True(two.Values.GetFloats("ghost", ghost) && (ghost.Count == 2)
                    && (ghost[1] == 2.5f));
                Assert.False(two.Values.Has("textSpeed"));
            }

            // A bad value refuses the call and writes nothing; so does a bad slot name.
            string text = CallErr(server, "save_write", Args("""
                {"slot":"two","clear":true,
                "values":[{"key":"errands","kind":"int","value":"three"}]}
                """));
            Assert.Contains("Nothing was written", text);
            Assert.Equal(4,
                CallOk(server, "save_read", Args("""{"slot":"two"}""")).Get("values")!.Count);
            _ = CallErr(server, "save_write", Args("""{"slot":"no spaces"}"""));

            // A run holding the saves (a Game tab playing, on the editor host): writes wait,
            // reads do not.
            session.SavesInUse = () => true;
            Assert.Contains("pie_stop",
                CallErr(server, "save_write", Args("""{"slot":"two"}""")));
            _ = CallErr(server, "save_delete", Args("""{"all":true}"""));
            _ = CallOk(server, "save_read", Args("""{"slot":"two"}"""));
            session.SavesInUse = null;

            // A slot, then every save.
            {
                JsonValue deleted = CallOk(server, "save_delete", Args("""{"slot":"one"}"""));
                Assert.True(deleted.Get("deleted")!.AsBool());
                JsonValue again = CallOk(server, "save_delete", Args("""{"slot":"one"}"""));
                Assert.False(again.Get("deleted")!.AsBool(), "nothing left to delete");
                Assert.Equal(1, CallOk(server, "save_list", Obj()).Get("slots")!.Count);
            }

            // A player's slots, apart from the folder's own, as the game reaches them after
            // Saves.SetPlayer; listed, read, and deleted whole.
            {
                _ = CallOk(server, "save_write", Args("""
                    {"slot":"1","player":"Ann01","values":[{"key":"level","kind":"int","value":4}]}
                    """));
                JsonValue mine = CallOk(server, "save_list", Args("""{"player":"ann01"}"""));
                Assert.Equal(1, mine.Get("players")!.Count);
                Assert.Equal("ann01", mine.Get("players")!.At(0)!.AsString());
                Assert.Equal(1, mine.Get("slots")!.Count);
                Assert.Equal("1", mine.Get("slots")!.At(0)!.Get("name")!.AsString());
                Assert.False(CallOk(server, "save_read", Args("""{"slot":"1"}"""))
                    .Get("exists")!.AsBool(), "the folder's own slots have no slot 1");

                RunSaves saves = new RunSaves();
                saves.Open(mine.Get("folder")!.AsString());
                Assert.True(saves.SetPlayer("ANN01"));
                Assert.Equal(4, saves.Resolve(saves.ReadSlot("1"))!.Values.GetInt("level", 0));

                _ = CallErr(server, "save_list", Args("""{"player":"a/b"}"""));
                Assert.True(CallOk(server, "save_delete", Args("""{"player":"ann01"}"""))
                    .Get("deleted")!.AsBool());
                Assert.Equal(0, CallOk(server, "save_list", Obj()).Get("players")!.Count);
            }

            {
                JsonValue all = CallOk(server, "save_delete", Args("""{"all":true}"""));
                Assert.True(all.Get("deleted")!.AsBool());
                Assert.False(CallOk(server, "save_list", Obj()).Get("global")!.Get("exists")!
                    .AsBool());
            }

            owner.Close(session);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
        }
    }

    private static JsonValue Args(string text) => JsonValue.Parse(text);
}
