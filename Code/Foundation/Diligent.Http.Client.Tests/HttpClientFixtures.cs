using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Net;
using Diligent.Net.Tls;
using Xunit;

namespace Diligent.Http.Client.Tests;

/// What a streamed request heard: its head, its pieces joined, how many pieces, its end.
internal sealed class Heard
{
    public int Heads;
    public int Status;
    public long Length = -2;
    public int Pieces;
    public bool Done;

    public List<byte> Body { get; } = [];

    public HttpClientResponse Response { get; } = new HttpClientResponse();

    public string BodyText => Encoding.UTF8.GetString(Body.ToArray());
}

/// A server that answers each connection once, with what its answer makes of the request's head,
/// then closes; plain or TLS. Pumped on the test thread.
internal sealed class RawServer : IDisposable
{
    private readonly TcpListener m_listener = new TcpListener(0, true);
    private readonly Action<string, StringBuilder> m_answer;
    private readonly List<Connection> m_connections = [];

    /// BORROWED, null for a plain server.
    private readonly ITlsBackend? m_tls;

    private readonly string m_pem;
    private readonly string m_key;

    public RawServer(Action<string, StringBuilder> answer)
        : this(answer, null, string.Empty, string.Empty)
    {
    }

    /// With a backend and a certificate, every connection is TLS first (https).
    public RawServer(Action<string, StringBuilder> answer, ITlsBackend? tls, string pem,
        string key)
    {
        ArgumentNullException.ThrowIfNull(answer);

        m_answer = answer;
        m_tls = tls;
        m_pem = pem;
        m_key = key;
    }

    public ushort Port => m_listener.BoundPort;

    public void Pump()
    {
        for (TcpSocket? socket = m_listener.Accept(); socket != null;
            socket = m_listener.Accept())
        {
            INetByteStream stream;
            if (m_tls != null)
            {
                TlsServerConfig config = new TlsServerConfig
                {
                    CertificateChainPem = m_pem,
                    PrivateKeyPem = m_key,
                };
                stream = new TlsStream(socket, m_tls.CreateServer(config));
            }
            else
            {
                stream = new PlainStream(socket);
            }

            m_connections.Add(new Connection
            {
                Stream = stream,
            });
        }

        byte[] buffer = new byte[4096];
        foreach (Connection c in m_connections)
        {
            if (c.Answered || (c.Stream == null))
            {
                continue;
            }

            _ = c.Stream.Pump();
            for (long n = c.Stream.Receive(buffer); n > 0; n = c.Stream.Receive(buffer))
            {
                _ = c.Request.Append(Encoding.UTF8.GetString(buffer, 0, (int)n));
            }

            if (c.Request.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                StringBuilder reply = new StringBuilder();
                m_answer(c.Request.ToString(), reply);
                _ = c.Stream.Send(Encoding.UTF8.GetBytes(reply.ToString()));
                _ = c.Stream.Pump();
                c.Stream.Close();
                c.Answered = true;
            }
        }
    }

    public void Dispose()
    {
        foreach (Connection c in m_connections)
        {
            (c.Stream as IDisposable)?.Dispose();
        }

        m_connections.Clear();
        m_listener.Dispose();
    }

    private sealed class Connection
    {
        public INetByteStream? Stream;
        public bool Answered;

        public StringBuilder Request { get; } = new StringBuilder();
    }
}

/// The engine's server answering by path, and a client without TLS.
internal sealed class Bed : IDisposable
{
    public Bed()
    {
        Assert.True(Server.Start(HttpServerConfig.Create()));
        Port = Server.BoundPort;
        Server.SetHandler(request =>
        {
            LastMethod = request.Method;
            string target = request.Target;
            if (string.Equals(target, "/hello", StringComparison.Ordinal))
            {
                HttpResponse r = HttpResponse.Text(200, "text/plain", "hello there");
                r.AddHeader("X-Kind", "greeting");
                return r;
            }

            if (string.Equals(target, "/echo", StringComparison.Ordinal))
            {
                return HttpResponse.Text(200, "text/plain", string.Create(
                    CultureInfo.InvariantCulture,
                    $"{request.Method} {request.Header("Content-Type")} {request.BodyText}"));
            }

            if (string.Equals(target, "/old", StringComparison.Ordinal))
            {
                HttpResponse r = HttpResponse.Text(302, "text/plain", "");
                r.AddHeader("Location", "/hello");
                return r;
            }

            if (string.Equals(target, "/after-post", StringComparison.Ordinal))
            {
                HttpResponse r = HttpResponse.Text(303, "text/plain", "");
                r.AddHeader("Location", "hello");
                return r;
            }

            if (string.Equals(target, "/loop", StringComparison.Ordinal))
            {
                HttpResponse r = HttpResponse.Text(301, "text/plain", "");
                r.AddHeader("Location", "/loop");
                return r;
            }

            if (string.Equals(target, "/big", StringComparison.Ordinal))
            {
                return HttpResponse.Text(200, "text/plain", new string('x', 100));
            }

            if (string.Equals(target, "/never", StringComparison.Ordinal))
            {
                return null; // not yet, for as long as it is asked
            }

            return HttpResponse.Text(404, "text/plain", "not here");
        });
    }

