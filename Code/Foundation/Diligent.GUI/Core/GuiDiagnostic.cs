namespace Diligent.GUI;

/// What a loader or parser says about its input: a line (1-based; 0 when it is not known) and a
/// message. The markup loader and the CSS parser fill a list of them when given one, so a cook can
/// warn of what they dropped or fail on what they could not read; without one they log, as a
/// running GUI does.
public sealed class GuiDiagnostic
{
    public Severity Level { get; set; } = Severity.Warning;

    /// 1-based; 0 when not known.
    public uint Line { get; set; }

    /// A string rather than the Beef's owned `String`: the collector owns it, so nothing here has
    /// a destructor and a caller may keep the message it was given.
    public string Message { get; set; } = string.Empty;

    public enum Severity : byte
    {
        /// Something was dropped; the rest stands.
        Warning,

        /// The input could not be read.
        Error,
    }
}
