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

namespace Diligent.Integration.Mcp;

/// sprite_atlas_read and sprite_atlas_edit: an agent imports a sprite sheet, authors its clips by
/// frame prefix and by name, reads them back and cooks; a clip naming a frame the sheet does not
/// have refuses the call and writes nothing.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class McpSpriteAtlasTests
{
    private static readonly string Sheet = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" "
        + "\"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\"><dict>"
        + "<key>frames</key><dict>"
        + Frame("hero_run_10.png", 0) + Frame("hero_run_2.png", 32) + Frame("hero_run_1.png", 64)
        + Frame("hero_hit_0.png", 96)
        + "</dict><key>metadata</key><dict><key>format</key><integer>2</integer>"
        + "<key>size</key><string>{128,32}</string>"
        + "<key>textureFileName</key><string>hero.png</string></dict></dict></plist>";

    [Fact]
    public void AnAgentAuthorsASheetsClipsAndReadsThemBack()
    {
        string dir = Scratch("mcp_sprite_project");
        string drop = Scratch("mcp_sprite_drop");
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            ImporterRegistry importers = new ImporterRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            PipelineRegistration.RegisterAllImporters(importers);

            McpServer server = new McpServer();
            AllowScratch(server);
            ProjectSession session = new ProjectSession();
            InlineProjectOperations operations = new InlineProjectOperations(session, builders,
                string.Empty);
            EngineTools.Register(server, session, builders, importers, new AssetCreatorRegistry(),
                new EditorLogBuffer(), new EngineToolPaths(), operations);
            ProjectOpenTools.Register(server, session, new ProjectOwner());
            _ = CallOk(server, "project_create",
                With(With(Obj(), "directory", dir), "name", "Sprites"));
            _ = CallOk(server, "project_open", With(Obj(), "directory", dir));

            _ = CreateDirectory(drop);
            string plist = Diligent.Core.IO.Path.Join(drop, "hero.plist");
            Assert.True(WriteFile(plist, System.Text.Encoding.UTF8.GetBytes(Sheet)).IsOk);
            Assert.True(WriteFile(Diligent.Core.IO.Path.Join(drop, "hero.png"),
                PixelPng()).IsOk);
            JsonValue imported = CallOk(server, "asset_import",
                With(With(Obj(), "source", plist), "group", "Sprites"));
            Assert.Equal("Diligent.Sprites.Pipeline.SpriteAtlasAsset",
                imported.Get("type")!.AsString());
            string guid = imported.Get("guid")!.AsString();

            JsonValue read = CallOk(server, "sprite_atlas_read",
                With(With(Obj(), "guid", guid), "framePrefix", "hero_run_"));
            Assert.Equal(3, read.Get("frames")!.Count);
            Assert.Equal(128.0, read.Get("sheetWidth")!.AsNumber());
            Assert.Equal(32.0, read.Get("sheetHeight")!.AsNumber());
            Assert.Equal(0, read.Get("clips")!.Count);

            JsonValue edit = With(Obj(), "guid", guid);
            edit.Set("clips", JsonValue.Parse("""
                [
                {"name":"run","framePrefix":"hero_run_","secondsPerFrame":0.08,
                 "events":[{"frame":1,"name":"step"}]},
                {"name":"hit","frames":["hero_hit_0.png"],"loop":false}
                ]
                """));
            edit.Set("pixelsPerUnit", JsonValue.MakeNumber(32));
            JsonValue edited = CallOk(server, "sprite_atlas_edit", edit);
            Assert.Null(edited.Get("frames"));
            JsonValue run = Named(edited.Get("clips")!, "name", "run")!;
            Assert.Equal("hero_run_1.png", run.Get("frames")!.At(0)!.AsString());
            Assert.Equal("hero_run_10.png", run.Get("frames")!.At(2)!.AsString());
            Assert.Equal("step", run.Get("events")!.At(0)!.Get("name")!.AsString());
            Assert.False(Named(edited.Get("clips")!, "name", "hit")!.Get("loop")!.AsBool(true));
            Assert.Equal(32.0, edited.Get("pixelsPerUnit")!.AsNumber());

            // A frame the sheet does not have: refused, nothing written.
            JsonValue bad = With(Obj(), "guid", guid);
            bad.Set("clips", JsonValue.Parse("""[{"name":"idle","frames":["hero_idle_0.png"]}]"""));
            bad.Set("removeClips", JsonValue.Parse("""["hit"]"""));
            Assert.Contains("Nothing was written", CallErr(server, "sprite_atlas_edit", bad));
            Assert.Equal(2, CallOk(server, "sprite_atlas_read", With(Obj(), "guid", guid))
                .Get("clips")!.Count);

            JsonValue removed = With(Obj(), "guid", guid);
            removed.Set("removeClips", JsonValue.Parse("""["hit"]"""));
            Assert.Equal(1, CallOk(server, "sprite_atlas_edit", removed).Get("clips")!.Count);

            JsonValue cooked = CallOk(server, "asset_cook", Obj());
            Assert.Equal(0, cooked.Get("failed")!.AsInt());
        }
        finally
        {
            _ = RemoveDirectoryRecursive(dir);
            _ = RemoveDirectoryRecursive(drop);
        }
    }

    private static string Frame(string name, int x) =>
        "<key>" + name + "</key><dict><key>frame</key><string>{{" + x + ",0},{32,32}}</string>"
        + "<key>offset</key><string>{0,0}</string><key>rotated</key><false/>"
        + "<key>sourceSize</key><string>{32,32}</string></dict>";

    /// A one pixel PNG, so the sheet's texture cooks.
    private static byte[] PixelPng() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");
}
