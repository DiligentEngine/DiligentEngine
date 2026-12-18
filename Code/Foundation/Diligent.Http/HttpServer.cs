using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Diligent.Core.Logging;
using Diligent.Net;

namespace Diligent.Http;

/// The pump model HTTP server.
///
/// Each Pump accepts what is pending, reads, and for every COMPLETE request calls the handler and
/// writes the response with Connection: close. Two exceptions to answer and close: an event stream
/// response writes the stream headers and hands the connection over, and a handler that answers
/// NOT YET (null) keeps the request pending on its connection and is asked again with the same
/// request on every Pump until it answers: a handler that must let its host make progress, an MCP
/// tool waiting on a background cook say. A peer that leaves while waiting is dropped. Malformed
/// input gets a 400 and a close; no handler gets a 404.
///
/// SINGLE THREADED: Start, Pump and Stop from ONE thread. Pump it from a dedicated thread or from
/// a frame loop.
public sealed class HttpServer : IDisposable
{
    /// How many one millisecond waits a partial write will tolerate. See SseStream.
    private const int SendPatience = 2000;

    private const int ReadChunk = 4096;

    private readonly List<Connection> m_connections = [];

    /// The server's own references. Dropped when a stream's peer goes or the server stops.
    private readonly List<SseStream> m_streams = [];

    private HttpServerConfig m_config = HttpServerConfig.Create();
    private TcpListener? m_listener;
    private RequestHandler? m_handler;
    private StreamHandler? m_streamHandler;

    /// The last word for a request still waiting when the server stops: what it answers is sent
    /// before the connection closes. Null, or none set: the request is abandoned instead.
    private StopHandler? m_stopHandler;

    /// Told of a request that was answered not yet and will never be answered: its peer left, or
    /// the server stopped.
    private AbandonHandler? m_abandonHandler;

    private ulong m_nextSequence;

    /// The request handler: a one shot response, the EventStream marker, or NOT YET (null). Not
    /// yet keeps the request pending on its connection, and the handler sees it again on the next
    /// Pump. A handler that waits this way keeps its own progress state and its own timeout: a
    /// server that stops pumping and a handler that never answers look the same to the peer.
    public delegate HttpResponse? RequestHandler(HttpRequest request);

    public delegate void StreamHandler(HttpRequest request, SseStream stream);

    public delegate void AbandonHandler(HttpRequest request);

    public delegate HttpResponse? StopHandler(HttpRequest request);

    public bool IsRunning => m_listener != null;

    public ushort BoundPort => (m_listener != null) ? m_listener.BoundPort : (ushort)0;

    /// The bound address, packed as NetAddress.PackIPv4 packs it; nought is every interface.
    public uint BoundIp => (m_listener != null) ? m_listener.BoundIp : 0;

    /// Requests whose handler answered not yet and that are still waiting. A host whose loop
    /// sleeps when idle must keep pumping while this is non zero.
    public int PendingRequestCount
    {
        get
        {
            int pending = 0;
            foreach (Connection connection in m_connections)
            {
                if (connection.Pending)
                {
                    pending++;
                }
            }

            return pending;
        }
    }

    public bool Start(HttpServerConfig config)
    {
        Stop();
        m_config = config;

        TcpListener listener = new TcpListener(config.Port, config.LoopbackOnly);
        if (!listener.IsOpen)
        {
            listener.Dispose();
            return false;
        }

        m_listener = listener;
        return true;
    }

    public void Stop()
    {
        foreach (Connection connection in m_connections)
        {
            // A waiting peer hears that it will not be answered rather than seeing the connection
            // close on it unexplained.
            HttpResponse? last = (connection.Pending && (connection.Request != null)
                && (m_stopHandler != null)) ? m_stopHandler(connection.Request) : null;
            if (last != null)
            {
                WriteResponse(connection.Socket!, last);
            }
            else
            {
                NotifyAbandoned(connection);
            }

            connection.Dispose();
        }

        m_connections.Clear();

        // Closed, and the server's reference dropped: the consumer's own reference stays valid and
        // its writes turn into no-ops, which is what lets a consumer outlive the server without
        // checking.
        foreach (SseStream stream in m_streams)
        {
            stream.Close();
        }

        m_streams.Clear();

        m_listener?.Dispose();
        m_listener = null;
    }

