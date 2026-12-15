using System;
using System.Globalization;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// code_reload: the reload starts on the call's first entry, the call stays open while the reload
/// runs, and answers with its outcome once the editor says it has ended.
public sealed class CodeReloadToolTests
{
    [Fact]
    public void TheCallWaitsForTheReloadAndAnswersItsOutcome()
    {
        int started = 0;
        int answered = 0;
        bool loaded = false;
        string message = string.Empty;
        McpServer server = new McpServer();
        EditorPageTools.Register(server, new PageToolSeams
        {
            Context = new EditorContext(),
            ReloadCode = (out string why) =>
            {
                why = string.Empty;
                return ++started;
            },
            ReloadAnswered = (int request, out bool outLoaded, out string outMessage) =>
            {
                outLoaded = loaded;
                outMessage = message;
                return answered >= request;
            },
        });

        string line = Line("code_reload");
        Assert.Equal(LineState.NotFinished, server.HandleLine(line, out _));
        Assert.Equal(1, started);

        // Still building: the call stays open, and no second reload starts.
        Assert.Equal(LineState.NotFinished, server.HandleLine(line, out _));
        Assert.Equal(1, started);

        // The reload ends with the new code in.
        answered = 1;
        loaded = true;
        message = "the project's code reloaded";
        Assert.Equal(LineState.Answered, server.HandleLine(line, out string reply));
        JsonValue result = Payload(reply);
        Assert.True(result.Get("loaded")!.AsBool());
        Assert.Equal("the project's code reloaded", result.Get("message")!.AsString());
    }

    [Fact]
    public void NothingToReloadFailsWithWhy()
    {
        McpServer server = new McpServer();
        EditorPageTools.Register(server, new PageToolSeams
        {
            Context = new EditorContext(),
            ReloadCode = (out string why) =>
            {
                why = "The project has no code of its own to reload.";
                return 0;
            },
            ReloadAnswered = (int request, out bool loaded, out string message) =>
            {
                loaded = false;
                message = string.Empty;
                return true;
            },
        });

        Assert.Equal(LineState.Answered, server.HandleLine(Line("code_reload"), out string reply));
        JsonValue result = JsonValue.Parse(reply).Get("result")!;
        Assert.True(result.Get("isError")!.AsBool());
        Assert.Contains("no code of its own",
            result.Get("content")!.At(0)!.Get("text")!.AsString(), StringComparison.Ordinal);
    }

    private static string Line(string tool) => string.Create(CultureInfo.InvariantCulture,
        $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{{\"name\":\"{tool}\",\"arguments\":{{}}}}}}");

    private static JsonValue Payload(string reply)
    {
        JsonValue result = JsonValue.Parse(reply).Get("result")!;
        Assert.False(result.Get("isError")?.AsBool() ?? false);
        return JsonValue.Parse(result.Get("content")!.At(0)!.Get("text")!.AsString());
    }
}
