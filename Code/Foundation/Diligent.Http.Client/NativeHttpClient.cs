using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Diligent.Net;
using Diligent.Net.Tls;

namespace Diligent.Http.Client;

/// The native HTTP client: requests on one worker thread; https through a TLS backend (none:
/// http only, an https request failing to say so), checked against the client's trust.
public sealed class NativeHttpClient : IHttpClient
{
    /// BORROWED: the application's, outliving the client.
    private readonly ITlsBackend? m_tls;
    private readonly TlsTrust m_trust;
    private readonly string m_trustedPem;

    private readonly object m_lock = new object();

    /// Set when a job is queued or the client stops.
    private readonly SemaphoreSlim m_wake = new SemaphoreSlim(0);

    private readonly List<Job> m_queue = [];
    private readonly List<Delivery> m_delivered = [];

    /// The caller's thread's alone: Send, Cancel and Pump.
    private readonly List<Stream> m_streams = [];
    private readonly List<ulong> m_cancelledInPump = [];

    private readonly Thread m_worker;

    private bool m_pumping;
    private int m_pending;
    private ulong m_current;
    private bool m_cancelCurrent;
    private bool m_stopping;
    private ulong m_nextId;

    /// <paramref name="tls"/> BORROWED, and null for http only. <paramref name="trust"/> is what
    /// an https request checks against; Roots trusts <paramref name="trustedPem"/> alone.
    public NativeHttpClient(ITlsBackend? tls, TlsTrust trust = TlsTrust.System,
        string trustedPem = "")
    {
        m_tls = tls;
        m_trust = trust;
        m_trustedPem = trustedPem ?? string.Empty;
        m_worker = new Thread(Work)
        {
            IsBackground = true,
            Name = "http client",
        };
        m_worker.Start();
    }

    public int Pending
    {
        get
        {
            lock (m_lock)
            {
                return m_pending;
            }
        }
    }

    public ulong Send(HttpClientRequest request, Action<HttpClientResponse> done)
    {
        ArgumentNullException.ThrowIfNull(request);

        Job job = new Job
        {
            Id = ++m_nextId,
            Request = request,
            Done = done,
        };

        if (request.Streamed)
        {
            // The callbacks stay on this thread; the worker only knows to stream.
            m_streams.Add(new Stream
            {
                Id = job.Id,
                OnHead = request.OnHead,
                OnBody = request.OnBody,
            });

            // The Beef NULLED them on the request it had just taken, so nothing could call them
            // off this thread. The request is the caller's here, so they are left alone and the
            // copy above is what the Pump calls.
            job.Streamed = true;
        }

        lock (m_lock)
        {
            m_queue.Add(job);
            m_pending++;
        }

        _ = m_wake.Release();
        return job.Id;
    }

    public void Cancel(ulong id)
    {
        if (m_pumping)
        {
            // Its deliveries this Pump already took go unheard.
            m_cancelledInPump.Add(id);
        }

        RemoveStream(id);

        lock (m_lock)
        {
            for (int i = 0; i < m_queue.Count; i++)
            {
                if (m_queue[i].Id == id)
                {
                    m_queue.RemoveAt(i);
                    m_pending--;
                    return;
                }
            }

            if (m_current == id)
            {
                m_cancelCurrent = true; // the worker drops it at its next step
            }

            // Its head and pieces waiting for a Pump go too; its end, if it came, ends it.
            for (int i = m_delivered.Count - 1; i >= 0; i--)
            {
                if (m_delivered[i].Id != id)
                {
                    continue;
                }

                if (m_delivered[i].Kind == DeliveryKind.Done)
                {
                    m_pending--;
                }

                m_delivered.RemoveAt(i);
            }
        }
    }

    public void Pump()
    {
        List<Delivery> ready = [];
        lock (m_lock)
        {
            ready.AddRange(m_delivered);
            m_delivered.Clear();
            foreach (Delivery d in ready)
            {
                if (d.Kind == DeliveryKind.Done)
                {
                    m_pending--;
                }
            }
        }

        // In order: each stream's head, its pieces, then its end, after which its callbacks are
        // forgotten. A request a callback cancels (m_cancelledInPump grows as they run) hears
        // nothing more.
        m_pumping = true;
        foreach (Delivery d in ready)
        {
            if (m_cancelledInPump.Contains(d.Id))
            {
                continue;
            }

            Stream? stream = FindStream(d.Id);
            switch (d.Kind)
            {
                case DeliveryKind.Head:
                    stream?.OnHead?.Invoke(d.Status, d.Headers, d.Length);
                    break;

                case DeliveryKind.Body:
                    stream?.OnBody?.Invoke(CollectionsMarshal.AsSpan(d.Piece));
                    break;

                case DeliveryKind.Done:
                default:
                    d.Job?.Done?.Invoke(d.Job.Response!);
                    RemoveStream(d.Id);
                    break;
            }
        }

        m_pumping = false;
        m_cancelledInPump.Clear();
    }

