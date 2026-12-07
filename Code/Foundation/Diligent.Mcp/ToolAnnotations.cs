namespace Diligent.Mcp;

/// What a tool does to the world, as MCP's tool annotations say it (tools/list emits them under
/// `annotations`): a client uses them to run reads freely and confirm writes, and the editor host
/// to decide what a call may do unattended. Every registration states its class; there is no
/// default, because an unannotated write reads as a read.
public struct ToolAnnotations
{
    /// readOnlyHint: changes nothing.
    public bool IsReadOnly;

    /// destructiveHint: may overwrite or delete what exists.
    public bool IsDestructive;

    /// idempotentHint: calling again with the same arguments changes nothing more.
    public bool IsIdempotent;

    /// openWorldHint: reaches outside the project, by a path McpPathPolicy allows.
    public bool IsOpenWorld;

    public ToolAnnotations(bool readOnly, bool destructive, bool idempotent, bool openWorld)
    {
        IsReadOnly = readOnly;
        IsDestructive = destructive;
        IsIdempotent = idempotent;
        IsOpenWorld = openWorld;
    }

    /// Reads and reports; changes nothing of the project. A file of its own outside it (a
    /// screenshot, a profiler capture) does not count.
    public static ToolAnnotations ReadOnly => new ToolAnnotations(true, false, true, false);

    /// Adds something new to the project (an asset, a script, an entity) without touching what
    /// exists.
    public static ToolAnnotations Creates => new ToolAnnotations(false, false, false, false);

    /// Replaces existing data (a scene's source); the same call again lands the same state.
    public static ToolAnnotations Overwrites => new ToolAnnotations(false, true, true, false);

    /// Removes what exists (an asset); calling again finds nothing more to remove.
    public static ToolAnnotations Deletes => new ToolAnnotations(false, true, true, false);

    /// Regenerates derived output (a cook, a dist, the open project); nothing authored is lost.
    public static ToolAnnotations Rebuilds => new ToolAnnotations(false, false, true, false);

    /// Changes the editor's SESSION (a page opened, a selection, a play session, a log line) and
    /// no authored data.
    public static ToolAnnotations Adjusts => new ToolAnnotations(false, false, true, false);

    /// Whether the tool changes authored data: it creates, overwrites or deletes (Creates,
    /// Overwrites, Deletes), where a read, a rebuild of derived output or a change to the editor's
    /// session leaves the project's data as it was.
    public readonly bool ChangesAuthoredData =>
        !IsReadOnly && (IsDestructive || !IsIdempotent);

    /// The same, for a tool that takes a path outside the project (a file to import, a project to
    /// open): only in the folders McpPathPolicy allows.
    public readonly ToolAnnotations OpenWorld
    {
        get
        {
            ToolAnnotations annotations = this;
            annotations.IsOpenWorld = true;
            return annotations;
        }
    }
}