    public HttpServer Server { get; } = new HttpServer();

    public NativeHttpClient Client { get; } = new NativeHttpClient(null);

    public string LastMethod { get; private set; } = string.Empty;

    public ushort Port { get; }

    public void Serve() => _ = Server.Pump();

    public HttpClientResponse Get(string path, int maxRedirects = 5,
        int maxBytes = 16 * 1024 * 1024, float timeout = 30.0f)
    {
        HttpClientRequest request = HttpClientRequest.Get(Loopback.Url(Port, path, false));
        request.MaxRedirects = maxRedirects;
        request.MaxResponseBytes = maxBytes;
        request.TimeoutSeconds = timeout;
        return Loopback.Fetch(Client, request, Serve);
    }

    public void Dispose()
    {
        Client.Dispose();
        Server.Dispose();
    }
}

/// Driving a client against a loopback server from the test thread.
internal static class Loopback
{
    /// Sends <paramref name="request"/> and pumps the client and <paramref name="serve"/> until
    /// its answer arrives, about ten seconds at most.
    public static HttpClientResponse Fetch(IHttpClient client, HttpClientRequest request,
        Action serve)
    {
        HttpClientResponse got = new HttpClientResponse();
        bool done = false;
        _ = client.Send(request, r =>
        {
            got.Status = r.Status;
            foreach (HttpHeader h in r.Headers)
            {
                got.Headers.Add(new HttpHeader(h.Name, h.Value));
            }

            got.Body.AddRange(r.Body);
            got.Error = r.Error;
            got.Url = r.Url;
            done = true;
        });

        for (int i = 0; i < 10000; i++)
        {
            serve();
            client.Pump();
            if (done)
            {
                break;
            }

            Thread.Sleep(1);
        }

        Assert.True(done, "an answer arrived");
        return got;
    }

    /// Pumps the client and <paramref name="server"/> until nothing is pending, about ten seconds
    /// at most.
    public static void Drain(IHttpClient client, RawServer server)
    {
        for (int i = 0; i < 10000; i++)
        {
            if (client.Pending == 0)
            {
                break;
            }

            server.Pump();
            client.Pump();
            if (client.Pending > 0)
            {
                Thread.Sleep(1);
            }
        }

        Assert.Equal(0, client.Pending);
    }

    public static string Url(ushort port, string path, bool secure) =>
        string.Create(CultureInfo.InvariantCulture,
            $"{(secure ? "https" : "http")}://{(secure ? "localhost" : "127.0.0.1")}:{port}{path}");

    /// A GET of <paramref name="url"/> streaming into <paramref name="heard"/>.
    public static HttpClientRequest Streamed(string url, Heard heard)
    {
        ArgumentNullException.ThrowIfNull(heard);

        HttpClientRequest request = HttpClientRequest.Get(url);
        request.OnHead = (status, headers, length) =>
        {
            heard.Heads++;
            heard.Status = status;
            heard.Length = length;
        };
        request.OnBody = piece =>
        {
            Assert.Equal(1, heard.Heads);
            heard.Pieces++;
            heard.Body.AddRange(piece);
        };
        return request;
    }

    /// The end of a request, kept in <paramref name="heard"/>.
    public static Action<HttpClientResponse> Ended(Heard heard)
    {
        ArgumentNullException.ThrowIfNull(heard);

        return r =>
        {
            heard.Done = true;
            heard.Response.Status = r.Status;
            heard.Response.Body.AddRange(r.Body);
            heard.Response.Error = r.Error;
        };
    }
}
