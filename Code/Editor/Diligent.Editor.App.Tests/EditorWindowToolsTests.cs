using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Json;
using Diligent.Mcp;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// editor_screenshot over fake windows: the main window to a PNG, every window with "all",
/// re-entered until the capture lands, and why it could not when it cannot.
public class EditorWindowToolsTests
{
    /// The main window to a PNG, waiting for its frame; with no path, a new file under the
    /// screenshots folder each time.
    [Fact]
    public void TheMainWindowToAPngWaitingForItsFrame()
    {
        FakeWindows fake = new FakeWindows();

        // The main window, then a floating panel.
        fake.Windows.Add(7);
        fake.Windows.Add(9);

        McpServer server = new McpServer();
        EditorWindowTools.Register(server, fake.Seams());
        Assert.Equal(EditorWindowTools.WindowToolCount, server.ToolCount);

        // The test's scratch folder, as a host allows its own.
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        // The first pump asks for the main window alone, to the path given.
        const string Args = "{\"path\":\"shots/editor.png\"}";
        Assert.True(Pending(server, Args));
        Assert.Single(fake.Shots);
        Assert.Equal(7u, fake.Shots[0].Window);
        Assert.True(fake.Shots[0].Main);
        Assert.Equal("shots/editor.png", fake.Shots[0].Path);

        // Re-entered until it lands; the same request, not a new one.
        Assert.True(Pending(server, Args));
        Assert.Equal(1, fake.Requests);
        fake.Land(WindowCaptureState.Written);

        Assert.Equal(LineState.Answered, Pump(server, Args, out Answer? got));
        Assert.NotNull(got);
        Assert.True(got.Ok, got.Error);
        Assert.Equal("shots/editor.png", got.Payload!.Get("path")!.AsString());

        JsonValue shots = got.Payload.Get("shots")!;
        Assert.Equal(1, shots.Count);
        Assert.Equal(7.0, shots.At(0)!.Get("window")!.AsNumber());
        Assert.True(shots.At(0)!.Get("main")!.AsBool());
        Assert.Equal(1600.0, shots.At(0)!.Get("width")!.AsNumber());
        Assert.Equal(900.0, shots.At(0)!.Get("height")!.AsNumber());

        // With no path, a new file under the screenshots folder, a new one each time.
        Assert.True(Pending(server, "{}"));
        string first = fake.Shots[0].Path;
        Assert.EndsWith(".png", first, StringComparison.Ordinal);
        Assert.Contains("screenshots", first, StringComparison.Ordinal);
        Assert.Contains("editor-", first, StringComparison.Ordinal);

        fake.Land(WindowCaptureState.Written);
        Assert.Equal(LineState.Answered, Pump(server, "{}", out Answer? firstAnswer));
        Assert.NotNull(firstAnswer);
        Assert.True(firstAnswer.Ok, firstAnswer.Error);

        Assert.True(Pending(server, "{}"));
        Assert.NotEqual(first, fake.Shots[0].Path);
        fake.Land(WindowCaptureState.Written);
        Assert.Equal(LineState.Answered, Pump(server, "{}", out Answer? secondAnswer));
        Assert.NotNull(secondAnswer);
        Assert.True(secondAnswer.Ok, secondAnswer.Error);
    }

    /// Every window with "all", each further one beside the first.
    [Fact]
    public void EveryWindowWithAllEachFurtherOneBesideTheFirst()
    {
        FakeWindows fake = new FakeWindows();
        fake.Windows.Add(7);
        fake.Windows.Add(9);
        fake.Windows.Add(12);

        McpServer server = new McpServer();
        EditorWindowTools.Register(server, fake.Seams());
        server.Paths.AddFolder(FileSystem.CurrentDirectory);

        const string Args = "{\"window\":\"all\",\"path\":\"shots/all.png\"}";
        Assert.True(Pending(server, Args));
        Assert.Equal(3, fake.Shots.Count);
        Assert.Equal("shots/all.png", fake.Shots[0].Path);
        Assert.True(fake.Shots[0].Main);
        Assert.Equal("shots/all-window9.png", fake.Shots[1].Path);
        Assert.False(fake.Shots[1].Main);
        Assert.Equal("shots/all-window12.png", fake.Shots[2].Path);

        // Not done while one window has yet to draw.
        fake.Shots[0].State = WindowCaptureState.Written;
        Assert.True(Pending(server, Args));
        fake.Land(WindowCaptureState.Written);

        Assert.Equal(LineState.Answered, Pump(server, Args, out Answer? got));
        Assert.NotNull(got);
        Assert.True(got.Ok, got.Error);
        Assert.Equal(3, got.Payload!.Get("shots")!.Count);
        Assert.Equal("shots/all.png", got.Payload.Get("path")!.AsString());
    }

