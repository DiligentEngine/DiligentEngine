using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.GUI;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;
using Button = Diligent.GUI.Button;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App.Tests;

/// The input tools over a GUI root of their own: what a target finds, a click reaching what it
/// names (or refused: none, several, covered), a point clicked, text typed into the focus, a key
/// pressed and files dropped, each answering a frame (a pump) after it acts.
public class EditorInputToolsTests
{
    [Fact]
    public void FindListsWhatATargetNamesWithWhereItIs()
    {
        Bed bed = new Bed();
        Assert.Equal(EditorInputTools.InputToolCount, bed.Server.ToolCount);

        PumpedAnswer found = Call(bed.Server, "editor_find", "{\"target\":\"text=OK\"}");
        Assert.True(found.Ok, found.Error);

        // A read answers at once.
        Assert.Equal(0, found.Pumps);
        Assert.Equal(2L, found.Payload!.Get("count")!.AsInt());

        PumpedAnswer within = Call(bed.Server, "editor_find",
            "{\"target\":\"text=OK\",\"within\":\"#dialog\"}");
        Assert.True(within.Ok, within.Error);
        Assert.Equal(1L, within.Payload!.Get("count")!.AsInt());

        JsonValue node = within.Payload.Get("nodes")!.At(0)!;
        Assert.Contains("#dialog-ok", node.Get("node")!.AsString(), StringComparison.Ordinal);
        Assert.Equal("OK", node.Get("text")!.AsString());
        Assert.True(System.Math.Abs(node.Get("x")!.AsNumber() - 210.0) < 1e-3);
        Assert.True(System.Math.Abs(node.Get("width")!.AsNumber() - 80.0) < 1e-3);
    }

    [Fact]
    public void AClickReachesWhatItNamesAFrameLaterAndIsRefusedWhenItCannot()
    {
        Bed bed = new Bed();
        PumpedAnswer clicked = Call(bed.Server, "editor_click", "{\"target\":\"text=Show\"}");
        Assert.True(clicked.Ok, clicked.Error);

        // Answered on the frame after.
        Assert.Equal(1, clicked.Pumps);
        Assert.Equal(1, bed.Shows);
        Assert.Contains("#show", clicked.Payload!.Get("clicked")!.Get("node")!.AsString(),
            StringComparison.Ordinal);
        Assert.True(
            System.Math.Abs(clicked.Payload.Get("at")!.Get("x")!.AsNumber() - 50.0) < 1e-3);

        // Several: refused, each named; `index` or `within` picks one.
        PumpedAnswer several = Call(bed.Server, "editor_click", "{\"target\":\"text=OK\"}");
        Assert.False(several.Ok);
        Assert.Contains("2 shown node(s) match", several.Error, StringComparison.Ordinal);
        Assert.Contains("#dialog-ok", several.Error, StringComparison.Ordinal);
        Assert.True(Succeeds(bed.Server, "editor_click",
            "{\"target\":\"text=OK\",\"index\":1}"));
        Assert.Equal(1, bed.Oks);
        Assert.False(Succeeds(bed.Server, "editor_click", "{\"target\":\"#nothing\"}"));

        // Covered: refused, naming what lies over it; nothing is clicked.
        Panel cover = Bed.Add<Panel>(bed.Root, "cover", 0.0f, 0.0f, 120.0f, 45.0f);
        bed.Root.UpdateLayout();
        PumpedAnswer covered = Call(bed.Server, "editor_click", "{\"target\":\"#show\"}");
        Assert.False(covered.Ok);
        Assert.Contains("covered at its middle by Panel #cover", covered.Error,
            StringComparison.Ordinal);
        Assert.Equal(1, bed.Shows);
        bed.Root.RemoveChild(cover);
        bed.Root.UpdateLayout();

        // A point, as the screenshot shows it.
        Assert.True(Succeeds(bed.Server, "editor_click", "{\"x\":30,\"y\":20}"));
        Assert.Equal(2, bed.Shows);
        Assert.False(Succeeds(bed.Server, "editor_click", "{\"x\":30}"));
        Assert.False(Succeeds(bed.Server, "editor_click",
            "{\"target\":\"#show\",\"modifiers\":\"hyper\"}"));
    }

