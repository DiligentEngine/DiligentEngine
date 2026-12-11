using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Http;
using Diligent.Http.Client;

namespace Diligent.Engine.Run;

/// A run's HTTP: the client, made on its first request, and the answers it is waiting for.
///
/// The Beef's `HttpFacade` lived in a SCRIPT library (`Sedulous.Http.Script`), which is why the
/// port has no ported counterpart to translate: the library was the script layer's. What it did is
/// a run level concern and comes here under the port's own name (decision 35), with the handlers
/// as typed delegates: the client is made on demand so a run that never fetches opens nothing, the
/// answers arrive on the game's thread in Pump, and the run's stop drops every request so no answer
/// reaches code that has stopped.
public sealed class RunHttp : IDisposable
{
    /// The requests under way by id. The client's callback holds its entry, which lives exactly as
    /// long as the request: an answered one goes as it is answered, a cancelled one never is.
    private readonly Dictionary<ulong, Waiting> m_waiting = [];

    /// What makes the client.
    private Func<IHttpClient?>? m_factory;

    /// Made on the first request.
    private IHttpClient? m_client;

    /// Requests sent and not yet answered or cancelled.
    public int Pending => m_client?.Pending ?? 0;

    /// The client, made now if this is the first request; null when the run has no factory.
    public IHttpClient? Client
    {
        get
        {
            m_client ??= m_factory?.Invoke();
            return m_client;
        }
    }

    /// Sets what makes the client, replacing any earlier one.
    public void SetFactory(Func<IHttpClient?>? factory) => m_factory = factory;

    /// Delivers the answers that have arrived; their handlers run here. Each frame.
    public void Pump() => m_client?.Pump();

    /// Drops the client and every request under way, their handlers never called: when the code
    /// that sent them stops.
    public void Reset()
    {
        m_client?.Dispose();
        m_client = null;
        m_waiting.Clear();
    }

    public void Dispose() => Reset();

    /// GETs `url`; `handler(status, body, error)` hears the answer. The request's id (for Cancel),
    /// or nought when this run has no HTTP (the handler is then never called).
    public ulong Get(string url, Action<int, string, string>? handler) =>
        Send(HttpClientRequest.Get(url), handler);

    /// POSTs `body` as `contentType` to `url`, as Get does.
    public ulong Post(string url, string contentType, string body,
        Action<int, string, string>? handler) =>
        Send(HttpClientRequest.Post(url, contentType, body), handler);

    /// Any method; `headers` is "Name: value" lines (empty for none; a line without a colon is
    /// skipped), as Get does.
    public ulong Request(string method, string url, string headers, string body,
        Action<int, string, string>? handler)
    {
        HttpClientRequest request = new HttpClientRequest(url) { Method = method };
        request.Body.AddRange(Encoding.UTF8.GetBytes(body));
        foreach (string rawLine in headers.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                continue;
            }

            request.Headers.Add(new HttpHeader(line[..colon], line[(colon + 1)..].TrimStart(' ')));
        }

        return Send(request, handler);
    }

    /// Its handler is never called; a request under way is dropped.
    public void Cancel(ulong id)
    {
        if ((id == 0) || (m_client == null))
        {
            return;
        }

        m_client.Cancel(id);
        _ = m_waiting.Remove(id);
    }

    /// Sends `request` with `handler` waiting for its answer.
    private ulong Send(HttpClientRequest request, Action<int, string, string>? handler)
    {
        IHttpClient? client = Client;
        if (client == null)
        {
            return 0;
        }

        Waiting waiting = new Waiting(handler);
        waiting.Id = client.Send(request, response => Answer(waiting, response));
        m_waiting[waiting.Id] = waiting;
        return waiting.Id;
    }

    /// The answer goes to the request's handler as (status, body, error), and the request goes.
    private void Answer(Waiting waiting, HttpClientResponse response)
    {
        // Dropped by a Reset or a Cancel since it was sent: its handler does not run.
        if (!m_waiting.Remove(waiting.Id))
        {
            return;
        }

        waiting.Handler?.Invoke(response.Status, response.BodyText, response.Error);
    }

    private sealed class Waiting
    {
        public Waiting(Action<int, string, string>? handler) => Handler = handler;

        public ulong Id { get; set; }

        public Action<int, string, string>? Handler { get; }
    }
}
