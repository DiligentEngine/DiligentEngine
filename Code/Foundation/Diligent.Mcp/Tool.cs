using Diligent.Json;

namespace Diligent.Mcp;

/// A registered tool: its identity, the schema its arguments are checked against, and the handler
/// that runs it.
///
/// The handler reports failure through a MESSAGE rather than a code, because that text is what
/// reaches the agent and is the only thing it can act on.
///
/// The Beef carried a Context field on every tool, OWNED, "so it dies with the tool", because a
/// Beef closure has no destructor and could not free what it captured. A C# lambda's captures are
/// the collector's, so the field has nothing to do and is gone; a handler simply closes over what
/// it needs.
public sealed class Tool
{
    public string Name;
    public string Description;

    /// Emitted verbatim in tools/list and used to validate a call.
    public JsonValue InputSchema;

    /// What the tool does to the world, emitted in tools/list.
    public ToolAnnotations Annotations;

    public Handler? Run;

    /// Set instead of Run for a tool that sees its call.
    public CallHandler? CallRun;

    public Tool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, Handler run)
    {
        Name = name;
        Description = description;
        InputSchema = inputSchema;
        Annotations = annotations;
        Run = run;
    }

    public Tool(string name, string description, JsonValue inputSchema,
        ToolAnnotations annotations, CallHandler run)
    {
        Name = name;
        Description = description;
        InputSchema = inputSchema;
        Annotations = annotations;
        CallRun = run;
    }

    /// Fills outResult and answers, or fills outError and fails. A failure here is a tool failure,
    /// not a protocol error, and still travels as a successful response. A handler that must let
    /// its host make progress first answers NotFinished; see ToolOutcome.
    public delegate ToolOutcome Handler(JsonValue arguments, JsonValue outResult,
        out string outError);

    /// A handler that sees its call: what a tool answering NotFinished uses, keeping what it
    /// started in the call's State.
    public delegate ToolOutcome CallHandler(ToolCall call, JsonValue arguments,
        JsonValue outResult, out string outError);
}
