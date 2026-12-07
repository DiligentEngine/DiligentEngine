using System;
using Diligent.Json;

namespace Diligent.Mcp;

/// Where a tools/call is when the tool observer hears of it.
public enum ToolCallPhase : byte
{
    /// The tool answered NotFinished the first time: it keeps running across pumps.
    Started,

    /// The tool answered.
    Finished,

    /// It ended unanswered: its caller went away.
    Abandoned,

    /// No tool ran: the call named no tool or an unknown one, or its arguments did not fit the
    /// schema.
    Refused,
}

/// One step of a tools/call, as the tool observer hears it. A call that answers at once is heard
/// once, Finished; one that answers NotFinished is heard Started, then Finished or Abandoned; one
/// refused before any tool ran (an unknown tool, arguments the schema refuses) is heard once,
/// Refused, with the refusal as its result. The other methods are not heard. What it points at is
/// BORROWED for the observer's call.
public struct ToolCallReport
{
    /// The server's number for the call, the same in each of its reports.
    public ulong Serial;

    public ToolCallPhase Phase;
    public string Tool;

    /// The validated arguments; never null (no arguments read as an empty object).
    public JsonValue Arguments;

    /// The tool's.
    public ToolAnnotations Annotations;

    /// Finished: the tool failed; Refused: always.
    public bool IsError;

    /// Finished: the answer's text (its JSON) or the error message; Refused: why.
    public string Result;

    /// From the call's first entry to this report.
    public TimeSpan Elapsed;
}
