using Diligent.Json;
using Diligent.Mcp;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// A tools/call's answer: the payload when it succeeded, else the error text.
internal sealed class Answer
{
    internal bool Ok { get; set; }

    internal JsonValue? Payload { get; set; }

    internal string Error { get; set; } = string.Empty;
}

/// Sending one tools/call to a server and reading what came back.
///
/// The Beef wrote the request line by hand and owned the parsed payload; the request is built
/// from JsonValue here, as the other ported MCP suites do, and nothing is owned.
internal static class McpCalls
{
    /// `tool` with `argumentsJson` as its arguments, as a host would send it.
    internal static Answer Call(McpServer server, string tool, string argumentsJson)
    {
        JsonValue parameters = JsonValue.MakeObject();
        parameters.Set("name", JsonValue.MakeString(tool));
        parameters.Set("arguments", JsonValue.Parse(argumentsJson));

        JsonValue request = JsonValue.MakeObject();
        request.Set("jsonrpc", JsonValue.MakeString("2.0"));
        request.Set("id", JsonValue.MakeNumber(1));
        request.Set("method", JsonValue.MakeString("tools/call"));
        request.Set("params", parameters);

        Assert.Equal(LineState.Answered,
            server.HandleLine(request.ToString(), out string reply));

        JsonValue response = JsonValue.Parse(reply);
        JsonValue? result = response.Get("result");
        if (result == null)
        {
            // Refused before the tool ran: the server checks the arguments against the schema.
            return new Answer
            {
                Ok = false,
                Error = response.Get("error")?.Get("message")?.AsString() ?? string.Empty,
            };
        }

        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")?.At(0)?.Get("text")?.AsString() ?? string.Empty;
        return new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };
    }

    /// The entry of `actions` whose id is `id`, or null.
    internal static JsonValue? FindById(JsonValue? actions, string id)
    {
        if (actions == null)
        {
            return null;
        }

        for (int i = 0; i < actions.Count; i++)
        {
            if (actions.At(i)?.Get("id")?.AsString() == id)
            {
                return actions.At(i);
            }
        }

        return null;
    }
}