    /// Stops the worker and drops what it has not sent.
    ///
    /// The Beef did this in a destructor, which also deleted every job, response and delivery it
    /// held. Only the THREAD needs ending here, and it needs it explicitly: a worker left running
    /// would keep connecting and reading after the application let the client go.
    public void Dispose()
    {
        lock (m_lock)
        {
            if (m_stopping)
            {
                return;
            }

            m_stopping = true;
            m_queue.Clear();
        }

        _ = m_wake.Release();
        m_worker.Join();
        m_wake.Dispose();
    }

    /// Whether this hop's response is the one the caller hears: not a redirect that will be
    /// followed.
    private static bool Heard(HttpMessageParser parser, HttpClientRequest request)
    {
        int s = parser.Status;
        bool redirects = (s == 301) || (s == 302) || (s == 303) || (s == 307) || (s == 308);
        return !(redirects && (request.MaxRedirects > 0)
            && (HttpHeader.Find(parser.Headers, "Location").Length != 0));
    }

    private static bool IsRedirect(int status) =>
        (status == 301) || (status == 302) || (status == 303) || (status == 307)
            || (status == 308);

    private Stream? FindStream(ulong id)
    {
        foreach (Stream s in m_streams)
        {
            if (s.Id == id)
            {
                return s;
            }
        }

        return null;
    }

    /// The Beef kept a retired stream alive until the end of the Pump, because deleting one could
    /// free the delegate that was running. Dropping the reference is all that is needed here.
    private void RemoveStream(ulong id)
    {
        for (int i = 0; i < m_streams.Count; i++)
        {
            if (m_streams[i].Id == id)
            {
                m_streams.RemoveAt(i);
                return;
            }
        }
    }

    private void Work()
    {
        while (true)
        {
            Job? job = null;
            while (job == null)
            {
                lock (m_lock)
                {
                    if (m_stopping)
                    {
                        return;
                    }

                    if (m_queue.Count != 0)
                    {
                        job = m_queue[0];
                        m_queue.RemoveAt(0);
                        m_current = job.Id;
                        m_cancelCurrent = false;
                    }
                }

                if (job == null)
                {
                    m_wake.Wait();
                }
            }

            job.Response = new HttpClientResponse();
            Run(job.Id, job.Streamed, job.Request!, job.Response);

            lock (m_lock)
            {
                bool cancelled = m_cancelCurrent;
                m_current = 0;
                m_cancelCurrent = false;
                if (cancelled || m_stopping)
                {
                    if (cancelled)
                    {
                        m_pending--;
                    }

                    continue;
                }

                m_delivered.Add(new Delivery
                {
                    Id = job.Id,
                    Job = job,
                });
            }
        }
    }

    /// Queues a streamed response's head or a piece of its body for the next Pump.
    private void Post(Delivery d)
    {
        lock (m_lock)
        {
            if (!m_cancelCurrent)
            {
                m_delivered.Add(d);
            }
        }
    }

    private bool Cancelled()
    {
        lock (m_lock)
        {
            return m_cancelCurrent || m_stopping;
        }
    }