    /// Says why when it cannot capture: no window that can draw, a failed capture, no frame in
    /// time.
    [Fact]
    public void SaysWhyWhenItCannotCapture()
    {
        FakeWindows fake = new FakeWindows();
        McpServer server = new McpServer();
        EditorWindowTools.Register(server, fake.Seams());

        // A path outside the folders the host allows (none here): refused, nothing asked for.
        fake.Windows.Add(7);
        Assert.Equal(LineState.Answered,
            Pump(server, "{\"path\":\"/mcp_outside_folder/editor.png\"}", out Answer? outside));
        Assert.NotNull(outside);
        Assert.False(outside.Ok);
        Assert.Contains("outside the folders this host allows", outside.Error,
            StringComparison.Ordinal);
        Assert.Equal(0, fake.Requests);
        fake.Windows.Clear();

        // No window that can draw (the editor minimised).
        Assert.Equal(LineState.Answered, Pump(server, "{}", out Answer? none));
        Assert.NotNull(none);
        Assert.False(none.Ok);
        Assert.StartsWith("the editor has no window", none.Error, StringComparison.Ordinal);
        Assert.Equal(0, fake.Requests);

        // A failed capture names the window and the log.
        fake.Windows.Add(7);
        Assert.True(Pending(server, "{}"));
        fake.Land(WindowCaptureState.Failed);
        Assert.Equal(LineState.Answered, Pump(server, "{}", out Answer? failed));
        Assert.NotNull(failed);
        Assert.False(failed.Ok);
        Assert.StartsWith("the capture of window 7 failed", failed.Error,
            StringComparison.Ordinal);

        // No frame in time: it gives up rather than waiting forever.
        Assert.True(Pending(server, "{}"));
        Answer? late = null;
        for (int pump = 0; pump < 1000; pump++)
        {
            if (Pump(server, "{}", out late) == LineState.Answered)
            {
                break;
            }
        }

        // An answer came.
        Assert.NotNull(late);
        Assert.False(late.Ok);
        Assert.StartsWith("the editor drew no frame in ten seconds", late.Error,
            StringComparison.Ordinal);
    }

    private static LineState Pump(McpServer server, string argumentsJson, out Answer? outAnswer)
    {
        outAnswer = null;
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{{\"name\":\"editor_screenshot\",\"arguments\":{argumentsJson}}}}}");

        LineState state = server.HandleLine(line, out string reply);
        if (state != LineState.Answered)
        {
            return state;
        }

        JsonValue response = JsonValue.Parse(reply);
        JsonValue result = response.Get("result")!;
        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")!.At(0)!.Get("text")!.AsString();
        outAnswer = new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };

        return state;
    }

    private static bool Pending(McpServer server, string argumentsJson) =>
        Pump(server, argumentsJson, out _) == LineState.NotFinished;

    /// What the application would be: its windows, and a capture the case moves along by hand.
    private sealed class FakeWindows
    {
        internal List<uint> Windows { get; } = [];

        internal List<WindowShot> Shots { get; } = [];

        internal int Requests { get; private set; }

        /// The seams over this fake.
        internal WindowToolSeams Seams() =>
            new WindowToolSeams
            {
                Windows = outWindows => outWindows.AddRange(Windows),
                Request = (ReadOnlySpan<WindowShotRequest> requested) =>
                {
                    Requests++;
                    Shots.Clear();
                    foreach (WindowShotRequest r in requested)
                    {
                        Shots.Add(new WindowShot
                        {
                            Window = r.Window,
                            Main = r.Main,
                            Path = r.Path,
                        });
                    }
                },
                Shots = outShots => outShots.AddRange(Shots),
            };

        internal void Land(WindowCaptureState state)
        {
            foreach (WindowShot shot in Shots)
            {
                shot.State = state;
                shot.Width = 1600;
                shot.Height = 900;
            }
        }
    }
}