    /// The request handler, for one-shot responses and for the event stream marker. Setting a
    /// second one replaces the first.
    public void SetHandler(RequestHandler? handler) => m_handler = handler;

    /// Called for a pending request (one the handler answered not yet) that will not be handed
    /// back: its peer left while it waited, or the server stopped.
    public void SetAbandonHandler(AbandonHandler? handler) => m_abandonHandler = handler;

    /// Called, as the server stops, for each request still waiting: what it answers is sent, and
    /// the request counts as answered rather than abandoned; null abandons it.
    public void SetStopHandler(StopHandler? handler) => m_stopHandler = handler;

    /// Called when a handler answered with the event stream marker. The consumer keeps the stream
    /// for as long as it likes.
    public void SetStreamHandler(StreamHandler? handler) => m_streamHandler = handler;

    /// One pump: accept, read, dispatch, write. Returns how many requests were ANSWERED, so a
    /// caller can sleep briefly on nought rather than spinning. A request answered not yet counts
    /// when it is finally answered, not on the pumps it waits.
    public int Pump()
    {
        if (m_listener == null)
        {
            return 0;
        }

        AcceptPending();
        int completed = ServiceConnections();
        SweepStreams();
        return completed;
    }

    public void Dispose() => Stop();

    /// Writes the status line, the handler's headers, the framing headers and the body.
    private static void WriteResponse(TcpSocket socket, HttpResponse response)
    {
        StringBuilder head = new StringBuilder();
        _ = head.Append("HTTP/1.1 ").Append(response.Status).Append(' ')
            .Append(HttpStatus.Text(response.Status)).Append("\r\n");
        foreach (HttpHeader header in response.Headers)
        {
            if (!HttpHeader.IsWritable(header.Name, header.Value))
            {
                // Written, it would end the head early and put what follows in as headers or body.
                GlobalLogger.Log(LogLevel.Warning,
                    $"Http: a response header '{header.Name}' left out: it has a line break");
                continue;
            }

            _ = head.Append(header.Name).Append(": ").Append(header.Value).Append("\r\n");
        }

        // Written HERE and not by the handler: the length has to match the body actually sent, and
        // this is the only place that knows both.
        _ = head.Append("Content-Length: ").Append(response.Body.Count).Append("\r\n");
        _ = head.Append("Connection: close\r\n\r\n");

        List<byte> wire = [];
        wire.AddRange(Encoding.UTF8.GetBytes(head.ToString()));
        wire.AddRange(response.Body);

        byte[] bytes = wire.ToArray();
        int sent = 0;
        int patience = SendPatience;
        while (sent < bytes.Length)
        {
            long n = socket.Send(bytes.AsSpan(sent));
            if (n < 0)
            {
                return;
            }

            if (n == 0)
            {
                patience--;
                if (patience <= 0)
                {
                    return;
                }

                Thread.Sleep(1);
                continue;
            }

            sent += (int)n;
        }
    }

    private void NotifyAbandoned(Connection connection)
    {
        if (connection.Pending && (connection.Request != null) && (m_abandonHandler != null))
        {
            m_abandonHandler(connection.Request);
        }
    }

    private void AcceptPending()
    {
        while (true)
        {
            TcpSocket? accepted = m_listener!.Accept();
            if (accepted == null)
            {
                break;
            }

            // Past the cap the socket is simply dropped, which closes it: a refusal the peer sees
            // immediately rather than a queue that grows without bound.
            if (m_connections.Count >= m_config.MaxConnections)
            {
                accepted.Dispose();
                continue;
            }

            m_connections.Add(new Connection(accepted, m_config.MaxBodyBytes));
        }
    }

