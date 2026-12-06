namespace Diligent.Json;

/// What a parse produced: the value, or the FIRST problem and where it was.
///
/// The first rather than the last, because the innermost failure is the one that explains the
/// document; everything after it is the unwind.
public sealed class JsonParseResult
{
    public bool Ok { get; internal set; }

    /// A failed parse leaves a Null value here rather than a half built document.
    public JsonValue Value { get; internal set; } = new JsonValue();

    /// Empty on success.
    public string Error { get; internal set; } = string.Empty;

    /// The CHARACTER offset of the error, where the Beef counted bytes: it parsed UTF-8 and this
    /// parses UTF-16. The two agree over ASCII, which is every delimiter JSON has, and differ
    /// inside a string literal that carries non-ASCII text before the fault.
    public int Position { get; internal set; }

    /// Hands the value to the caller, leaving a fresh Null one behind.
    public JsonValue TakeValue()
    {
        JsonValue taken = Value;
        Value = new JsonValue();
        return taken;
    }

    /// Back to an empty success, which is what a reused result starts from.
    public void Clear()
    {
        Ok = false;
        Value = new JsonValue();
        Error = string.Empty;
        Position = 0;
    }
}
