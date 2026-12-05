using System.Text;

namespace Diligent.Core.Logging;

/// Writes to the platform debugger output.
///
/// Through Trace rather than Debug, because C#'s `Debug.WriteLine` is compiled out of a build
/// without DEBUG defined, and a debugger logger is still wanted in a release build that is being
/// debugged. Trace's default listener is the same OutputDebugString this was reaching for.
public sealed class DebugLogger : BaseLogger
{
    public DebugLogger(LogLevel minimumLogLevel, string name, ILogFormatter? formatter = null)
        : base(minimumLogLevel, name, formatter)
    {
    }

    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line) =>
        System.Diagnostics.Trace.WriteLine(line.ToString());
}
