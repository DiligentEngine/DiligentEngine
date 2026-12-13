using Diligent.Json;
using Diligent.Mcp;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Integration.Mcp;

/// The agent's side of the wire, for the goldens: a tools/call built and sent through the real
/// JSON-RPC path, so what is asserted is what an agent sees.
///
/// NOTHING IS OWNED here, where the Beef handed each parsed response to its caller to delete.
internal static class McpCalls
{
    /// Sends a tools/call; the parsed response.
    public static JsonValue CallResponse(McpServer server, string tool, JsonValue arguments)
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
        return JsonValue.Parse(line);
    }

    /// The tool's payload on success: result.content[0].text re-parsed.
    public static JsonValue CallOk(McpServer server, string tool, JsonValue arguments)
    {
        JsonValue response = CallResponse(server, tool, arguments);
        Assert.True(response.Get("error") == null, $"{tool}: a protocol error");
        JsonValue result = response.Get("result")!;
        string text = result.Get("content")!.At(0)!.Get("text")!.AsString();
        Assert.True(!(result.Get("isError")?.AsBool() ?? false), $"{tool} failed: {text}");
        return JsonValue.Parse(text);
    }

    /// The tool's error text; asserts the call was a TOOL failure, never a protocol one.
    public static string CallErr(McpServer server, string tool, JsonValue arguments)
    {
        JsonValue response = CallResponse(server, tool, arguments);
        Assert.True(response.Get("error") == null,
            $"{tool}: a protocol error where a tool error was due");
        JsonValue result = response.Get("result")!;
        Assert.True(result.Get("isError")?.AsBool() ?? false,
            $"{tool} succeeded where a refusal was due");
        return result.Get("content")!.At(0)!.Get("text")!.AsString();
    }

    /// A call the server refuses before the tool runs, an argument the schema does not declare: a
    /// protocol error, -32602, whose message names the argument and the ones the tool takes.
    public static string CallRefusedArgument(McpServer server, string tool, JsonValue arguments)
    {
        JsonValue response = CallResponse(server, tool, arguments);
        JsonValue? error = response.Get("error");
        Assert.True(error != null,
            $"{tool}: ran where an undeclared argument was due a refusal");
        Assert.Equal(-32602, error!.Get("code")!.AsInt());
        return error.Get("message")!.AsString();
    }

    /// A raw JSON-RPC line; the parsed response.
    public static JsonValue Ask(McpServer server, string line)
    {
        Assert.Equal(LineState.Answered, server.HandleLine(line, out string reply));
        return JsonValue.Parse(reply);
    }

    public static JsonValue Obj() => JsonValue.MakeObject();

    /// Adds a string member and hands the object back, for chained argument building.
    public static JsonValue With(JsonValue arguments, string key, string value)
    {
        arguments.Set(key, JsonValue.MakeString(value));
        return arguments;
    }

    public static JsonValue With(JsonValue arguments, string key, double value)
    {
        arguments.Set(key, JsonValue.MakeNumber(value));
        return arguments;
    }

    /// Lets the tools that take a path reach the suite's scratch folders (the working directory),
    /// as a host allows the folder it starts in; with `dataRoot`, the engine's data as well.
    public static void AllowScratch(McpServer server, bool dataRoot = false)
    {
        server.Paths.AddFolder(CurrentDirectory);
        if (dataRoot)
        {
            server.Paths.AddFolder(DataRoot.FindDataRoot());
        }
    }

    /// A fresh scratch directory under the working directory, removed first.
    public static string Scratch(string name)
    {
        string path = Diligent.Core.IO.Path.Join(CurrentDirectory, name);
        _ = RemoveDirectoryRecursive(path);
        return path;
    }

    /// The named entry of an array of objects, or null.
    public static JsonValue? Named(JsonValue entries, string key, string name)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries.At(i)?.Get(key)?.AsString() == name)
            {
                return entries.At(i);
            }
        }

        return null;
    }

    public static bool HasString(JsonValue array, string value)
    {
        for (int i = 0; i < array.Count; i++)
        {
            if (array.At(i)?.AsString() == value)
            {
                return true;
            }
        }

        return false;
    }
}
