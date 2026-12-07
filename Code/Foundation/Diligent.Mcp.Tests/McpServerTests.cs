using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Json;
using Xunit;

namespace Diligent.Mcp.Tests;

/// The protocol layer: lifecycle, dispatch, and what each kind of failure looks like on the wire.
public class McpServerTests
{
    private const string SlowCall =
        "{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"tools/call\",\"params\":{\"name\":\"slow\"}}";

    private const string TicketCall =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
        + "\"params\":{\"name\":\"ticket\",\"arguments\":{}}}";

    [Fact]
    public void InitializeReportsTheVersionCapabilitiesAndServerInfo()
    {
        McpServer server = new McpServer();
        server.SetServerInfo("test-server", "9.9.9");

        JsonValue? response = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}");
        Assert.NotNull(response);

        JsonValue? result = response.Get("result");
        Assert.NotNull(result);
        Assert.Equal(McpServer.ProtocolVersion, result.Get("protocolVersion")?.AsString());

        // The keys being PRESENT is what advertises the capability.
        Assert.True(result.Get("capabilities")?.Has("tools"));
        Assert.True(result.Get("capabilities")?.Has("resources"));
        Assert.Equal("test-server", result.Get("serverInfo")?.Get("name")?.AsString());
        Assert.Equal("9.9.9", result.Get("serverInfo")?.Get("version")?.AsString());
    }

    [Fact]
    public void ANotificationNeverGetsAResponse()
    {
        McpServer server = new McpServer();

        // No id means a notification, whatever the method is.
        Assert.Equal(LineState.Notification, server.HandleLine(
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", out _));
        Assert.Equal(LineState.Notification, server.HandleLine(
            "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/cancelled\"}", out _));
        Assert.Equal(LineState.Notification, server.HandleLine(
            "{\"jsonrpc\":\"2.0\",\"method\":\"something/unknown\"}", out _));

        // A malformed notification is ignored too, which is what JSON-RPC asks for.
        Assert.Equal(LineState.Notification,
            server.HandleLine("{\"jsonrpc\":\"2.0\"}", out _));
    }

    [Fact]
    public void PingAnswersAnEmptyResult()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}");
        Assert.NotNull(response);

        Assert.True(response.Get("result")?.IsObject);
        Assert.Equal(7, response.Get("id")?.AsInt());
    }

    [Fact]
    public void TheRequestIdTypeIsEchoedVerbatim()
    {
        McpServer server = new McpServer();

        JsonValue? numeric = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":42,\"method\":\"ping\"}");
        Assert.NotNull(numeric);
        Assert.True(numeric.Get("id")?.IsNumber);
        Assert.Equal(42, numeric.Get("id")?.AsInt());

        // A string id must come back a STRING: a client matches its request by exact value.
        JsonValue? text = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":\"abc\",\"method\":\"ping\"}");
        Assert.NotNull(text);
        Assert.True(text.Get("id")?.IsString);
        Assert.Equal("abc", text.Get("id")?.AsString());
    }

    [Fact]
    public void ToolsListEmitsEveryToolsAnnotationsAsTheMcpHints()
    {
        McpServer server = new McpServer();
        server.RegisterTool("echo", "echoes", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly, Answers);
        server.RegisterTool("clobber", "replaces a thing", new SchemaBuilder().Build(),
            ToolAnnotations.Overwrites, Answers);

        JsonValue? response = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}");
        Assert.NotNull(response);

        JsonValue? tools = response.Get("result")?.Get("tools");
        Assert.NotNull(tools);
        Assert.Equal(2, tools.Count);

        JsonValue? echo = Hints(tools, "echo");
        Assert.NotNull(echo);
        Assert.True(echo.Get("readOnlyHint")?.AsBool());
        Assert.False(echo.Get("destructiveHint")?.AsBool());
        Assert.True(echo.Get("idempotentHint")?.AsBool());
        Assert.False(echo.Get("openWorldHint")?.AsBool());

        JsonValue? clobber = Hints(tools, "clobber");
        Assert.NotNull(clobber);
        Assert.False(clobber.Get("readOnlyHint")?.AsBool());
        Assert.True(clobber.Get("destructiveHint")?.AsBool());
        Assert.True(clobber.Get("idempotentHint")?.AsBool());
    }

    [Fact]
    public void ToolsListEmitsNamesDescriptionsAndSchemas()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("path", "where to look", true);
        server.RegisterTool("find", "finds things", schema.Build(), ToolAnnotations.ReadOnly,
            Answers);

        JsonValue? response = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}");
        Assert.NotNull(response);

        JsonValue? tools = response.Get("result")?.Get("tools");
        Assert.NotNull(tools);
        Assert.Equal(1, tools.Count);
        Assert.Equal("find", tools.At(0)?.Get("name")?.AsString());
        Assert.Equal("finds things", tools.At(0)?.Get("description")?.AsString());
        Assert.Equal("object", tools.At(0)?.Get("inputSchema")?.Get("type")?.AsString());
        Assert.True(tools.At(0)?.Get("inputSchema")?.Get("properties")?.Has("path"));
    }

    [Fact]
    public void AToolCallRoundTripsThroughTheRegistry()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("name", "who to greet", true);
        server.RegisterTool("greet", "says hello", schema.Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                outResult.Set("greeting", JsonValue.MakeString(
                    string.Create(CultureInfo.InvariantCulture,
                        $"hello {arguments.Get("name")?.AsString()}")));
                return ToolOutcome.Answered;
            });

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"greet\",\"arguments\":{\"name\":\"world\"}}}");
        Assert.NotNull(response);

        JsonValue? result = response.Get("result");
        Assert.NotNull(result);
        Assert.False(result.Get("isError")?.AsBool());

        // The tool's value arrives JSON stringified inside a text content item.
        string? text = result.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        Assert.Contains("hello world", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AToolFailureIsASuccessfulResponseCarryingTheRealText()
    {
        McpServer server = new McpServer();
        server.RegisterTool("boom", "always fails", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = "the pipeline is not built";
                return ToolOutcome.Failed;
            });

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"boom\"}}");
        Assert.NotNull(response);

        // A tool failing is the agent's business, not the protocol's, so this is a result and not
        // an error envelope.
        Assert.Null(response.Get("error"));
        JsonValue? result = response.Get("result");
        Assert.NotNull(result);
        Assert.True(result.Get("isError")?.AsBool());
        Assert.Equal("the pipeline is not built",
            result.Get("content")?.At(0)?.Get("text")?.AsString());
    }

    [Fact]
    public void AMissingRequiredFieldIsAProtocolErrorNamingTheField()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("path", "where", true);
        server.RegisterTool("find", "finds", schema.Build(), ToolAnnotations.ReadOnly, Answers);

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"find\",\"arguments\":{}}}");
        Assert.NotNull(response);

        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));

        // The message names the field, because that is what an agent acts on.
        string message = Message(response);
        Assert.Contains("path", message, StringComparison.Ordinal);
    }

    /// A misspelt argument was ignored, so the call did something other than what was asked
    /// (pie_run given `timeline` for `input` ran with no input). It is a protocol error naming the
    /// tool, the argument and the ones the tool takes; a tool that takes nothing says so; a schema
    /// with additionalProperties takes any field.
    [Fact]
    public void AnUndeclaredArgumentIsAProtocolErrorNamingWhatTheToolTakes()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Number("duration", "how long");
        _ = schema.Str("input", "the timeline");
        server.RegisterTool("play", "plays", schema.Build(), ToolAnnotations.ReadOnly, Answers);
        server.RegisterTool("ping", "pings", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly, Answers);

        SchemaBuilder open = new SchemaBuilder();
        _ = open.Str("name", "a name");
        _ = open.AnyFields();
        server.RegisterTool("bag", "takes anything", open.Build(), ToolAnnotations.ReadOnly,
            Answers);

        JsonValue? misspelt = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"play\","
            + "\"arguments\":{\"duration\":2,\"timeline\":\"x\"}}}");
        Assert.NotNull(misspelt);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(misspelt));
        Assert.Equal("play: no argument 'timeline' (it takes: duration, input)",
            Message(misspelt));

        JsonValue? none = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"ping\","
            + "\"arguments\":{\"loud\":true}}}");
        Assert.NotNull(none);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(none));
        Assert.Equal("ping: no argument 'loud' (it takes none)", Message(none));

        JsonValue? anything = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"bag\","
            + "\"arguments\":{\"name\":\"a\",\"colour\":\"red\"}}}");
        Assert.NotNull(anything);
        Assert.Null(anything.Get("error"));
    }

    /// The same check at every depth: a probe given `field` for `fields` read worldPosition. A
    /// nested object and each element of an object array are held to their fields, named by path;
    /// an array's elements are held to its item type; a Map takes any key.
    [Fact]
    public void ANestedUndeclaredFieldIsRefusedByItsPath()
    {
        McpServer server = new McpServer();
        SchemaBuilder probe = new SchemaBuilder();
        _ = probe.Str("entity", "which", true);
        _ = probe.Arr("fields", "string", "what");

        SchemaBuilder until = new SchemaBuilder();
        _ = until.Str("op", "how", true);
        _ = until.Any("value", "what");

        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.ObjectArr("probes", probe, "reads");
        _ = schema.Obj("until", until, "stops");
        _ = schema.Arr("at", "number", "times");
        _ = schema.Map("options", "toggles");
        server.RegisterTool("run", "runs", schema.Build(), ToolAnnotations.ReadOnly, Answers);

        void Expect(string arguments, string error)
        {
            JsonValue? response = Ask(server, string.Create(CultureInfo.InvariantCulture,
                $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
                + $"\"params\":{{\"name\":\"run\",\"arguments\":{arguments}}}}}"));
            Assert.NotNull(response);
            if (error.Length == 0)
            {
                Assert.True(response.Get("error") == null, arguments);
                return;
            }

            Assert.True((long)RpcError.InvalidParams == ErrorCode(response), arguments);
            Assert.Equal(error, Message(response));
        }

        Expect("{\"probes\":[{\"entity\":\"a\"},{\"entity\":\"b\",\"field\":\"x\"}]}",
            "run: no field 'probes[1].field' (it takes: entity, fields)");
        Expect("{\"probes\":[{\"fields\":[\"x\"]}]}",
            "run: missing required field 'probes[0].entity'");
        Expect("{\"probes\":[{\"entity\":\"a\",\"fields\":[\"x\",3]}]}",
            "run: field 'probes[0].fields[1]' must be of type string");
        Expect("{\"probes\":[\"a\"]}", "run: field 'probes[0]' must be of type object");
        Expect("{\"until\":{\"op\":\"<\",\"valu\":1}}",
            "run: no field 'until.valu' (it takes: op, value)");
        Expect("{\"until\":{\"op\":1}}", "run: field 'until.op' must be of type string");
        Expect("{\"at\":[1,\"x\"]}", "run: field 'at[1]' must be of type number");
        Expect("{\"probes\":[{\"entity\":\"a\",\"fields\":[\"x\"]}],"
            + "\"until\":{\"op\":\"==\",\"value\":true},\"at\":[1],"
            + "\"options\":{\"Anything\":true}}", "");
    }

    [Fact]
    public void AWrongFieldTypeIsAProtocolErrorNamingTheField()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Integer("count", "how many", true);
        server.RegisterTool("take", "takes", schema.Build(), ToolAnnotations.ReadOnly, Answers);

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"take\","
            + "\"arguments\":{\"count\":\"lots\"}}}");
        Assert.NotNull(response);

        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));
        Assert.Contains("count", Message(response), StringComparison.Ordinal);
    }

    [Fact]
    public void AValueOutsideAnEnumIsRefused()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Enum("mode", ["read", "write"], "how", true);
        server.RegisterTool("open", "opens", schema.Build(), ToolAnnotations.ReadOnly, Answers);

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"open\","
            + "\"arguments\":{\"mode\":\"destroy\"}}}");
        Assert.NotNull(response);

        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));
    }

    [Fact]
    public void AnUnknownToolIsARefusalRatherThanACrash()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"nope\"}}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));
    }

    [Fact]
    public void AnUnknownMethodIsMethodNotFound()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"does/not/exist\"}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.MethodNotFound, ErrorCode(response));
    }

    [Fact]
    public void ABatchArrayIsRefused()
    {
        McpServer server = new McpServer();

        // Later revisions of the specification dropped batches.
        JsonValue? response = Ask(server, "[{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}]");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InvalidRequest, ErrorCode(response));
        Assert.True(response.Get("id")?.IsNull);
    }

    [Fact]
    public void GarbageIsAParseError()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server, "this is not json");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.ParseError, ErrorCode(response));
        Assert.True(response.Get("id")?.IsNull);
    }

    [Fact]
    public void ANonStringMethodWithAnIdIsAnInvalidRequest()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":5}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InvalidRequest, ErrorCode(response));
    }

    // ---- the tool observer ----

    [Fact]
    public void TheToolObserverHearsEveryCallARefusedOneAsRefusedAndNoOtherMethod()
    {
        McpServer server = new McpServer();
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("message", "what to echo", true);
        server.RegisterTool("echo", "echoes", schema.Build(), ToolAnnotations.ReadOnly, Answers);
        server.RegisterTool("fail", "always fails", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = "no";
                return ToolOutcome.Failed;
            });

        List<string> heard = [];
        List<ulong> serials = [];
        server.SetToolObserver(report =>
        {
            Assert.True((report.Phase == ToolCallPhase.Finished)
                || (report.Phase == ToolCallPhase.Refused));
            Assert.NotNull(report.Arguments);
            Assert.True(report.Annotations.IsReadOnly);
            Assert.True(report.Elapsed >= TimeSpan.Zero);
            heard.Add(string.Create(CultureInfo.InvariantCulture,
                $"{((report.Phase == ToolCallPhase.Refused) ? "refused" : "finished")}"
                + $":{report.Tool}:{(report.IsError ? "err" : "ok")}"
                + $":{report.Arguments}:{report.Result}"));
            serials.Add(report.Serial);
        });

        string[] lines =
        [
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\","
                + "\"arguments\":{\"message\":\"hi\"}}}",
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"fail\"}}",

            // Refused before any tool ran (-32602): arguments the schema refuses, an unknown tool,
            // no name, its arguments heard. Not a tools/call at all: a ping.
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"echo\","
                + "\"arguments\":{}}}",
            "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"nope\"}}",
            "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\","
                + "\"params\":{\"arguments\":{\"x\":1}}}",
            "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"ping\"}",
        ];

        foreach (string line in lines)
        {
            _ = Ask(server, line);
        }

        Assert.Equal(5, heard.Count);
        Assert.Equal("finished:echo:ok:{\"message\":\"hi\"}:{}", heard[0]);

        // No arguments read as {}.
        Assert.Equal("finished:fail:err:{}:no", heard[1]);
        Assert.StartsWith("refused:echo:err:{}:echo: ", heard[2], StringComparison.Ordinal);
        Assert.Equal("refused:nope:err:{}:unknown tool 'nope'", heard[3]);
        Assert.Equal("refused::err:{\"x\":1}:tools/call requires a string 'name'", heard[4]);
        Assert.NotEqual(serials[0], serials[1]);
        Assert.NotEqual(serials[2], serials[3]);
        Assert.NotEqual(serials[3], serials[4]);
        Assert.NotEqual(serials[0], serials[2]);
        Assert.NotEqual(serials[1], serials[2]);

        // The agent is still answered -32602, the observer told or not.
        JsonValue? refused = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"nope\"}}");
        Assert.NotNull(refused);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(refused));

        server.SetToolObserver(null);
        JsonValue? unheard = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"nope\"}}");
        Assert.NotNull(unheard);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(unheard));
        Assert.Equal(6, heard.Count);
    }

    /// A tool's annotations say whether it changes authored data.
    [Fact]
    public void AToolsAnnotationsSayWhetherItChangesAuthoredData()
    {
        Assert.True(ToolAnnotations.Creates.ChangesAuthoredData);
        Assert.True(ToolAnnotations.Overwrites.ChangesAuthoredData);
        Assert.True(ToolAnnotations.Deletes.ChangesAuthoredData);
        Assert.False(ToolAnnotations.ReadOnly.ChangesAuthoredData);
        Assert.False(ToolAnnotations.Rebuilds.ChangesAuthoredData);
        Assert.False(ToolAnnotations.Adjusts.ChangesAuthoredData);
    }

    /// The server keeps the client that last initialized, by its clientInfo.
    [Fact]
    public void TheServerKeepsTheClientThatLastInitialized()
    {
        McpServer server = new McpServer();
        Assert.Empty(server.ClientName);
        _ = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\","
            + "\"params\":{\"protocolVersion\":\"2025-06-18\","
            + "\"clientInfo\":{\"name\":\"claude-code\",\"version\":\"2.1.0\"}}}");
        Assert.Equal("claude-code", server.ClientName);
        Assert.Equal("2.1.0", server.ClientVersion);

        // A client that names nothing replaces the last one with nobody in particular.
        _ = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"initialize\",\"params\":{}}");
        Assert.Empty(server.ClientName);
        Assert.Empty(server.ClientVersion);
    }

    // ---- a tool that is not finished ----

    /// The observer hears a call that keeps running as Started once, then Finished or Abandoned,
    /// under the same serial.
    [Fact]
    public void TheObserverHearsACallThatKeepsRunningStartedThenFinishedOrAbandoned()
    {
        McpServer server = new McpServer();
        SlowTool slow = new SlowTool();
        RegisterSlow(server, slow);
        server.RegisterTool("forever", "never finishes", new SchemaBuilder().Build(),
            ToolAnnotations.Overwrites,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                return ToolOutcome.NotFinished;
            });

        List<Heard> heard = [];
        server.SetToolObserver(report => heard.Add(new Heard
        {
            Serial = report.Serial,
            Phase = report.Phase,
            Tool = report.Tool,
            Changes = report.Annotations.ChangesAuthoredData,
        }));

        Assert.Equal(LineState.NotFinished, server.HandleLine(SlowCall, out _));
        Assert.Equal(LineState.NotFinished, server.HandleLine(SlowCall, out _));
        Assert.Equal(LineState.Answered, server.HandleLine(SlowCall, out _));
        Assert.Equal(2, heard.Count);
        Assert.Equal(ToolCallPhase.Started, heard[0].Phase);
        Assert.Equal(ToolCallPhase.Finished, heard[1].Phase);
        Assert.Equal(heard[0].Serial, heard[1].Serial);
        Assert.Equal("slow", heard[1].Tool);

        // Its caller leaves: Abandoned, under the serial it started with.
        const string Forever =
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"forever\"}}";
        Assert.Equal(LineState.NotFinished, server.HandleLine(Forever, out _, 41));
        Assert.Equal(LineState.NotFinished, server.HandleLine(Forever, out _, 41));
        server.AbandonCall(41);
        Assert.Equal(4, heard.Count);
        Assert.Equal(ToolCallPhase.Started, heard[2].Phase);
        Assert.True(heard[2].Changes);
        Assert.Equal(ToolCallPhase.Abandoned, heard[3].Phase);
        Assert.Equal(heard[2].Serial, heard[3].Serial);
        Assert.NotEqual(heard[0].Serial, heard[2].Serial);
    }

    [Fact]
    public void AToolThatIsNotFinishedSaysSoUntilTheSameLineLandsItsAnswer()
    {
        McpServer server = new McpServer();
        SlowTool slow = new SlowTool();
        RegisterSlow(server, slow);

        Assert.Equal(LineState.NotFinished, server.HandleLine(SlowCall, out string line));

        // Nothing to write while it waits.
        Assert.Empty(line);
        Assert.Equal(LineState.NotFinished, server.HandleLine(SlowCall, out _));

        JsonValue? response = Ask(server, SlowCall);
        Assert.NotNull(response);
        Assert.Equal(9, response.Get("id")?.AsInt());

        JsonValue? result = response.Get("result");
        Assert.NotNull(result);
        Assert.False(result.Get("isError")?.AsBool());
        string? text = result.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        Assert.Contains("\"calls\":3", text, StringComparison.Ordinal);
        Assert.Equal(3, slow.Calls);
    }

    /// A tool can leave the server (a plugin's, as its plugin unloads): it is no longer listed or
    /// callable, and a call to it in flight ends, its state disposed.
    [Fact]
    public void AnUnregisteredToolIsGoneFromTheListAndTheCallsItsCallsInFlightWithIt()
    {
        McpServer server = new McpServer();
        server.RegisterTool("echo", "echoes", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly, Answers);
        Counter issued = new Counter();
        Counter disposed = new Counter();
        RegisterTicketed(server, issued, disposed);

        Assert.Equal(2, server.ToolCount);
        List<string> names = [];
        server.ToolNames(names);
        Assert.Equal(["echo", "ticket"], names);
        Assert.True(server.HasTool("echo"));

        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 5));
        Assert.Equal(1, server.CallsInFlight);

        Assert.True(server.UnregisterTool("ticket"));

        // Gone already.
        Assert.False(server.UnregisterTool("ticket"));
        Assert.Equal(1, server.ToolCount);
        Assert.False(server.HasTool("ticket"));
        Assert.Equal(0, server.CallsInFlight);

        // Its state went with it.
        Assert.Equal(1, disposed.Value);

        // Handed back, the call is to a tool there is none of.
        JsonValue? again = Ask(server, TicketCall);
        Assert.NotNull(again);
        Assert.Contains("unknown tool 'ticket'", Message(again), StringComparison.Ordinal);

        JsonValue? listed = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
        Assert.NotNull(listed);
        Assert.Equal(1, listed.Get("result")?.Get("tools")?.Count);
    }

    [Fact]
    public void TwoIdenticalCallsInFlightEachKeepTheirOwnState()
    {
        McpServer server = new McpServer();
        Counter issued = new Counter();
        Counter disposed = new Counter();
        RegisterTicketed(server, issued, disposed);

        // Two callers send the very same line; the transport knows them apart (ids 101, 102).
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 101));
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 102));

        // Two calls, two tickets.
        Assert.Equal(2, issued.Value);
        Assert.Equal(2, server.CallsInFlight);

        // Interleaved re-entries: each call comes back to its own ticket.
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 102));
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 101));
        Assert.Equal(LineState.Answered, server.HandleLine(TicketCall, out string reply, 102));
        Assert.Contains("\\\"ticket\\\":2", reply, StringComparison.Ordinal);
        Assert.Equal(LineState.Answered, server.HandleLine(TicketCall, out reply, 101));
        Assert.Contains("\\\"ticket\\\":1", reply, StringComparison.Ordinal);
        Assert.Equal(0, server.CallsInFlight);

        // An answered call's state goes with it.
        Assert.Equal(2, disposed.Value);

        // Without an id a call is known by its line, as a one-at-a-time transport re-enters it.
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _));
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _));
        Assert.Equal(LineState.Answered, server.HandleLine(TicketCall, out _));

        // One call across its three entries.
        Assert.Equal(3, issued.Value);

        // A caller that goes away: its call ends and its state is disposed, as if answered.
        Assert.Equal(LineState.NotFinished, server.HandleLine(TicketCall, out _, 200));
        Assert.Equal(1, server.CallsInFlight);
        server.AbandonCall(200);
        Assert.Equal(0, server.CallsInFlight);
        Assert.Equal(4, disposed.Value);

        // Twice is nothing.
        server.AbandonCall(200);
    }

    [Fact]
    public void ServeReentersANotFinishedLineUntilItAnswers()
    {
        McpServer server = new McpServer();
        SlowTool slow = new SlowTool { AnswerOnCall = 4 };
        RegisterSlow(server, slow);

        InMemoryTransport transport = new InMemoryTransport();
        transport.Push(SlowCall);
        transport.Push("{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}");
        McpServe.Serve(server, transport);

        // The waits wrote nothing, and the ping behind the slow call still got through.
        Assert.Equal(2, transport.OutputCount);

        // Entered once per attempt.
        Assert.Equal(4, slow.Calls);

        JsonValue first = JsonValue.Parse(transport.Output(0));
        Assert.Equal(9, first.Get("id")?.AsInt());
        string? text = first.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        Assert.Contains("\"calls\":4", text, StringComparison.Ordinal);

        JsonValue second = JsonValue.Parse(transport.Output(1));
        Assert.Equal(7, second.Get("id")?.AsInt());
    }

    /// A tool whose call changes the tool table (opening a project loads its plugins, which
    /// register and unregister theirs): the changes wait until it returns. Applied in place, a
    /// removal deleted the running tool and its call entry under the handler.
    [Fact]
    public void ToolsRegisteredOrRemovedByARunningToolApplyWhenItReturns()
    {
        McpServer server = new McpServer();
        server.RegisterTool("echo", "echoes", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly, Answers);
        server.RegisterTool("plugins", "swaps a plugin's tools", new SchemaBuilder().Build(),
            ToolAnnotations.Rebuilds,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                int before = server.ToolCount;
                Assert.True(server.UnregisterTool("echo"));
                for (int i = 0; i < 64; i++)
                {
                    server.RegisterTool(
                        string.Create(CultureInfo.InvariantCulture, $"added{i}"), "added",
                        new SchemaBuilder().Build(), ToolAnnotations.ReadOnly, Answers);
                }

                // The table does not move until this returns, but a name answers as it will
                // stand: one queued to come is taken, one queued to go is free.
                Assert.Equal(before, server.ToolCount);
                Assert.True(server.HasTool("added0"));
                Assert.False(server.HasTool("echo"));
                return ToolOutcome.Answered;
            });

        JsonValue? answer = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"plugins\",\"arguments\":{}}}");
        Assert.NotNull(answer);
        Assert.False(answer.Get("result")?.Get("isError")?.AsBool());
        Assert.True(server.HasTool("added63"));
        Assert.False(server.HasTool("echo"));
        Assert.Equal(0, server.CallsInFlight);

        // A tool that removes itself is answered all the same.
        server.RegisterTool("leaving", "removes itself", new SchemaBuilder().Build(),
            ToolAnnotations.Rebuilds,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                _ = server.UnregisterTool("leaving");
                return ToolOutcome.Answered;
            });

        JsonValue? gone = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"leaving\",\"arguments\":{}}}");
        Assert.NotNull(gone);
        Assert.True(gone.Get("result")?.Get("isError")?.AsBool());
        Assert.False(server.HasTool("leaving"));
        Assert.Equal(0, server.CallsInFlight);
    }

    /// Handles one line and parses the response back. Null for a notification, which gets no reply
    /// at all.
    private static JsonValue? Ask(McpServer server, string request) =>
        (server.HandleLine(request, out string line) == LineState.Answered)
            ? JsonValue.Parse(line)
            : null;

    /// The error code from a response, or nought when it carried a result instead.
    private static long ErrorCode(JsonValue response) =>
        response.Get("error")?.Get("code")?.AsInt() ?? 0;

    /// The error message from a response, empty when it carried a result instead.
    private static string Message(JsonValue response) =>
        response.Get("error")?.Get("message")?.AsString() ?? string.Empty;

    /// One tool's annotations out of a tools/list array.
    private static JsonValue? Hints(JsonValue tools, string name)
    {
        for (int i = 0; i < tools.Count; i++)
        {
            if (string.Equals(tools.At(i)?.Get("name")?.AsString(), name,
                StringComparison.Ordinal))
            {
                return tools.At(i)?.Get("annotations");
            }
        }

        return null;
    }

    /// A handler that answers at once and reports nothing.
    private static ToolOutcome Answers(JsonValue arguments, JsonValue outResult,
        out string outError)
    {
        outError = string.Empty;
        return ToolOutcome.Answered;
    }

    /// A tool that answers on its AnswerOnCall'th entry and is not finished before that: the shape
    /// of a tool waiting on a background job, minus the job.
    private static void RegisterSlow(McpServer server, SlowTool slow) =>
        server.RegisterTool("slow", "answers after a few re-entries",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                slow.Calls++;
                if (slow.Calls < slow.AnswerOnCall)
                {
                    return ToolOutcome.NotFinished;
                }

                outResult.Set("calls", JsonValue.MakeNumber(slow.Calls));
                return ToolOutcome.Answered;
            });

    /// Each call gets a ticket on its first entry and answers it on the third: two identical calls
    /// in flight at once each come back to their own.
    private static void RegisterTicketed(McpServer server, Counter issued, Counter disposed) =>
        server.RegisterTool("ticket", "answers its own ticket on the third entry",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                if (!call.IsReentry)
                {
                    call.State = new Ticket(disposed) { Number = ++issued.Value };
                }

                Ticket ticket = (Ticket)call.State!;
                if (++ticket.Entries < 3)
                {
                    return ToolOutcome.NotFinished;
                }

                outResult.Set("ticket", JsonValue.MakeNumber(ticket.Number));
                return ToolOutcome.Answered;
            });

    /// The call counter a slow tool shares with its test.
    private sealed class SlowTool
    {
        public int Calls;
        public int AnswerOnCall = 3;
    }

    /// What the observer heard of one report.
    private sealed class Heard
    {
        public ulong Serial;
        public ToolCallPhase Phase;
        public string Tool = string.Empty;
        public bool Changes;
    }

    /// A count a handler's closure shares with its case.
    ///
    /// The Beef passed an `int*` into the closure and kept the deleted count in a static on
    /// Ticket. Both are boxes around an int, and one per case rather than one per class keeps the
    /// cases independent of the order they run in.
    private sealed class Counter
    {
        public int Value;
    }

    /// What a call-aware tool keeps between entries; counts the ones released.
    ///
    /// The Beef counted DESTRUCTOR calls, since the server deleted a finished call's state. Here
    /// the server disposes a state that is IDisposable, which is what this counts: the same
    /// assertion about the same moment.
    private sealed class Ticket : IDisposable
    {
        private readonly Counter m_disposed;

        public Ticket(Counter disposed) => m_disposed = disposed;

        public int Number { get; init; }

        public int Entries;

        public void Dispose() => m_disposed.Value++;
    }
}
