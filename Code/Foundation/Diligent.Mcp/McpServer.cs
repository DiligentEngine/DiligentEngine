using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Diligent.Json;

namespace Diligent.Mcp;

/// The protocol layer: JSON-RPC 2.0, the MCP lifecycle, and the tool and resource registry.
///
/// Transport abstract on purpose. Tools and resources REGISTER against a server rather than being
/// switched on inside it, so a host contributes what it has without this layer knowing what hosts
/// exist.
///
/// Implements the v1 subset: initialize, ping, tools/list, tools/call, resources/list and
/// resources/read.
public sealed class McpServer
{
    /// The pinned protocol revision. A client asking for another is answered with THIS one,
    /// because it is the only one this server actually speaks.
    public const string ProtocolVersion = "2025-06-18";

    private readonly List<Tool> m_tools = [];

    /// While a tool's handler runs, changes to the tool table wait here, in order, and apply when
    /// it returns: a handler that opens a project loads its plugins, which register and
    /// unregister tools, and a tool or a call entry deleted under the running handler left it
    /// running from freed memory.
    private readonly List<PendingToolChange> m_pendingToolChanges = [];

    /// The calls that answered NotFinished and have not answered since.
    private readonly List<CallEntry> m_calls = [];

    private readonly List<Resource> m_resources = [];
    private readonly List<ResourceProvider> m_providers = [];
    private readonly McpPathPolicy m_paths = new McpPathPolicy();

    private bool m_inHandler;
    private string m_serverName = "engine-mcp";
    private string m_serverVersion = "0.1.0";
    private Action<ToolCallReport>? m_toolObserver;

    /// The client that last initialized, by its clientInfo.
    private string m_clientName = string.Empty;
    private string m_clientVersion = string.Empty;
    private ulong m_nextSerial = 1;

    /// The identity of the message HandleLine is handling: its id, or its line when nought.
    private ulong m_callId;
    private string m_callLine = string.Empty;

    public string ServerName => m_serverName;

    public string ServerVersion => m_serverVersion;

    public int ToolCount => m_tools.Count;

    public int ResourceCount => m_resources.Count;

    /// How many calls are in flight: answered NotFinished and not yet answered or abandoned.
    public int CallsInFlight => m_calls.Count;

    /// Where the tools may read and write files by a path they are given; the host fills it, and a
    /// tool keeps it for its calls (it lives as long as the server).
    public McpPathPolicy Paths => m_paths;

    /// The client that last initialized, by its clientInfo; empty before any did.
    public string ClientName => m_clientName;

    public string ClientVersion => m_clientVersion;

