using System;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Json;
using Diligent.Net;
using Xunit;
using HttpClient = Diligent.Http.HttpClient;
using HttpRequest = Diligent.Http.HttpRequest;
using HttpResponse = Diligent.Http.HttpResponse;

namespace Diligent.Mcp.Http.Tests;

/// The streamable HTTP binding over REAL loopback sockets.
///
/// The shape is the one Diligent.Http's own tests use: the CLIENT runs on a worker and the test
/// thread pumps the host, because the host is single threaded by contract and the client blocks.
public class McpHttpHostTests
{
    /// How many pump iterations an exchange gets. At a millisecond a turn this is seconds of
    /// patience, which loopback never needs and a loaded machine might.
    private const int PumpLimit = 5000;

    private const string Token = "sekrit";

    [Fact]
    public void AnEmptyTokenIsRefusedBeforeTheSocketOpens()
    {
        McpServer server = new McpServer();
        using McpHttpHost host = new McpHttpHost(server);

        McpHttpConfig config = McpHttpConfig.Create();
        config.Token = string.Empty;

        // A host that serves without a lock is worse than one that does not start, so this fails
        // rather than binding.
        Assert.False(host.Start(config));
        Assert.False(host.IsRunning);
        Assert.Equal(0, host.BoundPort);
    }

    [Fact]
    public void AnAuthorizedExchangeAnswersAndEveryRefusalHasItsOwnStatus()
    {
        McpServer server = new McpServer();
        server.SetServerInfo("http-host", "1.0.0");
        server.RegisterTool("ping_tool", "answers pong", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                outResult.Set("pong", JsonValue.MakeBool(true));
                return ToolOutcome.Answered;
            });

        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;
        Assert.NotEqual(0, port);

        bool done = false;
        int initStatus = -1;
        int callStatus = -1;
        int noTokenStatus = -1;
        int badTokenStatus = -1;
        int badMethodStatus = -1;
        int badPathStatus = -1;
        int notificationStatus = -1;
        string initBody = string.Empty;
        string callBody = string.Empty;

        Thread client = new Thread(() =>
        {
            initStatus = Fetch(port, Post(Token,
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}"), out initBody);

            callStatus = Fetch(port, Post(Token,
                "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\","
                + "\"params\":{\"name\":\"ping_tool\",\"arguments\":{}}}"), out callBody);

            noTokenStatus = Fetch(port, Post(string.Empty, "{}"), out _);
            badTokenStatus = Fetch(port, Post("wrong", "{}"), out _);

            HttpRequest wrongMethod = Post(Token, string.Empty);
            wrongMethod.Method = "GET";
            badMethodStatus = Fetch(port, wrongMethod, out _);

            HttpRequest elsewhere = Post(Token, "{}");
            elsewhere.Target = "/nope";
            badPathStatus = Fetch(port, elsewhere, out _);

            // A notification has no JSON-RPC response, so the transport answers for it.
            notificationStatus = Fetch(port, Post(Token,
                "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"), out _);

            done = true;
        });

        client.Start();
        PumpUntil(host, ref done);
        client.Join();

        Assert.Equal(200, initStatus);
        JsonValue initialize = JsonValue.Parse(initBody);
        Assert.Equal("http-host",
            initialize.Get("result")?.Get("serverInfo")?.Get("name")?.AsString());

        Assert.Equal(200, callStatus);
        JsonValue called = JsonValue.Parse(callBody);
        Assert.False(called.Get("result")?.Get("isError")?.AsBool());

        // Each refusal is DISTINCT, because the four mean four different things to a client.
        Assert.Equal(401, noTokenStatus);
        Assert.Equal(401, badTokenStatus);
        Assert.Equal(405, badMethodStatus);
        Assert.Equal(404, badPathStatus);
        Assert.Equal(202, notificationStatus);
    }

