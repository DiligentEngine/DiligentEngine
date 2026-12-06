namespace Diligent.RenderGraph;

/// One validation finding.
///
/// The Beef OWNED its message and its callers deleted the list's items; here the string is the
/// collector's, so Validate's caller takes the list and nothing else.
public sealed class ValidationMessage
{
    public ValidationSeverity Severity { get; set; } = ValidationSeverity.Warning;

    public string Message { get; set; } = string.Empty;

    public ValidationMessage()
    {
    }

    public ValidationMessage(ValidationSeverity severity, string message)
    {
        Severity = severity;
        Message = message;
    }
}
