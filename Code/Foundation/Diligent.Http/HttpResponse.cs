using System.Collections.Generic;
using System.Text;

namespace Diligent.Http;

/// A response to send, or one the client parsed.
public sealed class HttpResponse
{
    public int Status = 200;

    /// Content-Length and Connection are written by the server, not here.
    public List<HttpHeader> Headers = [];

    public List<byte> Body = [];

    /// The one exception to one request per connection: the headers go out and the connection
    /// STAYS OPEN for the consumer to write events through.
    public bool EventStream;

    public string BodyText => Encoding.UTF8.GetString(Body.ToArray());

    public static HttpResponse Text(int status, string contentType, string text)
    {
        HttpResponse response = new HttpResponse
        {
            Status = status,
        };

        response.AddHeader("Content-Type", contentType);
        response.Body.AddRange(Encoding.UTF8.GetBytes(text));
        return response;
    }

    public static HttpResponse Json(int status, string jsonText) =>
        Text(status, "application/json", jsonText);

    /// The marker that says "do not close this connection": the server writes the event stream
    /// headers and hands the socket to the stream handler.
    public static HttpResponse EventStreamResponse() => new HttpResponse
    {
        Status = 200,
        EventStream = true,
    };

    public string Header(string name) => HttpHeader.Find(Headers, name);

    public void AddHeader(string name, string value) => Headers.Add(new HttpHeader(name, value));
}