    [Fact]
    public void TextGoesToTheFocusAKeyActsOnItAndTheAnswerSaysWhatHasIt()
    {
        Bed bed = new Bed();
        PumpedAnswer unfocused = Call(bed.Server, "editor_type", "{\"text\":\"lost\"}");
        Assert.False(unfocused.Ok);
        Assert.Contains("nothing has the focus", unfocused.Error, StringComparison.Ordinal);

        PumpedAnswer clicked = Call(bed.Server, "editor_click", "{\"target\":\"#field\"}");
        Assert.True(clicked.Ok, clicked.Error);
        Assert.Contains("#field", clicked.Payload!.Get("focus")!.Get("node")!.AsString(),
            StringComparison.Ordinal);
        Assert.True(Succeeds(bed.Server, "editor_type", "{\"text\":\"hello\"}"));
        Assert.Equal("hello", bed.Field.Text);
        Assert.True(Succeeds(bed.Server, "editor_key", "{\"chord\":\"backspace\"}"));
        Assert.Equal("hell", bed.Field.Text);
        Assert.False(Succeeds(bed.Server, "editor_key", "{\"chord\":\"ctrl-nokey\"}"));

        // Hover and scroll answer with what the pointer is over.
        PumpedAnswer hover = Call(bed.Server, "editor_hover", "{\"target\":\"text=Show\"}");
        Assert.True(hover.Ok, hover.Error);
        Assert.Contains("#show", hover.Payload!.Get("over")!.Get("node")!.AsString(),
            StringComparison.Ordinal);
        Assert.True(Succeeds(bed.Server, "editor_scroll", "{\"target\":\"#dialog\",\"dy\":-1}"));
    }

    [Fact]
    public void ADropHandsExistingFilesToTheWindowsDropAndIsRefusedOtherwise()
    {
        Bed bed = new Bed();

        // A file to drop, by its absolute path.
        string folder = CorePath.Join(FileSystem.CurrentDirectory, "scratch_editor_input_drop");
        _ = FileSystem.RemoveDirectoryRecursive(folder);
        Assert.True(FileSystem.CreateDirectory(folder));
        try
        {
            string file = CorePath.Join(folder, "crate.png");
            Assert.True(FileSystem.WriteFile(file, "not really a png"u8).IsOk);

            PumpedAnswer dropped = Call(bed.Server, "editor_drop", DropArguments(file));
            Assert.True(dropped.Ok, dropped.Error);

            // Answered on the frame after, as the other acts are.
            Assert.Equal(1, dropped.Pumps);
            Assert.Single(bed.Dropped);
            Assert.Equal(file, bed.Dropped[0]);
            Assert.Equal(file, dropped.Payload!.Get("dropped")!.At(0)!.AsString());

            // Refused, with nothing handed on: no paths, a relative path, a file that is not
            // there, and a window that takes no drops (no project open).
            Assert.False(Succeeds(bed.Server, "editor_drop", "{\"paths\":[]}"));
            Assert.False(Succeeds(bed.Server, "editor_drop", "{\"paths\":[\"crate.png\"]}"));

            PumpedAnswer missing = Call(bed.Server, "editor_drop",
                DropArguments(CorePath.Join(folder, "gone.png")));
            Assert.False(missing.Ok);
            Assert.Contains("no file at", missing.Error, StringComparison.Ordinal);

            bed.TakesDrops = false;
            PumpedAnswer closed = Call(bed.Server, "editor_drop", DropArguments(file));
            Assert.False(closed.Ok);
            Assert.Contains("no project is open", closed.Error, StringComparison.Ordinal);
            Assert.Single(bed.Dropped);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(folder);
        }
    }

