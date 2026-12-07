using System;

namespace Diligent.Http.Client;

/// The game-facing HTTP client: requests go out, their responses come back by callback on the
/// caller's thread when it pumps. The native backend (NativeHttpClient) runs each request on a
/// worker thread, since a name lookup blocks, speaking HTTP/1.1 over a PlainStream for http:// and
/// a TlsStream for https://. A browser build has its own backend (BrowserHttpClient) over the
/// browser's fetch, which does TLS, redirects and certificates itself. HttpClients.Create picks the
/// platform's.
///
/// What it does: GET, POST and any method; bodies by Content-Length, chunked, or until close, kept
/// or streamed to the request's OnHead and OnBody (a download); redirects within a limit (an https
/// request is never followed to http); a timeout over the whole request; cancel; a cap on the
/// response's size. What it does not, by design for now: keep-alive or HTTP/2 (each request its
/// own connection), cookies, proxies, IPv6 (the socket layer's).
///
/// Threading: Send, Cancel and Pump from one thread (the game's); callbacks run inside Pump.
public interface IHttpClient : IDisposable
{
    /// Requests sent and not yet delivered or cancelled.
    int Pending { get; }

    /// Sends <paramref name="request"/>, which the client reads until the response comes back to
    /// <paramref name="done"/> inside a later Pump. The response is the client's, valid for the
    /// call.
    ///
    /// The Beef TOOK OWNERSHIP of both: a request was deleted with its job and the delegate with
    /// it. Nothing is owned here, so a caller may keep either, and the only rule left is the one
    /// the Beef enforced by taking them: do not change a request that is in flight.
    ulong Send(HttpClientRequest request, Action<HttpClientResponse> done);

    /// Its callback is never called; a request under way is dropped.
    void Cancel(ulong id);

    /// Delivers the responses that have arrived, on this thread.
    void Pump();
}