    /// The registered tools' names, in registration order, appended.
    public void ToolNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);

        foreach (Tool tool in m_tools)
        {
            outNames.Add(tool.Name);
        }
    }

    /// Whether name is served, as the table stands once the changes a running handler queued
    /// apply: a plugin reloaded from a tool call removes its old tools and adds its new ones in
    /// one handler, and a name queued to leave is free for the tool that replaces it.
    public bool HasTool(string name)
    {
        bool served = FindTool(name) != null;
        foreach (PendingToolChange change in m_pendingToolChanges)
        {
            bool names = change.Remove
                ? string.Equals(change.Name, name, StringComparison.Ordinal)
                : string.Equals(change.Tool?.Name, name, StringComparison.Ordinal);
            if (names)
            {
                served = !change.Remove;
            }
        }

        return served;
    }

    /// Removes the tool name (a plugin's, as it unloads); false when there is none. A call to it
    /// in flight ends with it, its state disposed; when its transport hands it back, it is a call
    /// to an unknown tool.
    public bool UnregisterTool(string name)
    {
        if (m_inHandler)
        {
            // Applied when the running handler returns.
            bool known = FindTool(name) != null;
            m_pendingToolChanges.Add(new PendingToolChange { Remove = true, Name = name });
            return known;
        }

        for (int i = 0; i < m_tools.Count; i++)
        {
            if (!string.Equals(m_tools[i].Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            m_tools.RemoveAt(i);
            for (int c = m_calls.Count - 1; c >= 0; c--)
            {
                if (string.Equals(m_calls[c].Tool, name, StringComparison.Ordinal))
                {
                    EndCall(c);
                }
            }

            return true;
        }

        return false;
    }

    public void SetServerInfo(string name, string version)
    {
        m_serverName = name;
        m_serverVersion = version;
    }

    /// Told of each tools/call as it starts running across pumps, finishes or is abandoned
    /// (ToolCallReport), on the dispatching thread: a host refreshes what a write tool changed, or
    /// shows the agent's activity.
    public void SetToolObserver(Action<ToolCallReport>? observer) => m_toolObserver = observer;

    /// Registers a tool.
    ///
    /// The annotations say what the tool does to the world, and have no default: an unannotated
    /// write would read as a read.
    public void RegisterTool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, Tool.Handler handler) =>
        AddTool(new Tool(name, description, inputSchema, annotations, handler));

    /// Registers a tool whose handler sees its call (ToolCall): one that answers NotFinished and
    /// keeps what it started in the call's State.
    public void RegisterTool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, Tool.CallHandler handler) =>
        AddTool(new Tool(name, description, inputSchema, annotations, handler));

    /// The caller of an unfinished call went away (its connection closed): the call ends, its
    /// state disposed, as if it had answered. Nothing when the id names no call in flight.
    public void AbandonCall(ulong callId)
    {
        if (callId == 0)
        {
            return;
        }

        for (int i = 0; i < m_calls.Count; i++)
        {
            if (m_calls[i].Call.Id == callId)
            {
                // Heard Started before (a call in flight answered NotFinished), so heard ending
                // too.
                if (m_calls[i].Call.IsReentry)
                {
                    Report(m_calls[i], ToolCallPhase.Abandoned);
                }

                EndCall(i);
                return;
            }
        }
    }

    /// The host is stopping with this call unfinished: it ends with an error result saying `why`,
    /// its state disposed, and the response line to send its caller is returned. `line` is the
    /// call's message, for its id. Null when the id names no call in flight.
    public string? StopCall(ulong callId, string line, string why)
    {
        if (callId == 0)
        {
            return null;
        }

        for (int i = 0; i < m_calls.Count; i++)
        {
            if (m_calls[i].Call.Id != callId)
            {
                continue;
            }

            JsonParseResult parsed = new JsonParseResult();
            JsonParser.Parse(line, parsed);
            JsonValue? id = (parsed.Ok && (parsed.Value != null) && parsed.Value.IsObject)
                ? parsed.Value.Get("id")
                : null;
            Report(m_calls[i], ToolCallPhase.Finished, true, why);
            EndCall(i);
            return MakeResult(id, MakeContent(true, why)).ToString();
        }

        return null;
    }

    /// Registers a static resource.
    public void RegisterResource(string uri, string name, string mimeType, string description,
        Resource.Reader reader) =>
        m_resources.Add(new Resource(uri, name, mimeType, description, reader));

    /// Registers a dynamic set.
    public void RegisterResourceProvider(ResourceProvider provider) => m_providers.Add(provider);

    /// Handles ONE message and says how it went: Answered with the response line in outResponse,
    /// Notification with nothing to write, or NotFinished, where a tool asked to be re-entered and
    /// the transport hands the SAME line in again on its next pump.
    ///
    /// Malformed input never throws: it becomes a protocol error line, because a crash on bad
    /// input is a denial of service on a process an agent is driving.
    ///
    /// callId is the transport's identity for the message, the same every time it hands an
    /// unfinished call back in (the HTTP host numbers each pending request). Nought when it has
    /// none: the call is then known by its line, so a transport re-entering one line at a time
    /// needs nothing more.
    public LineState HandleLine(string line, out string outResponse, ulong callId = 0)
    {
        m_callId = callId;
        m_callLine = line;
        outResponse = string.Empty;

        JsonParseResult parsed = new JsonParseResult();
        JsonParser.Parse(line, parsed);

        if (!parsed.Ok)
        {
            return WriteError(null, RpcError.ParseError, "Parse error", out outResponse);
        }

        JsonValue? message = parsed.Value;

        // A top level array is a batch, which later revisions of the specification dropped.
        if ((message != null) && message.IsArray)
        {
            return WriteError(null, RpcError.InvalidRequest,
                "Batch requests are not supported", out outResponse);
        }

        if ((message == null) || !message.IsObject)
        {
            return WriteError(null, RpcError.InvalidRequest, "Invalid Request", out outResponse);
        }

        JsonValue? method = message.Get("method");
        JsonValue? id = message.Get("id");
        bool hasId = message.Has("id");

        if ((method == null) || !method.IsString)
        {
            if (hasId)
            {
                return WriteError(id, RpcError.InvalidRequest,
                    "Invalid Request: 'method' must be a string", out outResponse);
            }

            // A malformed notification is ignored, which is what JSON-RPC asks for.
            return LineState.Notification;
        }

        // No id means a notification. Every one of them, including initialized and cancelled, is
        // accepted SILENTLY.
        if (!hasId)
        {
            return LineState.Notification;
        }

        JsonValue? response = Dispatch(method.AsString(), message.Get("params"), id);
        if (response == null)
        {
            return LineState.NotFinished;
        }

        outResponse = response.ToString();
        return LineState.Answered;
    }

    // ---- Dispatch ---------------------------------------------------------------------------

    /// The response to send, or null when a tool is not finished.
    private JsonValue? Dispatch(string method, JsonValue? parameters, JsonValue? id) =>
        method switch
        {
            "initialize" => Initialize(id, parameters),
            "ping" => MakeResult(id, JsonValue.MakeObject()),
            "tools/list" => ToolsList(id),
            "tools/call" => ToolsCall(id, parameters),
            "resources/list" => ResourcesList(id),
            "resources/read" => ResourcesRead(id, parameters),
            _ => MakeError(id, RpcError.MethodNotFound,
                string.Create(CultureInfo.InvariantCulture, $"method not found: {method}")),
        };

    private JsonValue Initialize(JsonValue? id, JsonValue? parameters)
    {
        // Who connected, as it named itself; a client that names nothing replaces the last one
        // with nobody in particular.
        m_clientName = string.Empty;
        m_clientVersion = string.Empty;
        JsonValue? client = parameters?.Get("clientInfo");
        if (client != null)
        {
            JsonValue? clientName = client.Get("name");
            JsonValue? clientVersion = client.Get("version");
            if ((clientName != null) && clientName.IsString)
            {
                m_clientName = clientName.AsString();
            }

            if ((clientVersion != null) && clientVersion.IsString)
            {
                m_clientVersion = clientVersion.AsString();
            }
        }

        JsonValue result = JsonValue.MakeObject();
        result.Set("protocolVersion", JsonValue.MakeString(ProtocolVersion));

        JsonValue capabilities = JsonValue.MakeObject();

        // Present but empty: the presence of the key is what advertises the capability.
        capabilities.Set("tools", JsonValue.MakeObject());
        capabilities.Set("resources", JsonValue.MakeObject());
        result.Set("capabilities", capabilities);

        JsonValue info = JsonValue.MakeObject();
        info.Set("name", JsonValue.MakeString(m_serverName));
        info.Set("version", JsonValue.MakeString(m_serverVersion));
        result.Set("serverInfo", info);

        return MakeResult(id, result);
    }

    private JsonValue ToolsList(JsonValue? id)
    {
        JsonValue tools = JsonValue.MakeArray();
        foreach (Tool tool in m_tools)
        {
            JsonValue entry = JsonValue.MakeObject();
            entry.Set("name", JsonValue.MakeString(tool.Name));
            entry.Set("description", JsonValue.MakeString(tool.Description));
            entry.Set("inputSchema", tool.InputSchema.Clone());

            JsonValue hints = JsonValue.MakeObject();
            hints.Set("readOnlyHint", JsonValue.MakeBool(tool.Annotations.IsReadOnly));
            hints.Set("destructiveHint", JsonValue.MakeBool(tool.Annotations.IsDestructive));
            hints.Set("idempotentHint", JsonValue.MakeBool(tool.Annotations.IsIdempotent));
            hints.Set("openWorldHint", JsonValue.MakeBool(tool.Annotations.IsOpenWorld));
            entry.Set("annotations", hints);
            tools.Add(entry);
        }

        JsonValue result = JsonValue.MakeObject();
        result.Set("tools", tools);
        return MakeResult(id, result);
    }

    private JsonValue? ToolsCall(JsonValue? id, JsonValue? parameters)
    {
        // Absent arguments are an empty object, so a tool taking none needs no special case; read
        // first, so a refused call is heard with them.
        JsonValue? arguments = parameters?.Get("arguments");
        if ((arguments == null) || arguments.IsNull)
        {
            arguments = JsonValue.MakeObject();
        }

        JsonValue? name = parameters?.Get("name");
        if ((name == null) || !name.IsString)
        {
            return Refuse(id, string.Empty, arguments, ToolAnnotations.ReadOnly,
                "tools/call requires a string 'name'");
        }

        Tool? tool = FindTool(name.AsString());
        if (tool == null)
        {
            return Refuse(id, name.AsString(), arguments, ToolAnnotations.ReadOnly,
                string.Create(CultureInfo.InvariantCulture, $"unknown tool '{name.AsString()}'"));
        }

        if (!McpSchema.ValidateArgs(arguments, tool.InputSchema, out string schemaError))
        {
            return Refuse(id, tool.Name, arguments, tool.Annotations,
                string.Create(CultureInfo.InvariantCulture, $"{tool.Name}: {schemaError}"));
        }

        // Run the tool. One that is not finished is asked again next pump, with the same line and
        // so the same arguments. BOTH finished outcomes are successful JSON-RPC responses: a tool
        // that fails is reported as error CONTENT, because the failure is the agent's business
        // rather than the protocol's.
        JsonValue toolResult = JsonValue.MakeObject();

        // The call this is: the one already in flight under this identity, or a new one.
        int callIndex = FindOrStartCall();
        CallEntry entry = m_calls[callIndex];
        ToolCall call = entry.Call;
        if (!call.IsReentry)
        {
            entry.Tool = tool.Name;
            entry.Arguments = arguments.Clone();
            entry.Annotations = tool.Annotations;
        }

        ulong serial = entry.Serial;
        bool wasInHandler = m_inHandler;
        m_inHandler = true;
        ToolOutcome outcome = RunTool(tool, call, arguments, toolResult, out string toolError);
        m_inHandler = wasInHandler;
        if (!m_inHandler)
        {
            // May end this very call (its tool unregistered).
            ApplyPendingToolChanges();
        }

        callIndex = FindCallBySerial(serial);
        if (callIndex < 0)
        {
            // Its tool went while it ran: answered as finished all the same.
            return MakeResult(id, MakeContent(true, "the tool was removed while it ran"));
        }

        entry = m_calls[callIndex];
        call = entry.Call;
        if (outcome == ToolOutcome.NotFinished)
        {
            if (!call.IsReentry)
            {
                call.IsReentry = true;
                Report(entry, ToolCallPhase.Started);
            }

            return null;
        }

        bool isError = outcome != ToolOutcome.Answered;
        string text = isError ? (toolError ?? string.Empty) : toolResult.ToString();
        JsonValue result = MakeContent(isError, text);
        Report(entry, ToolCallPhase.Finished, isError, text);

        // Answered: its state goes.
        EndCall(FindCallIndex(call));
        return MakeResult(id, result);
    }

    /// Runs the tool through whichever of its two handler shapes it was registered with.
    ///
    /// A method rather than the Beef's ternary, so the error string is declared where it is
    /// filled: a ternary over two out parameters has to declare it a statement earlier, which
    /// the style rules read as a variable that wants inlining.
    private static ToolOutcome RunTool(Tool tool, ToolCall call, JsonValue arguments,
        JsonValue outResult, out string outError) =>
        (tool.CallRun != null)
            ? tool.CallRun(call, arguments, outResult, out outError)
            : tool.Run!(arguments, outResult, out outError);

    /// A tool's answer as MCP content: one text item, with the error flag beside it.
    private static JsonValue MakeContent(bool isError, string text)
    {
        JsonValue item = JsonValue.MakeObject();
        item.Set("type", JsonValue.MakeString("text"));
        item.Set("text", JsonValue.MakeString(text));

        JsonValue content = JsonValue.MakeArray();
        content.Add(item);

        JsonValue result = JsonValue.MakeObject();
        result.Set("isError", JsonValue.MakeBool(isError));
        result.Set("content", content);
        return result;
    }

    private JsonValue ResourcesList(JsonValue? id)
    {
        List<Resource> dynamicResources = [];
        foreach (ResourceProvider provider in m_providers)
        {
            provider.List(dynamicResources);
        }

        JsonValue entries = JsonValue.MakeArray();
        foreach (Resource resource in m_resources)
        {
            entries.Add(DescribeResource(resource));
        }

        foreach (Resource resource in dynamicResources)
        {
            entries.Add(DescribeResource(resource));
        }

        JsonValue result = JsonValue.MakeObject();
        result.Set("resources", entries);
        return MakeResult(id, result);
    }

    private JsonValue ResourcesRead(JsonValue? id, JsonValue? parameters)
    {
        JsonValue? uriValue = parameters?.Get("uri");
        if ((uriValue == null) || !uriValue.IsString)
        {
            return MakeError(id, RpcError.InvalidParams,
                "resources/read requires a string 'uri'");
        }

        string uri = uriValue.AsString();
        string text;
        string mimeType;

        Resource? resource = FindResource(uri);
        if (resource != null)
        {
            mimeType = resource.MimeType;
            if (resource.Read == null)
            {
                // Listed by a provider, so it has no reader of its own and should have been
                // read through the provider. Reaching here means it was registered without one.
                return MakeError(id, RpcError.InternalError, string.Empty);
            }

            if (!resource.Read(out text, out string readError))
            {
                return MakeError(id, RpcError.InternalError, readError);
            }
        }
        else if (!ReadFromProviders(uri, out text, out string error, out mimeType))
        {
            return (error.Length == 0)
                ? MakeError(id, RpcError.InvalidParams,
                    string.Create(CultureInfo.InvariantCulture, $"unknown resource '{uri}'"))
                : MakeError(id, RpcError.InternalError, error);
        }

        JsonValue entry = JsonValue.MakeObject();
        entry.Set("uri", JsonValue.MakeString(uri));
        entry.Set("mimeType", JsonValue.MakeString(mimeType));
        entry.Set("text", JsonValue.MakeString(text));

        JsonValue contents = JsonValue.MakeArray();
        contents.Add(entry);

        JsonValue result = JsonValue.MakeObject();
        result.Set("contents", contents);
        return MakeResult(id, result);
    }

    /// Offers the uri to each provider in turn. True when one answered; an error left behind means
    /// a provider CLAIMED the uri and failed, which is a different answer from nobody owning it.
    private bool ReadFromProviders(string uri, out string outText, out string outError,
        out string outMimeType)
    {
        outText = string.Empty;
        outError = string.Empty;
        outMimeType = string.Empty;

        foreach (ResourceProvider provider in m_providers)
        {
            switch (provider.Read(uri, out outText, out outError))
            {
                case ResourceReadOutcome.NotMine:
                    continue;

                case ResourceReadOutcome.Failed:
                    if (outError.Length == 0)
                    {
                        outError = "resource read failed";
                    }

                    return false;

                case ResourceReadOutcome.Ok:
                    // The mime type comes from the provider's own listing, which is the only place
                    // that knows it.
                    outMimeType = "text/plain";
                    List<Resource> listed = [];
                    provider.List(listed);
                    foreach (Resource entry in listed)
                    {
                        if (string.Equals(entry.Uri, uri, StringComparison.Ordinal))
                        {
                            outMimeType = entry.MimeType;
                            break;
                        }
                    }

                    return true;

                default:
                    continue;
            }
        }

        return false;
    }

    private static JsonValue DescribeResource(Resource resource)
    {
        JsonValue entry = JsonValue.MakeObject();
        entry.Set("uri", JsonValue.MakeString(resource.Uri));
        entry.Set("name", JsonValue.MakeString(resource.Name));
        entry.Set("mimeType", JsonValue.MakeString(resource.MimeType));
        entry.Set("description", JsonValue.MakeString(resource.Description));
        return entry;
    }

    private Tool? FindTool(string name)
    {
        foreach (Tool tool in m_tools)
        {
            if (string.Equals(tool.Name, name, StringComparison.Ordinal))
            {
                return tool;
            }
        }

        return null;
    }

    private Resource? FindResource(string uri)
    {
        foreach (Resource resource in m_resources)
        {
            if (string.Equals(resource.Uri, uri, StringComparison.Ordinal))
            {
                return resource;
            }
        }

        return null;
    }

    // ---- Calls in flight ---------------------------------------------------------------------

    /// The index of the call in flight under the current identity, a new one started when there is
    /// none.
    private int FindOrStartCall()
    {
        for (int i = 0; i < m_calls.Count; i++)
        {
            CallEntry existing = m_calls[i];
            bool mine = (m_callId != 0)
                ? (existing.Call.Id == m_callId)
                : ((existing.Line != null)
                    && string.Equals(existing.Line, m_callLine, StringComparison.Ordinal));
            if (mine)
            {
                return i;
            }
        }

        CallEntry entry = new CallEntry
        {
            Call = new ToolCall { Id = m_callId },
            Serial = m_nextSerial++,
            Line = (m_callId == 0) ? m_callLine : null,
        };

        m_calls.Add(entry);
        return m_calls.Count - 1;
    }

    private int FindCallIndex(ToolCall call)
    {
        for (int i = 0; i < m_calls.Count; i++)
        {
            if (ReferenceEquals(m_calls[i].Call, call))
            {
                return i;
            }
        }

        return -1;
    }

    /// The index of the call with server number serial; -1 when it has gone.
    private int FindCallBySerial(ulong serial)
    {
        for (int i = 0; i < m_calls.Count; i++)
        {
            if (m_calls[i].Serial == serial)
            {
                return i;
            }
        }

        return -1;
    }

    /// The call is over: it goes, and the state it was holding is disposed.
    ///
    /// The Beef deleted the entry, and its ToolCall deleted State, so a tool put its cleanup in
    /// its state's destructor. Here a state with something to release implements IDisposable and
    /// this is where it is disposed; one that holds only managed memory needs nothing.
    private void EndCall(int index)
    {
        if (index < 0)
        {
            return;
        }

        (m_calls[index].Call.State as IDisposable)?.Dispose();
        m_calls.RemoveAt(index);
    }

    // ---- The tool table ----------------------------------------------------------------------

    /// Adds tool now, or when the running handler returns.
    private void AddTool(Tool tool)
    {
        if (m_inHandler)
        {
            m_pendingToolChanges.Add(new PendingToolChange { Tool = tool });
            return;
        }

        m_tools.Add(tool);
    }

    /// The changes made while a handler ran, in order.
    private void ApplyPendingToolChanges()
    {
        while (m_pendingToolChanges.Count != 0)
        {
            PendingToolChange change = m_pendingToolChanges[0];
            m_pendingToolChanges.RemoveAt(0);
            if (change.Remove)
            {
                _ = UnregisterTool(change.Name);
            }
            else if (change.Tool != null)
            {
                m_tools.Add(change.Tool);
            }
        }
    }

    // ---- The observer ------------------------------------------------------------------------

    private void Report(CallEntry entry, ToolCallPhase phase, bool isError = false,
        string result = "")
    {
        if (m_toolObserver == null)
        {
            return;
        }

        m_toolObserver(new ToolCallReport
        {
            Serial = entry.Serial,
            Phase = phase,
            Tool = entry.Tool,
            Arguments = entry.Arguments ?? JsonValue.MakeObject(),
            Annotations = entry.Annotations,
            IsError = isError,
            Result = result,
            Elapsed = entry.Clock.Elapsed,
        });
    }

    /// Answers a tools/call refused before any tool ran (-32602), and tells the observer, with a
    /// serial of its own.
    private JsonValue Refuse(JsonValue? id, string tool, JsonValue arguments,
        ToolAnnotations annotations, string why)
    {
        m_toolObserver?.Invoke(new ToolCallReport
        {
            Serial = m_nextSerial++,
            Phase = ToolCallPhase.Refused,
            Tool = tool,
            Arguments = arguments,
            Annotations = annotations,
            IsError = true,
            Result = why,
        });

        return MakeError(id, RpcError.InvalidParams, why);
    }

    // ---- Envelopes ---------------------------------------------------------------------------

    /// The response envelope. The id is ECHOED VERBATIM, so a string id stays a string and a
    /// number stays a number, which is what a client matches its request against.
    private static JsonValue Envelope(JsonValue? id)
    {
        JsonValue response = JsonValue.MakeObject();
        response.Set("jsonrpc", JsonValue.MakeString("2.0"));
        response.Set("id", (id != null) ? id.Clone() : JsonValue.MakeNull());
        return response;
    }

    private static JsonValue MakeResult(JsonValue? id, JsonValue result)
    {
        JsonValue response = Envelope(id);
        response.Set("result", result);
        return response;
    }

    private static JsonValue MakeError(JsonValue? id, RpcError code, string message)
    {
        JsonValue error = JsonValue.MakeObject();
        error.Set("code", JsonValue.MakeNumber((int)code));
        error.Set("message", JsonValue.MakeString(message));

        JsonValue response = Envelope(id);
        response.Set("error", error);
        return response;
    }

    private static LineState WriteError(JsonValue? id, RpcError code, string message,
        out string outResponse)
    {
        outResponse = MakeError(id, code, message).ToString();
        return LineState.Answered;
    }

    /// A change to the tool table made while a handler ran, applied when it returns.
    private sealed class PendingToolChange
    {
        public bool Remove;

        /// The tool to remove.
        public string Name = string.Empty;

        /// The tool to add.
        public Tool? Tool;
    }

    /// A call in flight, known by the transport's id, or by its line when it gave none.
    private sealed class CallEntry
    {
        public required ToolCall Call;

        /// The line, when the call has no id.
        public string? Line;

        /// The server's number for the call, the same in each of its reports.
        public required ulong Serial;

        /// The tool it calls, what it was called with and the tool's annotations, for its reports.
        public string Tool = string.Empty;

        public JsonValue? Arguments;
        public ToolAnnotations Annotations;

        /// Since its first entry.
        public Stopwatch Clock { get; } = Stopwatch.StartNew();
    }
}
