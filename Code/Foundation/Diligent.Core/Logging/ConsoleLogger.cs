using System;
using System.Text;

namespace Diligent.Core.Logging;

/// Writes to the console, colouring each line by level.
public sealed class ConsoleLogger : BaseLogger
{
    private readonly ConsoleLoggerOptions m_options;

    public ConsoleLogger(
        LogLevel minimumLogLevel,
        string name,
        ILogFormatter? formatter = null,
        ConsoleLoggerOptions? options = null)
        : base(minimumLogLevel, name, formatter)
    {
        // Nullable rather than a defaulted struct parameter: a C# default parameter has to be a
        // constant, and the constant for a struct is `default`, which here is black on black.
        m_options = options ?? new ConsoleLoggerOptions();
    }

    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
    {
        ConsoleColor original = Console.ForegroundColor;
        Console.ForegroundColor = m_options.GetColor(logLevel, original);

        // One call, as the Beef's was, so two threads cannot interleave the line and its newline.
        // The builder goes out as it stands rather than through a string.
        Console.Out.WriteLine(line);
        Console.ForegroundColor = original;
    }
}
