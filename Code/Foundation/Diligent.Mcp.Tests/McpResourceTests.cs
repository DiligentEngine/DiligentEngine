using System;
using Diligent.Json;
using Xunit;

namespace Diligent.Mcp.Tests;

/// Resources: static registrations, dynamic providers, and the transport loop.
public class McpResourceTests
{
    [Fact]
    public void AStaticResourceListsAndReads()
    {
        McpServer server = new McpServer();
        server.RegisterResource("engine://readme", "readme", "text/markdown", "the readme",
            (out string outText, out string outError) =>
            {
                outText = "# hello";
                outError = string.Empty;
                return true;
            });

        JsonValue? listed = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/list\"}");
        Assert.NotNull(listed);
        JsonValue? entries = listed.Get("result")?.Get("resources");
        Assert.NotNull(entries);
        Assert.Equal(1, entries.Count);
        Assert.Equal("engine://readme", entries.At(0)?.Get("uri")?.AsString());
        Assert.Equal("text/markdown", entries.At(0)?.Get("mimeType")?.AsString());

        JsonValue? read = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"engine://readme\"}}");
        Assert.NotNull(read);
        JsonValue? contents = read.Get("result")?.Get("contents");
        Assert.NotNull(contents);
        Assert.Equal("# hello", contents.At(0)?.Get("text")?.AsString());
        Assert.Equal("text/markdown", contents.At(0)?.Get("mimeType")?.AsString());
    }

    [Fact]
    public void AnUnknownUriIsRefused()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"engine://nope\"}}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));
    }

    [Fact]
    public void AReadWithNoUriIsRefused()
    {
        McpServer server = new McpServer();
        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/read\",\"params\":{}}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(response));
    }

    [Fact]
    public void AFailingReaderIsAnInternalError()
    {
        McpServer server = new McpServer();
        server.RegisterResource("engine://broken", "broken", "text/plain", "fails",
            (out string outText, out string outError) =>
            {
                outText = string.Empty;
                outError = "the file is gone";
                return false;
            });

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"engine://broken\"}}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InternalError, ErrorCode(response));
        Assert.Equal("the file is gone", response.Get("error")?.Get("message")?.AsString());
    }

    [Fact]
    public void AProviderContributesADynamicSet()
    {
        McpServer server = new McpServer();
        server.RegisterResourceProvider(new ResourceProvider(
            outResources =>
            {
                outResources.Add(new Resource("scene://one", "one", "application/json",
                    "a scene"));
                outResources.Add(new Resource("scene://two", "two", "application/json",
                    "a scene"));
            },
            (string uri, out string outText, out string outError) =>
            {
                outError = string.Empty;
                if (string.Equals(uri, "scene://one", StringComparison.Ordinal))
                {
                    outText = "{\"entities\":1}";
                    return ResourceReadOutcome.Ok;
                }

                // Not this provider's uri, so the server tries the next one.
                outText = string.Empty;
                return ResourceReadOutcome.NotMine;
            }));

        JsonValue? listed = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/list\"}");
        Assert.NotNull(listed);
        Assert.Equal(2, listed.Get("result")?.Get("resources")?.Count);

        JsonValue? read = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"scene://one\"}}");
        Assert.NotNull(read);
        JsonValue? contents = read.Get("result")?.Get("contents");
        Assert.NotNull(contents);
        Assert.Equal("{\"entities\":1}", contents.At(0)?.Get("text")?.AsString());

        // The mime type comes from the provider's own listing rather than a default.
        Assert.Equal("application/json", contents.At(0)?.Get("mimeType")?.AsString());

        // A uri no provider claims is still unknown.
        JsonValue? missing = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"scene://three\"}}");
        Assert.NotNull(missing);
        Assert.Equal((long)RpcError.InvalidParams, ErrorCode(missing));
    }

    [Fact]
    public void AProviderThatClaimsAUriAndFailsIsDistinctFromOneThatDeclines()
    {
        McpServer server = new McpServer();
        server.RegisterResourceProvider(new ResourceProvider(
            outResources => { },
            (string uri, out string outText, out string outError) =>
            {
                outText = string.Empty;
                outError = "the scene did not load";
                return ResourceReadOutcome.Failed;
            }));

        // Claimed and failed is an INTERNAL error, not an unknown resource: the difference tells
        // an agent whether to fix the uri or fix the world.
        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/read\","
            + "\"params\":{\"uri\":\"scene://x\"}}");
        Assert.NotNull(response);
        Assert.Equal((long)RpcError.InternalError, ErrorCode(response));
    }

    [Fact]
    public void StaticAndDynamicEntriesBothAppearInAListing()
    {
        McpServer server = new McpServer();
        server.RegisterResource("engine://static", "static", "text/plain", "fixed",
            (out string outText, out string outError) =>
            {
                outText = string.Empty;
                outError = string.Empty;
                return true;
            });
        server.RegisterResourceProvider(new ResourceProvider(
            outResources => outResources.Add(
                new Resource("scene://live", "live", "text/plain", "moving")),
            (string uri, out string outText, out string outError) =>
            {
                outText = string.Empty;
                outError = string.Empty;
                return ResourceReadOutcome.NotMine;
            }));

        JsonValue? listed = Ask(server, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"resources/list\"}");
        Assert.NotNull(listed);
        Assert.Equal(2, listed.Get("result")?.Get("resources")?.Count);
    }

    [Fact]
    public void TheServeLoopAnswersEveryRequestAndSkipsNotifications()
    {
        McpServer server = new McpServer();
        InMemoryTransport transport = new InMemoryTransport();

        transport.Push("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}");

        // A notification in the middle produces no line, and must not shift the others.
        transport.Push("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
        transport.Push("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"ping\"}");
        transport.Push("not json at all");
        transport.Push("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"ping\"}");

        McpServe.Serve(server, transport);

        // Four in, four answered: the notification is the only silent one, and the garbage line
        // did not stop the loop.
        Assert.Equal(4, transport.OutputCount);

        JsonValue last = JsonValue.Parse(transport.Output(3));
        Assert.Equal(3, last.Get("id")?.AsInt());
    }

    [Fact]
    public void HostInfoReportsTheProcessAndBuild()
    {
        McpServer server = new McpServer();
        McpHostInfo.Register(server, "build-1234",
            outState => outState.Set("project", JsonValue.MakeString("demo")));

        JsonValue? response = Ask(server,
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"host_info\"}}");
        Assert.NotNull(response);

        string? text = response.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        Assert.Contains("build-1234", text, StringComparison.Ordinal);
        Assert.Contains("\"pid\"", text, StringComparison.Ordinal);
        Assert.Contains(McpServer.ProtocolVersion, text, StringComparison.Ordinal);

        // The host's own state is nested rather than merged, so a host cannot shadow a field.
        Assert.Contains("demo", text, StringComparison.Ordinal);
    }

    private static JsonValue? Ask(McpServer server, string request) =>
        (server.HandleLine(request, out string line) == LineState.Answered)
            ? JsonValue.Parse(line)
            : null;

    private static long ErrorCode(JsonValue response) =>
        response.Get("error")?.Get("code")?.AsInt() ?? 0;
}
