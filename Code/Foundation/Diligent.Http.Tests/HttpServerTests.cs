using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Net;
using Xunit;
using static Diligent.Http.Tests.HttpParserTests;

namespace Diligent.Http.Tests;

/// The server and client over real loopback sockets.
///
/// The shape is always the same: the CLIENT runs on a worker and the TEST THREAD pumps the server,
/// because the server is single threaded by contract and the client blocks.
public class HttpServerTests
{
    /// How many pump iterations to give an exchange. At a millisecond a turn this is seconds of
    /// patience, which loopback never needs and a wedged machine might.
    private const int PumpLimit = 5000;

    [Fact]
    public void AOneShotExchangeAnswersAndAMissingRouteIs404()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;
        Assert.NotEqual(0, port);

        // A local tool's server: loopback by default.
        Assert.Equal(NetAddress.PackIPv4(System.Net.IPAddress.Loopback), server.BoundIp);

        server.SetHandler(request =>
            string.Equals(request.Target, "/echo", StringComparison.Ordinal)
                ? HttpResponse.Json(200, string.Create(CultureInfo.InvariantCulture,
                    $"{{\"method\":\"{request.Method}\",\"size\":{request.Body.Count}}}"))
                : HttpResponse.Text(404, "text/plain", "not here"));

        bool done = false;
        HttpResponse? echo = null;
        HttpResponse? missing = null;

        Thread client = new Thread(() =>
        {
            HttpRequest post = new HttpRequest("POST", "/echo");
            post.AddHeader("Content-Type", "application/json");
            post.SetBodyText("xxxxx");
            if (HttpClient.Fetch("127.0.0.1", port, post, out HttpResponse? posted, out _))
            {
                echo = posted;
            }

            HttpRequest get = new HttpRequest("GET", "/nope");
            if (HttpClient.Fetch("127.0.0.1", port, get, out HttpResponse? fetched, out _))
            {
                missing = fetched;
            }

            done = true;
        });

        client.Start();
        PumpUntil(server, ref done);
        client.Join();

        Assert.NotNull(echo);
        Assert.Equal(200, echo.Status);

        // The header the handler set survives, and reads back case insensitively.
        Assert.Equal("application/json", echo.Header("content-type"));
        Assert.Equal("{\"method\":\"POST\",\"size\":5}", echo.BodyText);

