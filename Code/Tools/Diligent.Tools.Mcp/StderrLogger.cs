using System;
using System.Text;
using Diligent.Core.Logging;

namespace Diligent.Tools.Mcp;

/// Every engine log line to standard error: standard output is the JSON-RPC wire, and a stray line
/// there corrupts the protocol stream.
internal sealed class StderrLogger : BaseLogger
{
    internal StderrLogger(LogLevel minimumLogLevel)
        : base(minimumLogLevel, "Mcp")
    {
    }

    /// The Beef overrode `LogMessage`; the port's base calls its subclass through
    /// `WriteFormatted`, with the line already formatted.
    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
    {
        // One call, so two threads cannot interleave the line and its newline, and a flush after
        // it: an agent reads the wire on stdout and the diagnosis on stderr as the run goes.
        Console.Error.WriteLine(line);
        Console.Error.Flush();
    }
}
