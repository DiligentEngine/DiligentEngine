using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Diligent.Http;

namespace Diligent.Mcp.Http;

/// How the host binds and what it accepts as proof of trust.
public struct McpHttpConfig
{
    /// Nought lets the operating system choose; read BoundPort after Start.
    public ushort Port;

    /// REQUIRED. Start refuses an empty one, because localhost is the boundary and this is the
    /// lock: without it anything on the machine could drive the editor.
    public string Token;

    /// Every field's default is its zero here, so this is what `default` already gives. It exists
    /// because its siblings have one and a field with a non-zero default would otherwise be read
    /// as zero at every call site that wrote `default`.
    public static McpHttpConfig Create() => new McpHttpConfig
    {
        Port = 0,
        Token = string.Empty,
    };
}

/// The MCP streamable HTTP binding: the SAME McpServer registry the stdio host serves, over
/// Diligent.Http. Localhost plus a bearer token is the trust decision.
///
/// A satellite of Diligent.Mcp, so the protocol core stays transport free.
///
/// The surface:
///   POST /mcp     one JSON-RPC message per request, the body being the line. The response is the
///                 200 body; a notification, having no response, answers 202.
///   GET  /events  the Server-Sent Events channel for server initiated traffic. Broadcast sends
///                 to every listener; a `: connected` comment confirms the stream.
///   anything else 404. The wrong method on a known route is 405, and a missing or wrong token is
///                 401 on BOTH routes.
///
/// Pump from ONE thread, the same one throughout. Handlers run synchronously inside it, so a tool
/// may touch that thread's state; Broadcast is safe from it too.
///
/// The McpServer must outlive the host.
public sealed class McpHttpHost : IDisposable
{
    private readonly McpServer m_server;
    private readonly HttpServer m_http = new HttpServer();

    /// The streams this host is listening on.
    ///
    /// The Beef took its OWN reference on each with AddRef, because the HTTP server held one too
    /// and dropped it on its own schedule. Holding the stream in this list IS that reference, and
    /// a sweep on either side now leaves the other side's reference intact by construction.
    private readonly List<SseStream> m_listeners = [];

    /// Why the host is stopping, for the calls it ends unfinished.
    private string m_stopReason = "the MCP host stopped";

    private string m_token = string.Empty;

    public McpHttpHost(McpServer server) => m_server = server;

    public bool IsRunning => m_http.IsRunning;

    public ushort BoundPort => m_http.BoundPort;

    public int ListenerCount => m_listeners.Count;

    /// A tool call is waiting on a tool that is not finished. A host that idles must keep pumping
    /// until it is answered.
    public bool HasPendingRequest => m_http.PendingRequestCount > 0;

    /// Binds and starts serving. False on an empty token, which is refused BEFORE the socket
    /// opens: a host that serves without a lock is worse than one that does not start.
    public bool Start(McpHttpConfig config)
    {
        if (string.IsNullOrEmpty(config.Token))
        {
            return false;
        }

        m_token = config.Token;

        HttpServerConfig httpConfig = HttpServerConfig.Create();
        httpConfig.Port = config.Port;
        if (!m_http.Start(httpConfig))
        {
            return false;
        }

        m_http.SetHandler(Handle);

        // A call waiting on a tool whose caller left ends there: the tool's state for it goes.
        m_http.SetAbandonHandler(request => m_server.AbandonCall(request.Sequence));

        // A call still waiting when the host stops ends with an error saying why, so its agent is
        // told rather than left with a closed connection.
        m_http.SetStopHandler(request =>
        {
            string? line = m_server.StopCall(request.Sequence, request.BodyText,
                $"{m_stopReason}, before this call finished");
            return (line != null) ? HttpResponse.Json(200, line) : null;
        });
        m_http.SetStreamHandler((request, stream) =>
        {
            // Confirmed immediately: a client treats the first bytes as proof the stream is live,
            // and waits otherwise.
            _ = stream.WriteComment("connected");
            m_listeners.Add(stream);
        });

        return true;
    }

    public void Stop() => Stop("the MCP host stopped");