        Assert.NotNull(missing);
        Assert.Equal(404, missing.Status);
    }

    [Fact]
    public void NoHandlerAnswers404()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;

        bool done = false;
        HttpResponse? response = null;
        Thread client = new Thread(() =>
        {
            HttpRequest get = new HttpRequest("GET", "/anything");
            if (HttpClient.Fetch("127.0.0.1", port, get, out HttpResponse? got, out _))
            {
                response = got;
            }

            done = true;
        });

        client.Start();
        PumpUntil(server, ref done);
        client.Join();

        Assert.NotNull(response);
        Assert.Equal(404, response.Status);
    }

    [Fact]
    public void GarbageAnswers400AndTheServerSurvivesIt()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;
        server.SetHandler(request => HttpResponse.Text(200, "text/plain", "fine"));

        bool done = false;
        int status = 0;
        Thread rawClient = new Thread(() =>
        {
            using TcpSocket raw = ConnectRaw(port);
            _ = raw.Send(Bytes("complete garbage\r\n\r\n"));

            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response);
            byte[] buffer = new byte[1024];
            for (int i = 0; i < PumpLimit; i++)
            {
                long n = raw.Receive(buffer);
                if (n > 0)
                {
                    if (parser.Push(buffer.AsSpan(0, (int)n)) == HttpParseState.Complete)
                    {
                        break;
                    }

                    continue;
                }

                if (n == 0)
                {
                    Thread.Sleep(1);
                    continue;
                }

                _ = parser.OnPeerClosed();
                break;
            }

            status = parser.Status;
            done = true;
        });

        rawClient.Start();
        PumpUntil(server, ref done);
        rawClient.Join();

        Assert.Equal(400, status);

        // And the server is still serving: a malformed peer closes its own connection and takes
        // nothing else with it.
        bool secondDone = false;
        HttpResponse? after = null;
        Thread client = new Thread(() =>
        {
            HttpRequest get = new HttpRequest("GET", "/still-here");
            if (HttpClient.Fetch("127.0.0.1", port, get, out HttpResponse? got, out _))
            {
                after = got;
            }

            secondDone = true;
        });

        client.Start();
        PumpUntil(server, ref secondDone);
        client.Join();

        Assert.NotNull(after);
        Assert.Equal(200, after.Status);
    }

    [Fact]
    public void AnEventStreamStaysOpenAndDeliversWhatIsWritten()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;

        server.SetHandler(request => HttpResponse.EventStreamResponse());

        SseStream? held = null;

        // The Beef called AddRef here, so the consumer's reference outlived the server's sweep.
        // Holding the object IS that reference.
        server.SetStreamHandler((request, stream) => held = stream);

        StringBuilder received = new StringBuilder();
        Lock receivedLock = new Lock();
        bool clientDone = false;

        Thread client = new Thread(() =>
        {
            using TcpSocket raw = ConnectRaw(port);
            _ = raw.Send(Bytes("GET /events HTTP/1.1\r\nHost: local\r\n\r\n"));

            byte[] buffer = new byte[2048];
            for (int i = 0; i < PumpLimit; i++)
            {
                long n = raw.Receive(buffer);
                if (n > 0)
                {
                    lock (receivedLock)
                    {
                        _ = received.Append(Encoding.Latin1.GetString(buffer, 0, (int)n));

                        // Two events means two blank line terminators.
                        int terminators = 0;
                        string soFar = received.ToString();
                        for (int c = 0; (c + 1) < soFar.Length; c++)
                        {
                            if ((soFar[c] == '\n') && (soFar[c + 1] == '\n'))
                            {
                                terminators++;
                            }
                        }

                        if (terminators >= 2)
                        {
                            break;
                        }
                    }

                    continue;
                }

                if (n == 0)
                {
                    Thread.Sleep(1);
                    continue;
                }

                break;
            }

            clientDone = true;
        });

        client.Start();

        // Pump until the handler has been handed the stream.
        for (int i = 0; (i < PumpLimit) && (held == null); i++)
        {
            if (server.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.NotNull(held);
        Assert.True(held.IsOpen);

        Assert.True(held.WriteEvent("progress", "cooking 1/2"));
        Assert.True(held.WriteEvent("progress", "cooking 2/2"));

        PumpUntil(server, ref clientDone);
        client.Join();

        lock (receivedLock)
        {
            // The stream headers went first, then the events, on ONE connection that was never
            // closed between them.
            string text = received.ToString();
            Assert.Contains("text/event-stream", text, StringComparison.Ordinal);
            Assert.Contains("event: progress", text, StringComparison.Ordinal);
            Assert.Contains("data: cooking 1/2", text, StringComparison.Ordinal);
            Assert.Contains("data: cooking 2/2", text, StringComparison.Ordinal);
        }

        held.Close();
    }

    [Fact]
    public void AMultiLineEventBecomesOneDataFieldPerLine()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;
        server.SetHandler(request => HttpResponse.EventStreamResponse());

        SseStream? held = null;
        server.SetStreamHandler((request, stream) => held = stream);

        StringBuilder received = new StringBuilder();
        Lock receivedLock = new Lock();
        bool clientDone = false;

        Thread client = new Thread(() =>
        {
            using TcpSocket raw = ConnectRaw(port);
            _ = raw.Send(Bytes("GET /events HTTP/1.1\r\nHost: local\r\n\r\n"));

            byte[] buffer = new byte[2048];
            for (int i = 0; i < PumpLimit; i++)
            {
                long n = raw.Receive(buffer);
                if (n > 0)
                {
                    lock (receivedLock)
                    {
                        _ = received.Append(Encoding.Latin1.GetString(buffer, 0, (int)n));
                        if (received.ToString().Contains("data: second",
                            StringComparison.Ordinal))
                        {
                            break;
                        }
                    }

                    continue;
                }

                if (n == 0)
                {
                    Thread.Sleep(1);
                    continue;
                }

                break;
            }

            clientDone = true;
        });

        client.Start();

        for (int i = 0; (i < PumpLimit) && (held == null); i++)
        {
            if (server.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.NotNull(held);

        // A raw newline inside a field would end the event early, so each line gets its own data
        // field.
        Assert.True(held.WriteEvent("", "first\nsecond"));

        PumpUntil(server, ref clientDone);
        client.Join();

        lock (receivedLock)
        {
            string text = received.ToString();
            Assert.Contains("data: first", text, StringComparison.Ordinal);
            Assert.Contains("data: second", text, StringComparison.Ordinal);

            // No name was given, so no event line was written.
            Assert.DoesNotContain("event: ", text, StringComparison.Ordinal);
        }

        held.Close();
    }

    [Fact]
    public void FetchingAClosedPortReportsAReason()
    {
        HttpRequest request = new HttpRequest("GET", "/");

        // Port one is privileged and nothing is listening, so this cannot connect.
        Assert.False(HttpClient.Fetch("127.0.0.1", 1, request, out HttpResponse? response,
            out string reason, 200));
        Assert.Null(response);
        Assert.NotEmpty(reason);
    }

    /// A handler that answers NOT YET keeps the request pending on its connection and sees it
    /// again every pump until it answers; a peer that leaves while waiting is dropped without ever
    /// being answered.
    [Fact]
    public void ANotYetRequestIsAskedAgainEveryPumpAndADepartedPeerIsDropped()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;
        Assert.NotEqual(0, port);

        int calls = 0;
        int answerOnCall = 3;

        // The request's number on each dispatch, and the numbers the server abandoned.
        List<ulong> sequences = [];
        List<ulong> abandoned = [];
        server.SetAbandonHandler(request => abandoned.Add(request.Sequence));
        server.SetHandler(request =>
        {
            calls++;
            sequences.Add(request.Sequence);
            if (calls < answerOnCall)
            {
                // Not yet.
                return null;
            }

            return HttpResponse.Json(200, string.Create(CultureInfo.InvariantCulture,
                $"{{\"calls\":{calls},\"target\":\"{request.Target}\"}}"));
        });

        // The client blocks on one GET; the handler says not yet twice and answers on the third
        // pump.
        bool done = false;
        HttpResponse? outcome = null;
        Thread client = new Thread(() =>
        {
            HttpRequest get = new HttpRequest("GET", "/wait");
            if (HttpClient.Fetch("127.0.0.1", port, get, out HttpResponse? got, out _))
            {
                outcome = got;
            }

            done = true;
        });

        client.Start();

        // Pumped by hand so the wait is observable: a pump whose handler says not yet answers
        // nothing and leaves exactly one request pending.
        bool sawPending = false;
        int answered = 0;
        for (int i = 0; (i < PumpLimit) && !done; i++)
        {
            answered += server.Pump();
            if (server.PendingRequestCount == 1)
            {
                sawPending = true;
            }

            Thread.Sleep(1);
        }

        client.Join();

        Assert.NotNull(outcome);
        Assert.Equal(200, outcome.Status);
        Assert.Equal("{\"calls\":3,\"target\":\"/wait\"}", outcome.BodyText);
        Assert.Equal(3, calls);
        Assert.True(sawPending);

        // A request counts once, when it is finally answered.
        Assert.Equal(1, answered);
        Assert.Equal(0, server.PendingRequestCount);

        // It kept its number across its re-dispatches, and answered, it was not abandoned.
        Assert.Equal(3, sequences.Count);
        Assert.NotEqual(0ul, sequences[0]);
        Assert.Equal(sequences[0], sequences[1]);
        Assert.Equal(sequences[0], sequences[2]);
        Assert.Empty(abandoned);

        // A peer that sends a request and leaves while the handler keeps saying not yet is
        // dropped: the pending count returns to nought without the handler ever answering.
        calls = 0;
        answerOnCall = int.MaxValue;
        Thread departing = new Thread(() =>
        {
            TcpSocket raw = ConnectRaw(port);
            _ = raw.Send(Bytes("GET /gone HTTP/1.1\r\nHost: x\r\n\r\n"));

            // Closes it.
            raw.Dispose();
        });

        departing.Start();
        departing.Join();

        bool dropped = false;
        for (int i = 0; (i < PumpLimit) && !dropped; i++)
        {
            _ = server.Pump();
            dropped = (calls > 0) && (server.PendingRequestCount == 0);
            Thread.Sleep(1);
        }

        Assert.True(dropped);
        Assert.True(calls >= 1);

        // The handler is told the departed request will never be answered, by its own number, a
        // new one.
        Assert.True(abandoned.Count == 1,
            string.Create(CultureInfo.InvariantCulture, $"{abandoned.Count} abandoned"));
        Assert.Equal(sequences[^1], abandoned[0]);
        Assert.True(abandoned[0] > sequences[0]);

        // A request still waiting when the server stops is abandoned too.
        bool stoppedDone = false;
        Thread waiting = new Thread(() =>
        {
            HttpRequest get = new HttpRequest("GET", "/stop");

            // The stop closes the connection unanswered.
            _ = HttpClient.Fetch("127.0.0.1", port, get, out _, out _);
            stoppedDone = true;
        });

        waiting.Start();
        for (int i = 0; (i < PumpLimit) && (server.PendingRequestCount == 0); i++)
        {
            _ = server.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.PendingRequestCount);
        server.Stop();
        waiting.Join();
        Assert.True(stoppedDone);

        // The request a stop drops is abandoned too.
        Assert.Equal(2, abandoned.Count);
    }

    [Fact]
    public void ARequestWaitingWhenTheServerStopsGetsTheStopHandlersAnswer()
    {
        using HttpServer server = new HttpServer();
        Assert.True(server.Start(HttpServerConfig.Create()));
        ushort port = server.BoundPort;

        List<ulong> abandoned = [];
        server.SetAbandonHandler(request => abandoned.Add(request.Sequence));
        server.SetHandler(_ => null);
        server.SetStopHandler(request => HttpResponse.Json(503,
            string.Create(CultureInfo.InvariantCulture, $"{{\"stopped\":\"{request.Target}\"}}")));

        HttpResponse? outcome = null;
        Thread client = new Thread(() =>
        {
            if (HttpClient.Fetch("127.0.0.1", port, new HttpRequest("GET", "/wait"),
                out HttpResponse? got, out _))
            {
                outcome = got;
            }
        });

        client.Start();
        for (int i = 0; (i < PumpLimit) && (server.PendingRequestCount == 0); i++)
        {
            _ = server.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, server.PendingRequestCount);
        server.Stop();
        client.Join();

        // Answered by the stop, so not abandoned.
        Assert.NotNull(outcome);
        Assert.Equal(503, outcome.Status);
        Assert.Equal("{\"stopped\":\"/wait\"}", outcome.BodyText);
        Assert.Empty(abandoned);
    }

    /// Pumps until the flag flips or the patience runs out.
    private static void PumpUntil(HttpServer server, ref bool done)
    {
        for (int i = 0; (i < PumpLimit) && !done; i++)
        {
            if (server.Pump() == 0)
            {
                Thread.Sleep(1);
            }
        }
    }

    /// Connects and waits for the non blocking connect to settle.
    private static TcpSocket ConnectRaw(ushort port)
    {
        TcpSocket socket = TcpSocket.Connect("127.0.0.1", port);
        for (int i = 0; (i < PumpLimit) && (socket.ConnectStatus == 0); i++)
        {
            Thread.Sleep(1);
        }

        return socket;
    }
}