    /// One request to its end: each redirect a connection of its own. A streamed request's final
    /// response goes out as it arrives (a redirect's own body is never streamed).
    private void Run(ulong id, bool streamed, HttpClientRequest request,
        HttpClientResponse response)
    {
        Stopwatch clock = Stopwatch.StartNew();
        string url = request.Url;
        string method = request.Method;
        List<byte> body = [.. request.Body];

        // The request's own headers, COPIED: a hop to another origin goes without some of them.
        List<HttpHeader> headers = [.. request.Headers];

        for (int hop = 0; ; hop++)
        {
            HttpUrl at = new HttpUrl();
            if (!at.Parse(url, out string parseError))
            {
                response.Error = parseError;
                return;
            }

            HttpMessageParser parser = new HttpMessageParser(HttpMessageMode.Response,
                request.MaxResponseBytes);
            if (HttpHeader.AsciiEqualsIgnoreCase(method, "HEAD"))
            {
                parser.SetNoBody();
            }

            bool headSent = false;
            void Received(HttpMessageParser p)
            {
                if (!streamed || !p.HeadParsed || !Heard(p, request))
                {
                    return;
                }

                if (!headSent)
                {
                    headSent = true;
                    Delivery head = new Delivery
                    {
                        Kind = DeliveryKind.Head,
                        Id = id,
                        Status = p.Status,
                        Length = p.BodyLength,
                    };
                    foreach (HttpHeader header in p.Headers)
                    {
                        head.Headers.Add(new HttpHeader(header.Name, header.Value));
                    }

                    Post(head);
                }

                Delivery piece = new Delivery
                {
                    Kind = DeliveryKind.Body,
                    Id = id,
                };
                p.TakeBody(piece.Piece);
                if (piece.Piece.Count != 0)
                {
                    Post(piece);
                }
            }

            if (!Exchange(at, method, headers, body, request, clock, parser, out string error,
                Received))
            {
                response.Error = error;
                return;
            }

            Received(parser); // the last of it

            int status = parser.Status;
            string location = HttpHeader.Find(parser.Headers, "Location");
            if (IsRedirect(status) && (request.MaxRedirects > 0) && (location.Length != 0))
            {
                if (hop >= request.MaxRedirects)
                {
                    response.Error = string.Create(CultureInfo.InvariantCulture,
                        $"too many redirects (more than {request.MaxRedirects})");
                    return;
                }

                string next = at.Resolve(location);
                HttpUrl nextAt = new HttpUrl();
                if (nextAt.Parse(next, out _) && at.Secure && !nextAt.Secure)
                {
                    response.Error = string.Create(CultureInfo.InvariantCulture,
                        $"an https request was redirected to http ({next}): refused");
                    return;
                }

                // The caller's credentials are for the origin it asked: a redirect to another
                // (scheme, host or port) does not carry them, as browsers do not.
                bool sameOrigin = (nextAt.Secure == at.Secure) && (nextAt.Port == at.Port)
                    && HttpHeader.AsciiEqualsIgnoreCase(nextAt.Host, at.Host);
                if (!sameOrigin)
                {
                    for (int i = headers.Count - 1; i >= 0; i--)
                    {
                        string name = headers[i].Name;
                        if (HttpHeader.AsciiEqualsIgnoreCase(name, "Authorization")
                            || HttpHeader.AsciiEqualsIgnoreCase(name, "Proxy-Authorization")
                            || HttpHeader.AsciiEqualsIgnoreCase(name, "Cookie"))
                        {
                            headers.RemoveAt(i);
                        }
                    }
                }

                // 303, and 301/302 after a POST (as browsers do): the next request is a GET.
                if ((status == 303)
                    || (((status == 301) || (status == 302))
                        && HttpHeader.AsciiEqualsIgnoreCase(method, "POST")))
                {
                    method = "GET";
                    body.Clear();
                }

                url = next;
                continue;
            }

            response.Status = status;
            foreach (HttpHeader header in parser.Headers)
            {
                response.Headers.Add(new HttpHeader(header.Name, header.Value));
            }

            response.Body.AddRange(parser.Body);
            response.Url = url;
            return;
        }
    }

    /// One connection: the request out, the response read into <paramref name="parser"/>. False,
    /// <paramref name="error"/> saying why, when no whole response arrived.
    private bool Exchange(HttpUrl at, string method, List<HttpHeader> headers, List<byte> body,
        HttpClientRequest request, Stopwatch clock, HttpMessageParser parser, out string error,
        Action<HttpMessageParser> received)
    {
        error = string.Empty;

        if (at.Secure && (m_tls == null))
        {
            error = "https needs a TLS backend, and this client has none";
            return false;
        }

        // A line break in a header, the method or the URL would write lines the caller never meant
        // (a header injected, or a second request): refused before anything is sent.
        HttpHeader? bad = HttpHeader.FirstUnwritable(headers);
        if (bad != null)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the header '{bad.Name}' has a line break or a character a name may not have");
            return false;
        }

        if (!HttpHeader.IsWritable("Method", method) || method.Contains(' ',
            StringComparison.Ordinal))
        {
            error = "the method has a line break or a space";
            return false;
        }

        if (!HttpHeader.IsWritable("Host", at.Host) || !HttpHeader.IsWritable("Target", at.Target)
            || at.Target.Contains(' ', StringComparison.Ordinal))
        {
            error = "the URL has a line break or a space";
            return false;
        }

        // A name that does not resolve leaves the socket closed; a refused connect is the
        // stream's to say ("the connection could not be made").
        TcpSocket socket = TcpSocket.Connect(at.Host, at.Port);
        if (!socket.IsOpen)
        {
            socket.Dispose();
            error = string.Create(CultureInfo.InvariantCulture,
                $"'{at.Host}' could not be found");
            return false;
        }

        INetByteStream stream;
        if (at.Secure)
        {
            TlsClientConfig config = new TlsClientConfig
            {
                ServerName = at.Host,
                Trust = m_trust,
            };
            config.Roots.Pem = m_trustedPem;
            config.Alpn.Add("http/1.1");
            stream = new TlsStream(socket, m_tls!.CreateClient(config));
        }
        else
        {
            stream = new PlainStream(socket);
        }

