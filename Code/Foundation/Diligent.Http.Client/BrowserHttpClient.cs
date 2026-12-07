using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Diligent.Http.Client;

/// The browser client: the browser's own fetch, which does TLS, redirects and certificates
/// itself. Each finished request waits for Pump, as the native client's do. The response's Url is
/// the URL asked for, MaxRedirects is the browser's, and a cross-origin request needs the server's
/// CORS headers (without them it fails, and the browser does not say why). The browser hands a
/// body over whole, so a streamed request hears its head and one piece together, just before its
/// end.
///
/// THE BEEF BOUND emscripten's fetch.h BY HAND, 321 lines of P/Invoke and two structs that had to
/// match the emsdk's field for field. .NET's own HttpClient IS that fetch on a browser build (the
/// runtime's browser HTTP handler calls it), so the binding has no counterpart here and the
/// standing rule applies: where .NET has the facility, the P/Invoke goes. What is kept is the
/// CONTRACT, because that is what a game sees: Send returns at once, nothing is heard outside
/// Pump, and a cancelled request is never heard from again.
public sealed class BrowserHttpClient : IHttpClient
{
    private readonly System.Net.Http.HttpClient m_http = new System.Net.Http.HttpClient(
        new HttpClientHandler
        {
            // The browser follows redirects itself and will not be told otherwise; saying so here
            // keeps a non browser host (a test, a desktop build asked for this backend) behaving
            // the same way.
            AllowAutoRedirect = true,
        });

    /// In flight.
    private readonly List<Flight> m_flights = [];

    /// Answered, waiting for Pump.
    private readonly List<Flight> m_delivered = [];

    private readonly List<ulong> m_cancelledInPump = [];
    private readonly object m_lock = new object();

    private bool m_pumping;
    private ulong m_nextId;

    public int Pending
    {
        get
        {
            lock (m_lock)
            {
                return m_flights.Count + m_delivered.Count;
            }
        }
    }

    public ulong Send(HttpClientRequest request, Action<HttpClientResponse> done)
    {
        ArgumentNullException.ThrowIfNull(request);

        Flight f = new Flight
        {
            Id = ++m_nextId,
            Request = request,
            Done = done,
        };
        f.Clock.Start();

        HttpUrl at = new HttpUrl();
        if (!at.Parse(request.Url, out string error))
        {
            f.Finished = true;
            f.Response = Failed(error);
            lock (m_lock)
            {
                m_delivered.Add(f);
            }

            return f.Id;
        }

        lock (m_lock)
        {
            m_flights.Add(f);
        }

        // The task is the fetch. Nothing it does reaches the caller until a Pump moves the
        // flight across, which is the same rule the emscripten callbacks obeyed.
        _ = Task.Run(() => FetchAsync(f));
        return f.Id;
    }

    public void Cancel(ulong id)
    {
        if (m_pumping)
        {
            // Its delivery this Pump already took goes unheard.
            m_cancelledInPump.Add(id);
        }

        lock (m_lock)
        {
            for (int i = 0; i < m_flights.Count; i++)
            {
                if (m_flights[i].Id == id)
                {
                    Flight f = m_flights[i];
                    f.Finished = true;
                    f.Cancellation.Cancel();
                    m_flights.RemoveAt(i);
                    return;
                }
            }

            for (int i = 0; i < m_delivered.Count; i++)
            {
                if (m_delivered[i].Id == id)
                {
                    m_delivered.RemoveAt(i);
                    return;
                }
            }
        }
    }

    public void Pump()
    {
        List<Flight> ready = [];
        lock (m_lock)
        {
            ready.AddRange(m_delivered);
            m_delivered.Clear();
        }

        // A request a callback cancels (m_cancelledInPump grows as they run) hears nothing more.
        m_pumping = true;
        foreach (Flight f in ready)
        {
            HttpClientRequest request = f.Request!;
            HttpClientResponse response = f.Response!;
            if (request.Streamed && response.Ok)
            {
                request.OnHead?.Invoke(response.Status, response.Headers, response.Body.Count);
                if ((response.Body.Count != 0) && (request.OnBody != null)
                    && !m_cancelledInPump.Contains(f.Id))
                {
                    request.OnBody(CollectionsMarshal.AsSpan(response.Body));
                }

                response.Body.Clear(); // a streamed response keeps no body
            }

            if ((f.Done != null) && !m_cancelledInPump.Contains(f.Id))
            {
                f.Done(response);
            }
        }

        m_pumping = false;
        m_cancelledInPump.Clear();
    }

