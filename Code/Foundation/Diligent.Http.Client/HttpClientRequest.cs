using System;
using System.Collections.Generic;
using System.Text;

namespace Diligent.Http.Client;

/// Each piece of a streamed response's body, in order.
///
/// Its own delegate type rather than an `Action&lt;...&gt;`: a span is a ref struct and cannot be a
/// generic type argument, and handing the piece over without copying it is the point of streaming.
public delegate void HttpBodyPiece(ReadOnlySpan<byte> piece);

/// Told a streamed response's status, headers and body length (-1 when its head gives none), once
/// they arrive and before any of its body.
public delegate void HttpResponseHead(int status, List<HttpHeader> headers, long length);

public sealed class HttpClientRequest
{
    public HttpClientRequest()
    {
    }

    public HttpClientRequest(string url)
    {
        ArgumentNullException.ThrowIfNull(url);

        Url = url;
    }

    public string Method { get; set; } = "GET";

    /// http://host[:port]/path?query or https://...
    public string Url { get; set; } = string.Empty;

    public List<HttpHeader> Headers { get; } = [];

    public List<byte> Body { get; } = [];

    /// Over the whole request, redirects included.
    public float TimeoutSeconds { get; set; } = 30.0f;

    /// Nought: a redirect comes back as it is.
    public int MaxRedirects { get; set; } = 5;

    /// A body past this fails the request, streamed or kept.
    public int MaxResponseBytes { get; set; } = 16 * 1024 * 1024;

    /// To stream the response (a download): told the final response's head once it arrives,
    /// before any of its body.
    public HttpResponseHead? OnHead { get; set; }

    /// To stream the response: each piece of its body as it arrives, in order. When set, the
    /// response handed to the completion is given an empty body. Both are called inside Pump,
    /// like the completion, and never after a Cancel.
    public HttpBodyPiece? OnBody { get; set; }

    /// Whether the response streams (OnHead or OnBody set).
    public bool Streamed => (OnHead != null) || (OnBody != null);

    /// A GET of <paramref name="url"/>.
    public static HttpClientRequest Get(string url) => new HttpClientRequest(url);

    /// A POST of <paramref name="body"/> as <paramref name="contentType"/> to
    /// <paramref name="url"/>.
    public static HttpClientRequest Post(string url, string contentType, string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        HttpClientRequest request = new HttpClientRequest(url)
        {
            Method = "POST",
        };
        request.Headers.Add(new HttpHeader("Content-Type", contentType));
        request.Body.AddRange(Encoding.UTF8.GetBytes(body));
        return request;
    }
}

public sealed class HttpClientResponse
{
    /// Nought when no response arrived (Error says why).
    public int Status { get; set; }

    public List<HttpHeader> Headers { get; } = [];

    public List<byte> Body { get; } = [];

    /// Why the request failed, said for a person; empty when a response came.
    public string Error { get; set; } = string.Empty;

    /// The URL that answered (after redirects).
    public string Url { get; set; } = string.Empty;

    public bool Ok => Error.Length == 0;

    public string Header(string name) => HttpHeader.Find(Headers, name);

    public string BodyText => Encoding.UTF8.GetString(Body.ToArray());
}
