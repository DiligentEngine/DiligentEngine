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
        // NO COLOUR IN A BROWSER, and this is not a nicety: Console.ForegroundColor THROWS
        // PlatformNotSupportedException on browser-wasm, both reading and writing, so a coloured
        // line takes the whole log call down. It surfaced as "Arg_PlatformNotSupported" out of
        // WebGpuBackend.EnumerateNow the first time a web host installed a logger at all; before
        // that every browser sample ran without one, so Current was null and nothing wrote.
        //
        // The console the browser shows is a devtools console that colours by level itself.
        if (OperatingSystem.IsBrowser())
        {
            Console.Out.WriteLine(line);
            return;
        }

        ConsoleColor original = Console.ForegroundColor;
        Console.ForegroundColor = m_options.GetColor(logLevel, original);

        // One call, as the Beef's was, so two threads cannot interleave the line and its newline.
        // The builder goes out as it stands rather than through a string.
        Console.Out.WriteLine(line);
        Console.ForegroundColor = original;
    }
}