    /// Drops every request still in flight. The Beef closed each live fetch in its destructor and
    /// ignored the error callback the close provoked; cancelling the token is the same act.
    public void Dispose()
    {
        lock (m_lock)
        {
            foreach (Flight f in m_flights)
            {
                f.Finished = true;
                f.Cancellation.Cancel();
            }

            m_flights.Clear();
            m_delivered.Clear();
        }

        m_http.Dispose();
    }

    private static HttpClientResponse Failed(string why) => new HttpClientResponse
    {
        Error = why,
    };

    private async Task FetchAsync(Flight f)
    {
        HttpClientRequest request = f.Request!;
        HttpClientResponse response = new HttpClientResponse();

        try
        {
            using HttpRequestMessage message = new HttpRequestMessage(
                new HttpMethod(request.Method), request.Url);

            // The caller's headers, less those a browser sets itself and refuses from a page.
            foreach (HttpHeader h in request.Headers)
            {
                if (HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Host")
                    || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Content-Length")
                    || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Connection")
                    || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "User-Agent")
                    || HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Accept-Encoding"))
                {
                    continue;
                }

                if (!message.Headers.TryAddWithoutValidation(h.Name, h.Value))
                {
                    message.Content ??= new ByteArrayContent([]);
                    _ = message.Content.Headers.TryAddWithoutValidation(h.Name, h.Value);
                }
            }

            if (request.Body.Count != 0)
            {
                ByteArrayContent content = new ByteArrayContent([.. request.Body]);
                foreach (HttpHeader h in request.Headers)
                {
                    if (HttpHeader.AsciiEqualsIgnoreCase(h.Name, "Content-Type"))
                    {
                        _ = content.Headers.TryAddWithoutValidation(h.Name, h.Value);
                    }
                }

                message.Content = content;
            }

            using CancellationTokenSource timeout = CancellationTokenSource
                .CreateLinkedTokenSource(f.Cancellation.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(request.TimeoutSeconds));

            using HttpResponseMessage answer = await m_http
                .SendAsync(message, HttpCompletionOption.ResponseContentRead, timeout.Token)
                .ConfigureAwait(false);

            byte[] body = await answer.Content.ReadAsByteArrayAsync(timeout.Token)
                .ConfigureAwait(false);

            if (body.Length > request.MaxResponseBytes)
            {
                response.Error = string.Create(CultureInfo.InvariantCulture,
                    $"the response is larger than {request.MaxResponseBytes} bytes");
            }
            else
            {
                response.Status = (int)answer.StatusCode;
                response.Url = request.Url;
                response.Body.AddRange(body);
                foreach (KeyValuePair<string, IEnumerable<string>> header in answer.Headers)
                {
                    foreach (string value in header.Value)
                    {
                        response.Headers.Add(new HttpHeader(header.Key, value.Trim()));
                    }
                }

                foreach (KeyValuePair<string, IEnumerable<string>> header
                    in answer.Content.Headers)
                {
                    foreach (string value in header.Value)
                    {
                        response.Headers.Add(new HttpHeader(header.Key, value.Trim()));
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A status of nought is no response. The Beef could not tell a timeout from a refusal
            // either and used the clock to guess; the elapsed time is the same evidence.
            response.Error = f.Clock.Elapsed.TotalSeconds >= (request.TimeoutSeconds - 0.05f)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"timed out after {request.TimeoutSeconds} s")
                : "cancelled";
        }
        catch (HttpRequestException)
        {
            response.Error = "the request failed (the network, or a cross-origin request the "
                + "server's CORS headers do not allow)";
        }

        lock (m_lock)
        {
            if (f.Finished)
            {
                return; // cancelled while it ran: never heard from again
            }

            f.Finished = true;
            f.Response = response;
            _ = m_flights.Remove(f);
            m_delivered.Add(f);
        }
    }

    private sealed class Flight
    {
        public ulong Id;
        public HttpClientRequest? Request;
        public Action<HttpClientResponse>? Done;
        public HttpClientResponse? Response;

        /// Answered or cancelled: a later completion is ignored.
        public bool Finished;

        public Stopwatch Clock { get; } = new Stopwatch();

        public CancellationTokenSource Cancellation { get; } = new CancellationTokenSource();
    }
}