    [Fact]
    public void AnUnauthorizedCallerIsRefusedOnTheEventRouteToo()
    {
        McpServer server = new McpServer();
        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;

        bool done = false;
        int status = -1;

        Thread client = new Thread(() =>
        {
            HttpRequest events = Post(string.Empty, string.Empty);
            events.Method = "GET";
            events.Target = "/events";
            status = Fetch(port, events, out _);
            done = true;
        });

        client.Start();
        PumpUntil(host, ref done);
        client.Join();

        // The token guards BOTH routes: an event stream leaks as much as a tool call.
        Assert.Equal(401, status);
        Assert.Equal(0, host.ListenerCount);
    }

    [Fact]
    public void TheEventChannelConnectsBroadcastsAndIsSweptWhenThePeerGoes()
    {
        McpServer server = new McpServer();
        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;

        StringBuilder received = new StringBuilder();
        Lock receivedLock = new Lock();
        bool clientDone = false;

        Thread listener = new Thread(() =>
        {
            using TcpSocket socket = TcpSocket.Connect("127.0.0.1", port);
            for (int i = 0; (i < PumpLimit) && (socket.ConnectStatus == 0); i++)
            {
                Thread.Sleep(1);
            }

            _ = socket.Send(Encoding.ASCII.GetBytes(
                "GET /events HTTP/1.1\r\nHost: local\r\nAuthorization: Bearer sekrit\r\n\r\n"));

            byte[] buffer = new byte[2048];
            for (int i = 0; i < PumpLimit; i++)
            {
                long n = socket.Receive(buffer);
                if (n > 0)
                {
                    lock (receivedLock)
                    {
                        _ = received.Append(Encoding.Latin1.GetString(buffer, 0, (int)n));
                        if (received.ToString().Contains("data: cook done",
                            StringComparison.Ordinal))
                        {
                            break;
                        }
                    }

                    continue;
                }

                // Nothing yet: the stream is quiet, not gone.
                if (n == 0)
                {
                    Thread.Sleep(1);
                    continue;
                }

                break;
            }

            clientDone = true;
        });

        listener.Start();

        for (int i = 0; (i < PumpLimit) && (host.ListenerCount == 0); i++)
        {
            if (host.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.Equal(1, host.ListenerCount);
        Assert.Equal(1, host.Broadcast("progress", "cook done"));

        for (int i = 0; (i < PumpLimit) && !clientDone; i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        listener.Join();

        lock (receivedLock)
        {
            string text = received.ToString();
            Assert.StartsWith("HTTP/1.1 200 OK", text, StringComparison.Ordinal);

            // The comment proves the stream is live before any event exists to prove it.
            Assert.Contains(": connected", text, StringComparison.Ordinal);
            Assert.Contains("event: progress", text, StringComparison.Ordinal);
            Assert.Contains("data: cook done", text, StringComparison.Ordinal);
        }

        // The peer has gone. The sweep drops the listener within a few pumps: a WRITE alone
        // cannot notice a fresh close, because the kernel buffers it until the reset arrives.
        for (int i = 0; (i < PumpLimit) && (host.ListenerCount != 0); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(0, host.ListenerCount);
        Assert.Equal(0, host.Broadcast("progress", "anyone?"));
    }

    /// A tool that is not finished keeps the caller waiting across pumps, reported as a pending
    /// request in between so an idling host knows to keep pumping, and a later pump answers it.
    [Fact]
    public void ANotFinishedToolKeepsTheCallerWaitingAcrossPumps()
    {
        McpServer server = new McpServer();
        int calls = 0;
        server.RegisterTool("slow", "answers on its third entry", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                calls++;
                if (calls < 3)
                {
                    return ToolOutcome.NotFinished;
                }

                outResult.Set("calls", JsonValue.MakeNumber(calls));
                return ToolOutcome.Answered;
            });

        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;
        Assert.NotEqual(0, port);
        Assert.False(host.HasPendingRequest);

        bool done = false;
        int status = 0;
        string body = string.Empty;
        Thread client = new Thread(() =>
        {
            status = Fetch(port, Post(Token,
                "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\","
                + "\"params\":{\"name\":\"slow\",\"arguments\":{}}}"), out body);
            done = true;
        });

        client.Start();

        // Pumped by hand so the wait is observable.
        bool sawPending = false;
        int answered = 0;
        for (int i = 0; (i < PumpLimit) && !done; i++)
        {
            answered += host.Pump();
            if (host.HasPendingRequest)
            {
                sawPending = true;
            }

            Thread.Sleep(1);
        }

        client.Join();

        Assert.Equal(200, status);
        JsonValue response = JsonValue.Parse(body);
        Assert.Equal(5, response.Get("id")?.AsInt());
        Assert.False(response.Get("result")?.Get("isError")?.AsBool());

        string? text = response.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString();
        Assert.NotNull(text);
        JsonValue payload = JsonValue.Parse(text);
        Assert.Equal(3, payload.Get("calls")?.AsInt());
        Assert.Equal(3, calls);
        Assert.True(sawPending);
        Assert.Equal(1, answered);
        Assert.False(host.HasPendingRequest);
    }

    /// Two callers send the IDENTICAL call over their own connections while a tool is not
    /// finished: each is answered with its own call's state, the request number being the call's
    /// identity. A caller that hangs up while waiting has its call abandoned, its state released.
    [Fact]
    public void IdenticalCallsInFlightAreKeptApartAndAHangUpAbandonsItsCall()
    {
        McpServer server = new McpServer();
        Counter issued = new Counter();
        Counter disposed = new Counter();
        bool release = false;
        server.RegisterTool("ticket", "answers its own ticket once released",
            new SchemaBuilder().Build(), ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                if (!call.IsReentry)
                {
                    call.State = new Ticket(disposed) { Number = ++issued.Value };
                }

                if (!release)
                {
                    return ToolOutcome.NotFinished;
                }

                outResult.Set("ticket", JsonValue.MakeNumber(((Ticket)call.State!).Number));
                return ToolOutcome.Answered;
            });

        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;
        const string CallBody =
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"ticket\",\"arguments\":{}}}";

        bool doneA = false;
        bool doneB = false;
        string bodyA = string.Empty;
        string bodyB = string.Empty;
        Thread clientA = new Thread(() =>
        {
            _ = Fetch(port, Post(Token, CallBody), out bodyA);
            doneA = true;
        });
        Thread clientB = new Thread(() =>
        {
            _ = Fetch(port, Post(Token, CallBody), out bodyB);
            doneB = true;
        });

        clientA.Start();
        clientB.Start();

        // Both in flight at once, each with its own ticket, before either may answer.
        for (int i = 0; (i < PumpLimit) && (server.CallsInFlight < 2); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(2, server.CallsInFlight);

        // Two tickets, not one call re-entered twice.
        Assert.Equal(2, issued.Value);

        release = true;
        for (int i = 0; (i < PumpLimit) && !(doneA && doneB); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        clientA.Join();
        clientB.Join();
        Assert.Contains("\\\"ticket\\\":", bodyA, StringComparison.Ordinal);
        Assert.Contains("\\\"ticket\\\":", bodyB, StringComparison.Ordinal);

        // One answered 1, the other 2.
        Assert.NotEqual(
            bodyA.Contains("\\\"ticket\\\":1", StringComparison.Ordinal),
            bodyB.Contains("\\\"ticket\\\":1", StringComparison.Ordinal));
        Assert.Equal(0, server.CallsInFlight);
        Assert.Equal(2, disposed.Value);

        // A caller that hangs up while it waits: its call is abandoned and its state goes.
        release = false;
        TcpSocket raw = TcpSocket.Connect("127.0.0.1", port);
        string request = string.Create(CultureInfo.InvariantCulture,
            $"POST /mcp HTTP/1.1\r\nHost: 127.0.0.1\r\nAuthorization: Bearer {Token}\r\n"
            + $"Content-Type: application/json\r\nContent-Length: {CallBody.Length}\r\n\r\n"
            + $"{CallBody}");
        for (int i = 0; (i < PumpLimit) && (raw.ConnectStatus != 1); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        byte[] bytes = Encoding.ASCII.GetBytes(request);
        Assert.Equal(bytes.Length, raw.Send(bytes));
        for (int i = 0; (i < PumpLimit) && (server.CallsInFlight < 1); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        // The raw call waits.
        Assert.Equal(1, server.CallsInFlight);

        // Hang up.
        raw.Dispose();
        for (int i = 0; (i < PumpLimit) && (server.CallsInFlight > 0); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        // The hang-up abandoned it, and released its state.
        Assert.Equal(0, server.CallsInFlight);
        Assert.Equal(3, disposed.Value);
    }

    /// A call still waiting when the host stops is answered: an error result under its own id
    /// that says why, its state released, rather than a connection closed on it unexplained.
    [Fact]
    public void ACallWaitingWhenTheHostStopsIsToldWhy()
    {
        McpServer server = new McpServer();
        Counter disposed = new Counter();
        server.RegisterTool("forever", "never finishes", new SchemaBuilder().Build(),
            ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
            {
                outError = string.Empty;
                call.State ??= new Ticket(disposed);
                return ToolOutcome.NotFinished;
            });

        using McpHttpHost host = new McpHttpHost(server);
        Assert.True(host.Start(Configured()));
        ushort port = host.BoundPort;

        int status = 0;
        string body = string.Empty;
        Thread client = new Thread(() => status = Fetch(port, Post(Token,
            "{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"tools/call\","
            + "\"params\":{\"name\":\"forever\",\"arguments\":{}}}"), out body));
        client.Start();
        for (int i = 0; (i < PumpLimit) && (server.CallsInFlight < 1); i++)
        {
            _ = host.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.CallsInFlight);
        host.Stop("the project closed");
        client.Join();

        Assert.Equal(200, status);
        JsonValue response = JsonValue.Parse(body);
        Assert.Equal(11, response.Get("id")?.AsInt());
        Assert.True(response.Get("result")?.Get("isError")?.AsBool());
        Assert.Equal("the project closed, before this call finished",
            response.Get("result")?.Get("content")?.At(0)?.Get("text")?.AsString());
        Assert.Equal(0, server.CallsInFlight);
        Assert.Equal(1, disposed.Value);
    }

    private static McpHttpConfig Configured()
    {
        McpHttpConfig config = McpHttpConfig.Create();
        config.Token = Token;
        return config;
    }

    private static void PumpUntil(McpHttpHost host, ref bool done)
    {
        for (int i = 0; (i < PumpLimit) && !done; i++)
        {
            if (host.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }
    }

    /// A request carrying the bearer token, or none when the token is empty.
    private static HttpRequest Post(string token, string body)
    {
        HttpRequest request = new HttpRequest("POST", "/mcp");
        if (token.Length != 0)
        {
            request.AddHeader("Authorization",
                string.Create(CultureInfo.InvariantCulture, $"Bearer {token}"));
        }

        request.AddHeader("Content-Type", "application/json");
        request.SetBodyText(body);
        return request;
    }

    private static int Fetch(ushort port, HttpRequest request, out string outBody)
    {
        if (HttpClient.Fetch("127.0.0.1", port, request, out HttpResponse? response, out _)
            && (response != null))
        {
            outBody = response.BodyText;
            return response.Status;
        }

        outBody = string.Empty;
        return -1;
    }

    /// A count a handler's closure shares with its case.
    private sealed class Counter
    {
        public int Value;
    }

    /// What a call-aware tool keeps for its call; counts the ones released.
    ///
    /// The Beef counted DESTRUCTOR calls on a static. Here the server disposes a state that is
    /// IDisposable, and the count is per case rather than per class.
    private sealed class Ticket : IDisposable
    {
        private readonly Counter m_disposed;

        public Ticket(Counter disposed) => m_disposed = disposed;

        public int Number { get; init; }

        public void Dispose() => m_disposed.Value++;
    }
}