        using (stream as IDisposable)
        {
            return Read(at, method, headers, body, request, clock, parser, out error, received,
                stream);
        }
    }

    private bool Read(HttpUrl at, string method, List<HttpHeader> headers, List<byte> body,
        HttpClientRequest request, Stopwatch clock, HttpMessageParser parser, out string error,
        Action<HttpMessageParser> received, INetByteStream stream)
    {
        error = string.Empty;

        // The request: its line, Host, what this client always says, the caller's own.
        StringBuilder head = new StringBuilder();
        _ = head.Append(CultureInfo.InvariantCulture, $"{method} {at.Target} HTTP/1.1\r\n");
        _ = at.DefaultPort
            ? head.Append(CultureInfo.InvariantCulture, $"Host: {at.Host}\r\n")
            : head.Append(CultureInfo.InvariantCulture, $"Host: {at.Host}:{at.Port}\r\n");

        bool userAgent = false;
        foreach (HttpHeader h in headers)
        {
            userAgent = userAgent || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "User-Agent");
        }

        if (!userAgent)
        {
            _ = head.Append("User-Agent: DiligentEngine\r\n");
        }

        _ = head.Append("Accept-Encoding: identity\r\nConnection: close\r\n");
        if ((body.Count != 0) || HttpHeader.AsciiEqualsIgnoreCase(method, "POST")
            || HttpHeader.AsciiEqualsIgnoreCase(method, "PUT")
            || HttpHeader.AsciiEqualsIgnoreCase(method, "PATCH"))
        {
            _ = head.Append(CultureInfo.InvariantCulture, $"Content-Length: {body.Count}\r\n");
        }

        foreach (HttpHeader h in headers)
        {
            // The client's own.
            if (HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Host")
                || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Content-Length")
                || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Connection"))
            {
                continue;
            }

            _ = head.Append(CultureInfo.InvariantCulture, $"{h.Name}: {h.Value}\r\n");
        }

        _ = head.Append("\r\n");

        List<byte> outgoing = [.. Encoding.UTF8.GetBytes(head.ToString()), .. body];
        if (stream.Send(CollectionsMarshal.AsSpan(outgoing)) < 0)
        {
            error = "the connection closed before the request went";
            return false;
        }

        byte[] buffer = new byte[16 * 1024];
        while (true)
        {
            if (Cancelled())
            {
                error = "cancelled";
                return false;
            }

            if (clock.Elapsed.TotalSeconds > request.TimeoutSeconds)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"timed out after {request.TimeoutSeconds} s");
                return false;
            }

            bool alive = stream.Pump();
            bool moved = false;
            while (true)
            {
                long n = stream.Receive(buffer);
                if (n > 0)
                {
                    moved = true;
                    _ = parser.Push(buffer.AsSpan(0, (int)n));
                    if (parser.State != HttpParseState.NeedMore)
                    {
                        break;
                    }

                    received(parser); // a streamed body goes out as it arrives
                    continue;
                }

                if (n < 0)
                {
                    _ = parser.OnPeerClosed();
                }

                break;
            }

            if (parser.State == HttpParseState.Complete)
            {
                return true;
            }

            if (parser.State == HttpParseState.Failed)
            {
                error = parser.TooLarge
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"the response is larger than {request.MaxResponseBytes} bytes")
                    : "the response could not be read (it ended early, or is not HTTP)";
                return false;
            }

            if (!alive)
            {
                string why = stream.Failure;
                error = why.Length == 0 ? "the connection closed before a response" : why;
                return false;
            }

            if (!moved)
            {
                Thread.Sleep(1);
            }
        }
    }

    private enum DeliveryKind : byte
    {
        Head,
        Body,
        Done,
    }

    private sealed class Job
    {
        public ulong Id;
        public HttpClientRequest? Request;
        public Action<HttpClientResponse>? Done;
        public HttpClientResponse? Response;

        /// Its head and body go out as they arrive.
        public bool Streamed;
    }

    /// What a Pump hands its caller: a streamed response's head or a piece of its body, or the end
    /// of a request.
    private sealed class Delivery
    {
        public DeliveryKind Kind = DeliveryKind.Done;
        public ulong Id;

        /// Done: the request and its response.
        public Job? Job;

        /// Head: its status and body length (-1 when not given).
        public int Status;
        public long Length = -1;

        public List<HttpHeader> Headers { get; } = [];

        /// Body.
        public List<byte> Piece { get; } = [];
    }

    /// A request's stream callbacks, kept on the caller's thread while it runs.
    private sealed class Stream
    {
        public ulong Id;
        public HttpResponseHead? OnHead;
        public HttpBodyPiece? OnBody;
    }
}
