namespace Diligent.Http;

/// Which side of the exchange a parser is reading.
public enum HttpMessageMode : byte
{
    Request,
    Response,
}

/// Where an incremental parse stands.
public enum HttpParseState : byte
{
    /// Feed more bytes.
    NeedMore,

    /// A whole message is readable.
    Complete,

    /// Malformed or over a limit. Close the connection; a server answers 400 first.
    Failed,
}

/// The reason phrases this server emits.
public static class HttpStatus
{
    /// The phrase for a status. A generic one for anything not listed, because the phrase is
    /// advisory: the NUMBER is what a client acts on.
    public static string Text(int status) => status switch
    {
        200 => "OK",
        202 => "Accepted",
        204 => "No Content",
        400 => "Bad Request",
        401 => "Unauthorized",
        404 => "Not Found",
        405 => "Method Not Allowed",
        413 => "Content Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        503 => "Service Unavailable",
        _ => "Status",
    };
}

/// How a server binds and what it will tolerate.
///
/// `default` is NOT this: it would bind every interface rather than loopback, and tolerate a zero
/// byte body and no connections at all. Create is where the defaults live.
public struct HttpServerConfig
{
    /// Nought lets the operating system choose; read BoundPort after Start.
    public ushort Port;

    /// Bind 127.0.0.1 alone, so nothing off this machine can connect. On by default: every server
    /// here is a local tool's (the editor's MCP host).
    public bool LoopbackOnly;

    public int MaxBodyBytes;

    /// Accepted but unanswered connections beyond this are refused, so a peer opening sockets and
    /// never speaking cannot exhaust the server.
    public int MaxConnections;

    public static HttpServerConfig Create() => new HttpServerConfig
    {
        Port = 0,
        LoopbackOnly = true,
        MaxBodyBytes = 16 * 1024 * 1024,
        MaxConnections = 32,
    };
}
