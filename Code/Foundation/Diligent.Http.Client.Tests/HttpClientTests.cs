using System;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Net;
using Diligent.Net.Tls;
using Diligent.Net.Tls.MbedTls;
using Xunit;

namespace Diligent.Http.Client.Tests;

/// The native HTTP client against real loopback servers: the engine's HttpServer for GET, POST,
/// redirects (followed, a POST turned GET by 303, a loop stopped), a timeout, a cancel and the
/// size cap; a raw server for a chunked response and a streamed body (its head, then its pieces;
/// a redirect's own not streamed; the cap; a cancel). Also URL parsing and redirect resolution
/// alone.
///
/// Then https, through the Mbed TLS backend against a self-signed loopback server: a request
/// served, an https request redirected to http refused, and a client that does not trust the
/// certificate failing. The Beef's other https case fetched a REAL site over the internet and
/// ran only under an environment variable; it is not here, because a suite that can reach the
/// network on a whim fails on a build machine for reasons of its own.
public class HttpClientTests
{
    [Fact]
    public void UrlsSplitForARequestOtherSchemesNoHostIpv6AndBadPortsRefused()
    {
        HttpUrl u = new HttpUrl();
        Assert.True(u.Parse("https://Example.com/a/b?x=1#frag", out string error), error);
        Assert.True(u.Secure);
        Assert.Equal("Example.com", u.Host);
        Assert.Equal(443, u.Port);
        Assert.Equal("/a/b?x=1", u.Target);

        Assert.True(u.Parse("http://user:pw@host:8080", out error), error);
        Assert.False(u.Secure);
        Assert.Equal("host", u.Host);
        Assert.Equal(8080, u.Port);
        Assert.Equal("/", u.Target);

        Assert.True(u.Parse("http://host?q", out error), error);
        Assert.Equal("/?q", u.Target);

        Assert.False(u.Parse("ftp://host/", out _));
        Assert.False(u.Parse("http:///path", out _));
        Assert.False(u.Parse("http://[::1]/", out _));
        Assert.False(u.Parse("http://host:99999/", out _));
        Assert.False(u.Parse("http://host:/", out error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void ARedirectsLocationMadeAbsolute()
    {
        HttpUrl origin = new HttpUrl();
        Assert.True(origin.Parse("http://host:8080/dir/page?q=1", out _));
        Assert.Equal("https://other/x", origin.Resolve("https://other/x"));
        Assert.Equal("http://other/x", origin.Resolve("//other/x"));
        Assert.Equal("http://host:8080/root", origin.Resolve("/root"));
        Assert.Equal("http://host:8080/dir/next", origin.Resolve("next"));

        Assert.True(origin.Parse("https://host/", out _));
        Assert.Equal("https://host/a", origin.Resolve("/a"));
    }

    [Fact]
    public void AGet()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/hello");
        Assert.True(r.Ok, r.Error);
        Assert.Equal(200, r.Status);
        Assert.Equal("hello there", r.BodyText);
        Assert.Equal("greeting", r.Header("x-kind"));
    }

    [Fact]
    public void APostItsBodyAndTypeSent()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = Loopback.Fetch(bed.Client,
            HttpClientRequest.Post(Loopback.Url(bed.Port, "/echo", false), "text/plain",
                "payload"),
            bed.Serve);
        Assert.Equal(200, r.Status);
        Assert.Equal("POST text/plain payload", r.BodyText);
    }

    [Fact]
    public void AStatusThatIsNot2xxIsStillAResponse()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/nothing");
        Assert.True(r.Ok, r.Error);
        Assert.Equal(404, r.Status);
    }