    /// The call, pumped as the host would until it answers.
    private static PumpedAnswer Call(McpServer server, string tool, string argumentsJson)
    {
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{{\"name\":\"{tool}\",\"arguments\":{argumentsJson}}}}}");

        int pumps = 0;
        LineState state = server.HandleLine(line, out string reply);
        while ((state == LineState.NotFinished) && (pumps < 5))
        {
            pumps++;
            state = server.HandleLine(line, out reply);
        }

        Assert.Equal(LineState.Answered, state);

        JsonValue response = JsonValue.Parse(reply);
        JsonValue result = response.Get("result")!;
        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")!.At(0)!.Get("text")!.AsString();
        return new PumpedAnswer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
            Pumps = pumps,
        };
    }

    private static bool Succeeds(McpServer server, string tool, string argumentsJson) =>
        Call(server, tool, argumentsJson).Ok;

    /// editor_drop's arguments for one path, written by the JSON writer: a Windows path's
    /// backslashes must be escaped.
    private static string DropArguments(string path)
    {
        JsonValue list = JsonValue.MakeArray();
        list.Add(JsonValue.MakeString(path));

        JsonValue args = JsonValue.MakeObject();
        args.Set("paths", list);

        // The Beef wrote it with the JSON writer, which is internal here; a value's own
        // ToString writes the same text.
        return args.ToString();
    }

    /// A tools/call's answer, with how many frames it waited.
    private sealed class PumpedAnswer
    {
        internal bool Ok { get; init; }

        internal JsonValue? Payload { get; init; }

        internal string Error { get; init; } = string.Empty;

        /// Entries before it answered.
        internal int Pumps { get; init; }
    }

    /// A form: "Show" and "OK" buttons, a field, and a second "OK" in a panel.
    private sealed class Bed
    {
        internal Bed()
        {
            Root = GuiFixtures.NewScene(400.0f, 300.0f);
            Show = Add<Button>(Root, "show", 10.0f, 10.0f, 80.0f, 30.0f);
            Show.Text = "Show";
            Show.SetOnClick(() => Shows++);

            Ok = Add<Button>(Root, "ok", 10.0f, 90.0f, 80.0f, 30.0f);
            Ok.Text = "OK";

            Field = Add<TextField>(Root, "field", 10.0f, 50.0f, 150.0f, 30.0f);
            Dialog = Add<Panel>(Root, "dialog", 200.0f, 10.0f, 180.0f, 150.0f);
            DialogOk = Add<Button>(Dialog, "dialog-ok", 10.0f, 10.0f, 80.0f, 30.0f);
            DialogOk.Text = "OK";
            DialogOk.SetOnClick(() => Oks++);
            Root.UpdateLayout();

            SceneRoot over = Root;
            EditorInputTools.Register(Server, new InputToolSeams
            {
                Root = () => over,
                Drop = (ReadOnlySpan<string> paths, StringBuilder error) =>
                {
                    if (!TakesDrops)
                    {
                        _ = error.Append("no project is open");
                        return false;
                    }

                    foreach (string path in paths)
                    {
                        Dropped.Add(path);
                    }

                    return true;
                },
            });
        }

        internal int Shows { get; private set; }

        internal int Oks { get; private set; }

        /// False: as with no project open.
        internal bool TakesDrops { get; set; } = true;

        internal SceneRoot Root { get; }

        internal Button Show { get; }

        internal Button Ok { get; }

        internal TextField Field { get; }

        internal Panel Dialog { get; }

        internal Button DialogOk { get; }

        /// What the window's drop was handed.
        internal List<string> Dropped { get; } = [];

        internal McpServer Server { get; } = new McpServer();

        /// A new `T` with the id `id` at (`x`, `y`), `w` by `h`, under `parent`.
        internal static T Add<T>(Node parent, string id, float x, float y, float w, float h)
            where T : UIWidget, new()
        {
            T node = new T
            {
                Id = id,
                Position = new Float2(x, y),
                Size = new Float2(w, h),
            };

            parent.AddChild(node);
            return node;
        }
    }
}
