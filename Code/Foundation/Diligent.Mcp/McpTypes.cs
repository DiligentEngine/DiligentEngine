using System.Collections.Generic;

namespace Diligent.Mcp;

/// The JSON-RPC error codes this server emits. The numbers are fixed by the specification.
public enum RpcError
{
    ParseError = -32700,
    InvalidRequest = -32600,
    MethodNotFound = -32601,
    InvalidParams = -32602,
    InternalError = -32603,
}

/// How McpServer.HandleLine dealt with one line.
public enum LineState
{
    /// The response line was written out.
    Answered,

    /// Nothing to write back, by protocol.
    Notification,

    /// The tool asked to be re-entered: hand the SAME line in again on the next pump.
    NotFinished,
}

/// What a resource provider made of a uri.
///
/// NotMine is distinct from Failed on purpose: the server tries each provider in turn, and only a
/// provider that CLAIMS the uri gets to fail it.
public enum ResourceReadOutcome : byte
{
    NotMine,
    Ok,
    Failed,
}

/// What a tool's handler hands back.
///
/// Answered and Failed are the two finished outcomes. NotFinished asks the host to keep the caller
/// waiting and to re-enter the handler with the SAME arguments on its next pump, until a call
/// answers: for a tool that must let its host make progress in between, a cook running on a
/// background thread or a simulation that has to advance frames. Such a handler keeps its own
/// progress state across the re-entries and gives up on its own timeout, because a host that
/// stopped pumping and a handler that never answers look the same to the caller.
public enum ToolOutcome
{
    /// The result was filled in.
    Answered,

    /// The error was filled in: a TOOL failure, which still travels as a successful response.
    Failed,

    /// Not yet: re-enter with the same arguments next pump.
    NotFinished,
}

/// Helpers over ToolOutcome.
///
/// The Beef gave the enum an implicit conversion from bool, so a handler that answers at once
/// could write `return true`. C# cannot add a conversion to an enum, so a handler says
/// ToolOutcomes.From(answered) or names the case; nothing is lost but the shorthand.
public static class ToolOutcomes
{
    public static ToolOutcome From(bool answered) =>
        answered ? ToolOutcome.Answered : ToolOutcome.Failed;

    public static bool IsFinished(this ToolOutcome outcome) => outcome != ToolOutcome.NotFinished;
}

/// The transport seam: newline delimited JSON-RPC, one message per line.
///
/// NO Content-Length headers. That framing is LSP's, not this protocol's, and mixing them up
/// produces a stream neither side can read.
public interface ITransport
{
    /// The next inbound line, with the newline stripped, or null at end of stream.
    ///
    /// The Beef filled a caller's String and returned a bool. A C# string is its own answer, and
    /// null is the end of stream the bool reported.
    string? ReadLine();

    /// Writes one outbound line. The transport appends the delimiter.
    void WriteLine(string line);
}

/// One tools/call as a tool that answers NotFinished sees it across its re-entries: the same
/// object every time the call comes back, so the tool keeps what it started in State rather than
/// recognising its own call by its arguments (two identical calls in flight at once, from two
/// agents, have the same arguments).
///
/// The server owns it. It lives from the call's first entry to its answer, or until the transport
/// says the caller went away (McpServer.AbandonCall).
///
/// The Beef deleted State with the call, so a tool put its cleanup in its state's destructor. Here
/// a state that holds something to release implements IDisposable, and the server disposes it.
public sealed class ToolCall
{
    /// The transport's identity for the call, or nought when it gave none (the call is then known
    /// by its line).
    public ulong Id;

    /// This call answered NotFinished before, and this is it coming back.
    public bool IsReentry;

    /// What the tool keeps between entries. Disposed when the call ends or is abandoned.
    public object? State;
}

/// A read only text resource, addressed by uri.
public sealed class Resource
{
    public string Uri;
    public string Name;
    public string MimeType;
    public string Description;

    /// Null for an entry listed by a provider, whose reads go through the provider instead.
    public Reader? Read;

    public Resource(string uri, string name, string mimeType, string description,
        Reader? read = null)
    {
        Uri = uri;
        Name = name;
        MimeType = mimeType;
        Description = description;
        Read = read;
    }

    /// Fills outText on success, or outError on failure.
    public delegate bool Reader(out string outText, out string outError);
}

/// A DYNAMIC set of resources.
///
/// For entries that appear and disappear as the world changes, which cannot be registered once:
/// the open project's scenes, say. List appends whatever exists NOW; Read answers a uri or
/// declines it so the server can try the next provider.
public sealed class ResourceProvider
{
    public Lister List;
    public UriReader Read;

    public ResourceProvider(Lister list, UriReader read)
    {
        List = list;
        Read = read;
    }

    /// Appends the current entries.
    public delegate void Lister(List<Resource> outResources);

    public delegate ResourceReadOutcome UriReader(string uri, out string outText,
        out string outError);
}