    private int ServiceConnections()
    {
        int completed = 0;
        byte[] buffer = new byte[ReadChunk];

        for (int i = 0; i < m_connections.Count;)
        {
            Connection connection = m_connections[i];
            bool done = false;

            if (connection.Pending)
            {
                // A request answered not yet. The peer has nothing more to say on a one shot
                // connection, so the read only probes whether it is still there; then the handler
                // is asked again.
                if (connection.Socket!.Receive(buffer) < 0)
                {
                    NotifyAbandoned(connection);

                    // The peer left while waiting, so there is nobody to answer.
                    done = true;
                }
                else if (Dispatch(connection))
                {
                    completed++;
                    done = true;
                }
            }
            else
            {
                while (true)
                {
                    long n = connection.Socket!.Receive(buffer);
                    if (n > 0)
                    {
                        HttpParseState state = connection.Parser.Push(buffer.AsSpan(0, (int)n));
                        if (state == HttpParseState.Complete)
                        {
                            TakeRequest(connection);
                            if (Dispatch(connection))
                            {
                                completed++;
                                done = true;
                            }

                            break;
                        }

                        if (state == HttpParseState.Failed)
                        {
                            WriteResponse(connection.Socket, HttpResponse.Text(400, "text/plain",
                                "malformed HTTP request"));
                            done = true;
                            break;
                        }

                        continue;
                    }

                    // Would block: keep the connection and try again next pump.
                    if (n == 0)
                    {
                        break;
                    }

                    // The peer closed before finishing a request.
                    done = true;
                    break;
                }
            }

            if (done)
            {
                connection.Dispose();
                m_connections.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        return completed;
    }

    /// Drops streams whose peer has gone. POLLED rather than inferred from the last write, for the
    /// reason SseStream.PollLive explains.
    private void SweepStreams()
    {
        for (int i = 0; i < m_streams.Count;)
        {
            if (!m_streams[i].PollLive())
            {
                m_streams.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    /// Moves the parser's complete request onto the connection, where it stays while the handler
    /// answers not yet.
    private void TakeRequest(Connection connection)
    {
        HttpRequest request = new HttpRequest
        {
            Sequence = ++m_nextSequence,
            Method = connection.Parser.Method,
            Target = connection.Parser.Target,
        };

        foreach (HttpHeader header in connection.Parser.Headers)
        {
            request.Headers.Add(new HttpHeader(header.Name, header.Value));
        }

        request.Body.AddRange(connection.Parser.Body);
        connection.Request = request;
        connection.Pending = true;
    }

    /// Hands the connection's pending request to the handler. True when it was answered, or handed
    /// to a stream, and the connection is finished with; false when the handler answered not yet
    /// and the request stays pending.
    private bool Dispatch(Connection connection)
    {
        HttpRequest request = connection.Request!;
        HttpResponse? response = (m_handler != null)
            ? m_handler(request)
            : HttpResponse.Text(404, "text/plain", "no handler registered");
        if (response == null)
        {
            // Not yet: the handler sees the same request next Pump.
            return false;
        }

        connection.Pending = false;

        if (!response.EventStream)
        {
            WriteResponse(connection.Socket!, response);
            return true;
        }

        byte[] head = Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\n"
            + "Content-Type: text/event-stream\r\n"
            + "Cache-Control: no-store\r\n"
            + "Connection: close\r\n\r\n");

        if (connection.Socket!.Send(head) != head.Length)
        {
            return true;
        }

        // The connection is handed to the stream, so the Connection must not dispose it.
        SseStream stream = new SseStream(connection.Socket);
        connection.Release();
        m_streams.Add(stream);

        m_streamHandler?.Invoke(request, stream);
        return true;
    }

    /// One accepted connection and the parse in progress on it.
    private sealed class Connection : IDisposable
    {
        public Connection(TcpSocket socket, int maxBodyBytes)
        {
            Socket = socket;
            Parser = new HttpMessageParser(HttpMessageMode.Request, maxBodyBytes);
        }

        public TcpSocket? Socket { get; private set; }

        public HttpMessageParser Parser { get; }

        /// The parsed request, valid while Pending.
        public HttpRequest? Request { get; set; }

        /// A complete request awaits its answer, not yet given.
        public bool Pending { get; set; }

        /// Gives the socket up without closing it: an event stream took it over.
        public void Release() => Socket = null;

        public void Dispose() => Socket?.Dispose();
    }
}
