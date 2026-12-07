using System.Collections.Generic;
using System.Text;

namespace Diligent.Http;

/// A parsed request, or one being built for the client.
public sealed class HttpRequest
{
    /// Verbatim and upper case, as the specification requires.
    public string Method = string.Empty;

    /// The origin form target, verbatim: "/mcp", "/events?since=5".
    public string Target = string.Empty;

    public List<HttpHeader> Headers = [];
    public List<byte> Body = [];

    /// The server's number for this request, unique for the server's life and never nought; the
    /// same every time an unfinished request is handed back to the handler.
    public ulong Sequence;

    public HttpRequest()
    {
    }

    public HttpRequest(string method, string target)
    {
        Method = method;
        Target = target;
    }

    /// The body as text, and only meaningful for a textual content type.
    ///
    /// The Beef handed back a view over the body's bytes read as chars, which is a reinterpret
    /// that only works for ASCII. This decodes UTF-8, which is what an HTTP text body is.
    public string BodyText => Encoding.UTF8.GetString(Body.ToArray());

    public string Header(string name) => HttpHeader.Find(Headers, name);

    public void AddHeader(string name, string value) => Headers.Add(new HttpHeader(name, value));

    public void SetBodyText(string text)
    {
        Body.Clear();
        Body.AddRange(Encoding.UTF8.GetBytes(text));
    }
}