    /// Stops, answering each call still waiting with an error that gives `why` ("the project
    /// closed").
    public void Stop(string why)
    {
        m_stopReason = why;
        foreach (SseStream listener in m_listeners)
        {
            listener.Close();
        }

        m_listeners.Clear();
        m_http.Stop();
    }

    /// One pump of the underlying server: accept, read, dispatch, write. Returns the requests
    /// completed this call, so a caller can sleep briefly on nought rather than spin.
    public int Pump()
    {
        int completed = m_http.Pump();

        // Sweep listeners whose peer has gone. POLLED rather than inferred from the last write,
        // for the reason SseStream.PollLive gives.
        for (int i = 0; i < m_listeners.Count;)
        {
            if (m_listeners[i].PollLive())
            {
                i++;
                continue;
            }

            m_listeners.RemoveAt(i);
        }

        return completed;
    }

    /// Sends one event to every connected listener, returning how many received it. A stream whose
    /// write fails has lost its peer and is dropped.
    public int Broadcast(string eventName, string data)
    {
        int delivered = 0;
        for (int i = 0; i < m_listeners.Count;)
        {
            if (m_listeners[i].WriteEvent(eventName, data))
            {
                delivered++;
                i++;
                continue;
            }

            m_listeners.RemoveAt(i);
        }

        return delivered;
    }

    public void Dispose()
    {
        Stop();
        m_http.Dispose();
    }

    // ---- Handling ----------------------------------------------------------------------------

    private HttpResponse? Handle(HttpRequest request)
    {
        // Checked FIRST, and on every route: an unauthorised caller learns nothing about what the
        // host serves.
        if (!Authorized(request))
        {
            return HttpResponse.Json(401, "{\"error\":\"missing or invalid bearer token\"}");
        }

        if (string.Equals(request.Target, "/mcp", StringComparison.Ordinal))
        {
            if (!string.Equals(request.Method, "POST", StringComparison.Ordinal))
            {
                return HttpResponse.Json(405,
                    "{\"error\":\"POST one JSON-RPC message per request\"}");
            }

            // The request's number is the call's identity: the same each time an unfinished call
            // comes back, and different for two identical calls in flight at once.
            switch (m_server.HandleLine(request.BodyText, out string line, request.Sequence))
            {
                case LineState.Notification:

                    // Accepted, with nothing to say.
                    return new HttpResponse { Status = 202 };

                case LineState.NotFinished:

                    // The tool asked to be re-entered: NOT YET, so the request waits on its
                    // connection and comes back through here on the next Pump.
                    return null;

                default:
                    return HttpResponse.Json(200, line);
            }
        }

        if (string.Equals(request.Target, "/events", StringComparison.Ordinal))
        {
            return string.Equals(request.Method, "GET", StringComparison.Ordinal)
                ? HttpResponse.EventStreamResponse()
                : HttpResponse.Json(405, "{\"error\":\"GET opens the event stream\"}");
        }

        return HttpResponse.Json(404,
            "{\"error\":\"unknown endpoint - POST /mcp or GET /events\"}");
    }

    /// Whether the request carries this host's token. A refusal is logged with why (no header, not
    /// a bearer token, a different token, and the length of what came), never the token itself:
    /// a client refused while it believes it holds the token learns which of those it is.
    private bool Authorized(HttpRequest request)
    {
        const string Prefix = "Bearer ";
        string authorization = request.Header("Authorization");
        string why;
        if (authorization.Length == 0)
        {
            why = "it carried no Authorization header";
        }
        else if (!authorization.StartsWith(Prefix, StringComparison.Ordinal))
        {
            why = "its Authorization header is not a bearer token";
        }
        else if (!string.Equals(authorization[Prefix.Length..], m_token, StringComparison.Ordinal))
        {
            // Each token named by the start of its hash, which says nothing of the token: enough
            // to tell which side differs from the token file.
            why = $"its token is not this host's (hash {HashStart(authorization[Prefix.Length..])} "
                + $"against {HashStart(m_token)})";
        }
        else
        {
            return true;
        }

        GlobalLogger.Log(LogLevel.Warning, $"MCP: refused a request to '{request.Target}': {why}");
        return false;
    }

    private static string HashStart(string text) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(text)))[..8];
}