    [Fact]
    public void ARedirectFollowedTheAnsweringUrlReported()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/old");
        Assert.Equal(200, r.Status);
        Assert.Equal("hello there", r.BodyText);
        Assert.Equal(Loopback.Url(bed.Port, "/hello", false), r.Url);
    }

    [Fact]
    public void A303AfterAPostBecomesAGet()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = Loopback.Fetch(bed.Client,
            HttpClientRequest.Post(Loopback.Url(bed.Port, "/after-post", false), "text/plain",
                "x"),
            bed.Serve);
        Assert.Equal(200, r.Status);
        Assert.Equal("GET", bed.LastMethod);
    }

    [Fact]
    public void WithRedirectsOffTheRedirectComesBackAsItIs()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/old", 0);
        Assert.Equal(302, r.Status);
        Assert.Equal("/hello", r.Header("Location"));
    }

    [Fact]
    public void ARedirectLoopStoppedSayingWhy()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/loop");
        Assert.False(r.Ok);
        Assert.Equal(0, r.Status);
        Assert.Contains("too many redirects", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// Every hop resent the caller's headers: a redirect anywhere took its Authorization and
    /// Cookie with it.
    [Fact]
    public void ARedirectToAnotherOriginDoesNotCarryTheCallersCredentials()
    {
        using HttpServer first = new HttpServer();
        using HttpServer second = new HttpServer();
        Assert.True(first.Start(HttpServerConfig.Create()));
        Assert.True(second.Start(HttpServerConfig.Create()));
        ushort secondPort = second.BoundPort;

        first.SetHandler(request =>
        {
            string target = request.Target;
            if (string.Equals(target, "/away", StringComparison.Ordinal)
                || string.Equals(target, "/here", StringComparison.Ordinal))
            {
                HttpResponse r = HttpResponse.Text(302, "text/plain", "");
                r.AddHeader("Location", string.Equals(target, "/away", StringComparison.Ordinal)
                    ? Loopback.Url(secondPort, "/creds", false)
                    : "/creds");
                return r;
            }

            return Credentials(request);
        });
        second.SetHandler(Credentials);

        using NativeHttpClient client = new NativeHttpClient(null);
        void Serve()
        {
            _ = first.Pump();
            _ = second.Pump();
        }

        // Another port: another origin.
        HttpClientResponse away = Loopback.Fetch(client,
            WithCredentials(Loopback.Url(first.BoundPort, "/away", false)), Serve);
        Assert.Equal(200, away.Status);
        Assert.Equal("auth=[] cookie=[] proxy=[]", away.BodyText);

        // The same origin keeps them.
        HttpClientResponse here = Loopback.Fetch(client,
            WithCredentials(Loopback.Url(first.BoundPort, "/here", false)), Serve);
        Assert.Equal(200, here.Status);
        Assert.Equal("auth=[Bearer secret] cookie=[session=1] proxy=[Basic x]", here.BodyText);
    }

    [Fact]
    public void ABodyPastTheCapFailsTheRequest()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/big", 5, 8);
        Assert.False(r.Ok);
        Assert.Contains("larger than 8 bytes", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AServerThatNeverAnswersTimesOut()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = bed.Get("/never", 5, 16 * 1024 * 1024, 0.3f);
        Assert.False(r.Ok);
        Assert.Contains("timed out", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ACancelledRequestIsNeverAnsweredQueuedOrUnderWay()
    {
        using Bed bed = new Bed();
        bool heard = false;
        ulong running = bed.Client.Send(
            HttpClientRequest.Get(Loopback.Url(bed.Port, "/never", false)), _ => heard = true);
        ulong queued = bed.Client.Send(
            HttpClientRequest.Get(Loopback.Url(bed.Port, "/hello", false)), _ => heard = true);
        Assert.Equal(2, bed.Client.Pending);

        for (int i = 0; i < 50; i++)
        {
            bed.Serve();
            Thread.Sleep(1);
        }

        bed.Client.Cancel(queued);
        bed.Client.Cancel(running);
        for (int i = 0; i < 5000; i++)
        {
            if (bed.Client.Pending == 0)
            {
                break;
            }

            bed.Serve();
            bed.Client.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(0, bed.Client.Pending);
        Assert.False(heard);

        // The client still works after.
        HttpClientResponse r = bed.Get("/hello");
        Assert.Equal(200, r.Status);
    }

    [Fact]
    public void HttpsWithNoTlsBackendFailsSayingSo()
    {
        using Bed bed = new Bed();
        HttpClientResponse r = Loopback.Fetch(bed.Client,
            HttpClientRequest.Get("https://localhost:1/"), bed.Serve);
        Assert.False(r.Ok);
        Assert.Contains("TLS backend", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARefusedConnectionAndABadUrlComeBackAsErrors()
    {
        ushort port;
        using (TcpListener gone = new TcpListener(0, true))
        {
            port = gone.BoundPort;
        }

        using NativeHttpClient client = new NativeHttpClient(null);
        HttpClientResponse refused = Loopback.Fetch(client,
            HttpClientRequest.Get(Loopback.Url(port, "/", false)), () => { });
        Assert.False(refused.Ok);
        Assert.Equal(0, refused.Status);

        HttpClientResponse bad = Loopback.Fetch(client,
            HttpClientRequest.Get("gopher://x/"), () => { });
        Assert.Contains("not an http", bad.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// Off the web, the platform's client is the native one.
    [Fact]
    public void ThePlatformsClientIsTheNativeOneOffTheWeb()
    {
        using IHttpClient client = HttpClients.Create(null);
        Assert.IsType<NativeHttpClient>(client);

        HttpClientResponse r = Loopback.Fetch(client, HttpClientRequest.Get("gopher://x/"),
            () => { });
        Assert.Contains("not an http", r.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AChunkedResponse()
    {
        using RawServer server = new RawServer((head, reply) =>
            _ = reply.Append("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n"
                + "Connection: close\r\n\r\n4\r\nWiki\r\n5\r\npedia\r\n0\r\n\r\n"));
        using NativeHttpClient client = new NativeHttpClient(null);
        HttpClientResponse r = Loopback.Fetch(client,
            HttpClientRequest.Get(Loopback.Url(server.Port, "/", false)), server.Pump);
        Assert.Equal(200, r.Status);
        Assert.Equal("Wikipedia", r.BodyText);
    }

    [Fact]
    public void AStreamedBodyArrivesInPiecesAfterItsHeadAndTheResponseKeepsNoneOfIt()
    {
        // 200 KB with a length: more than one read's worth, so more than one piece.
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < 200 * 1024; i++)
        {
            _ = builder.Append((char)('a' + ((i * 7) % 26)));
        }

        string big = builder.ToString();
        using RawServer server = new RawServer((head, reply) =>
            _ = reply.Append(CultureInfo.InvariantCulture,
                $"HTTP/1.1 200 OK\r\nContent-Length: {big.Length}\r\nConnection: close\r\n\r\n{big}"));
        using NativeHttpClient client = new NativeHttpClient(null);

        Heard heard = new Heard();
        _ = client.Send(Loopback.Streamed(Loopback.Url(server.Port, "/big", false), heard),
            Loopback.Ended(heard));
        Loopback.Drain(client, server);
        Assert.True(heard.Done);
        Assert.True(heard.Response.Ok, heard.Response.Error);
        Assert.Equal(200, heard.Response.Status);
        Assert.Empty(heard.Response.Body); // it went to OnBody
        Assert.Equal(1, heard.Heads);
        Assert.Equal(200, heard.Status);
        Assert.Equal(big.Length, heard.Length);
        Assert.True(heard.Pieces > 1);
        Assert.Equal(big, heard.BodyText);

        // The cap counts a streamed body too.
        Heard capped = new Heard();
        HttpClientRequest small = Loopback.Streamed(
            Loopback.Url(server.Port, "/big", false), capped);
        small.MaxResponseBytes = 64 * 1024;
        _ = client.Send(small, Loopback.Ended(capped));
        Loopback.Drain(client, server);
        Assert.True(capped.Done);
        Assert.False(capped.Response.Ok);
        Assert.True(capped.Body.Count <= 64 * 1024);
    }

    [Fact]
    public void AStreamedChunkedBodyHasNoLengthAndOnlyTheFinalResponseOfARedirectStreams()
    {
        using RawServer server = new RawServer((head, reply) =>
            _ = head.Contains("GET /moved ", StringComparison.OrdinalIgnoreCase)
                ? reply.Append("HTTP/1.1 302 Found\r\nLocation: /here\r\n"
                    + "Content-Length: 5\r\nConnection: close\r\n\r\nmoved")
                : reply.Append("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n"
                    + "Connection: close\r\n\r\n4\r\nWiki\r\n5\r\npedia\r\n0\r\n\r\n"));
        using NativeHttpClient client = new NativeHttpClient(null);

        Heard heard = new Heard();
        _ = client.Send(Loopback.Streamed(Loopback.Url(server.Port, "/moved", false), heard),
            Loopback.Ended(heard));
        Loopback.Drain(client, server);
        Assert.True(heard.Done);
        Assert.True(heard.Response.Ok, heard.Response.Error);
        Assert.Equal(1, heard.Heads); // the 302 is not heard
        Assert.Equal(200, heard.Status);
        Assert.Equal(-1, heard.Length); // chunked: no length given
        Assert.Equal("Wikipedia", heard.BodyText);
    }

    [Fact]
    public void AStreamedRequestCancelledAtItsHeadHearsNothingMore()
    {
        string big = new string('x', 256 * 1024);
        using RawServer server = new RawServer((head, reply) =>
            _ = reply.Append(CultureInfo.InvariantCulture,
                $"HTTP/1.1 200 OK\r\nContent-Length: {big.Length}\r\nConnection: close\r\n\r\n{big}"));
        using NativeHttpClient client = new NativeHttpClient(null);

        Heard heard = new Heard();
        ulong id = 0;
        HttpClientRequest request = Loopback.Streamed(
            Loopback.Url(server.Port, "/", false), heard);
        request.OnHead = (status, headers, length) =>
        {
            heard.Heads++;
            heard.Status = status;
            client.Cancel(id);
        };
        id = client.Send(request, _ => heard.Done = true);
        Loopback.Drain(client, server);

        for (int i = 0; i < 50; i++) // anything still under way is dropped, not delivered
        {
            server.Pump();
            client.Pump();
            Thread.Sleep(1);
        }

        Assert.Equal(1, heard.Heads);
        Assert.Equal(0, heard.Pieces);
        Assert.False(heard.Done);
    }

    /// https end to end: the client speaks TLS to the loopback server, sends the name in its
    /// Host header, and gets the body back. Then the two refusals that matter: an https request
    /// redirected to http, which would silently drop the encryption, and a certificate the
    /// client has no reason to trust.
    [Fact]
    public void HttpsThroughTheTlsBackendAndAnHttpsRequestRedirectedToHttpRefused()
    {
        bool made = TlsCertificates.CreateSelfSigned("localhost", TlsCertificates.Time(-1),
            TlsCertificates.Time(30), out string pem, out string key, out string error);
        Assert.True(made, error);

        MbedTlsBackend tls = new MbedTlsBackend();
        string seen = string.Empty;
        using RawServer server = new RawServer((head, reply) =>
        {
            seen = head;
            _ = head.StartsWith("GET /down", StringComparison.Ordinal)
                ? reply.Append("HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:1/\r\n"
                    + "Content-Length: 0\r\n\r\n")
                : reply.Append("HTTP/1.1 200 OK\r\nContent-Length: 6\r\n\r\nsecure");
        }, tls, pem, key);

        using NativeHttpClient client = new NativeHttpClient(tls, TlsTrust.Roots, pem);

        HttpClientResponse r = Loopback.Fetch(client,
            HttpClientRequest.Get(Loopback.Url(server.Port, "/x", true)), server.Pump);
        Assert.Equal(200, r.Status);
        Assert.Equal("secure", r.BodyText);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
            $"Host: localhost:{server.Port}"), seen, StringComparison.OrdinalIgnoreCase);

        HttpClientResponse down = Loopback.Fetch(client,
            HttpClientRequest.Get(Loopback.Url(server.Port, "/down", true)), server.Pump);
        Assert.False(down.Ok);
        Assert.Contains("refused", down.Error, StringComparison.OrdinalIgnoreCase);

        // A client that does not trust the certificate fails, saying why.
        using NativeHttpClient wary = new NativeHttpClient(tls, TlsTrust.Roots, "");
        HttpClientResponse untrusted = Loopback.Fetch(wary,
            HttpClientRequest.Get(Loopback.Url(server.Port, "/x", true)), server.Pump);
        Assert.False(untrusted.Ok);
        Assert.NotEmpty(untrusted.Error);
    }

    /// Header values went onto the wire as given, so one carrying CR LF wrote a header (or a
    /// whole request) of the caller's data the caller never meant.
    [Fact]
    public void ALineBreakInAHeaderTheMethodOrTheUrlIsRefusedBeforeAnythingIsSent()
    {
        Assert.True(HttpHeader.IsWritable("X-Token", "abc"));
        Assert.False(HttpHeader.IsWritable("X-Token", "abc\r\nX-Admin: 1"));
        Assert.False(HttpHeader.IsWritable("X Token", "abc"));
        Assert.False(HttpHeader.IsWritable("X-Token:", "abc"));
        Assert.False(HttpHeader.IsWritable("", "abc"));

        using NativeHttpClient client = new NativeHttpClient(null);
        HttpClientRequest injected = HttpClientRequest.Get("http://127.0.0.1:1/");
        injected.Headers.Add(new HttpHeader("X-Token", "a\r\nX-Admin: 1"));
        HttpClientResponse header = Loopback.Fetch(client, injected, () => { });
        Assert.Contains("line break", header.Error, StringComparison.Ordinal);

        HttpClientRequest method = HttpClientRequest.Get("http://127.0.0.1:1/");
        method.Method = "GET / HTTP/1.1\r\nX: y\r\n\r\nGET";
        HttpClientResponse methodGot = Loopback.Fetch(client, method, () => { });
        Assert.Contains("line break", methodGot.Error, StringComparison.Ordinal);

        HttpRequest raw = new HttpRequest();
        raw.Headers.Add(new HttpHeader("X", "1\n2"));
        Assert.False(HttpClient.Fetch("127.0.0.1", 1, raw, out HttpResponse? response,
            out string error, 10));
        Assert.Null(response);
        Assert.Contains("line break", error, StringComparison.Ordinal);
    }

    /// What a request's credential headers arrived as.
    private static HttpResponse Credentials(HttpRequest request) =>
        HttpResponse.Text(200, "text/plain", string.Create(CultureInfo.InvariantCulture,
            $"auth=[{request.Header("Authorization")}] cookie=[{request.Header("Cookie")}] "
                + $"proxy=[{request.Header("Proxy-Authorization")}]"));

    /// A GET of <paramref name="url"/> carrying credentials, and one header that is not.
    private static HttpClientRequest WithCredentials(string url)
    {
        HttpClientRequest request = HttpClientRequest.Get(url);
        request.Headers.Add(new HttpHeader("Authorization", "Bearer secret"));
        request.Headers.Add(new HttpHeader("Cookie", "session=1"));
        request.Headers.Add(new HttpHeader("Proxy-Authorization", "Basic x"));
        request.Headers.Add(new HttpHeader("X-Other", "kept"));
        return request;
    }
}
