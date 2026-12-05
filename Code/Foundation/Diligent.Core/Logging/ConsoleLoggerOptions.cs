using System;

namespace Diligent.Core.Logging;

/// Per-level console colours.
///
/// `default(ConsoleLoggerOptions)` is every level Black, which is not these defaults: C# runs the
/// parameterless constructor for `new ConsoleLoggerOptions()` and skips it for `default`, where a
/// Beef struct's field initialisers applied to both. Every caller that wants the defaults says
/// `new`, and <see cref="ConsoleLogger"/> takes a nullable so that passing nothing means the
/// defaults rather than black on black.
public struct ConsoleLoggerOptions
{
    public ConsoleColor Trace = ConsoleColor.White;
    public ConsoleColor Debug = ConsoleColor.Gray;
    public ConsoleColor Information = ConsoleColor.Blue;
    public ConsoleColor Warning = ConsoleColor.Yellow;
    public ConsoleColor Error = ConsoleColor.Red;
    public ConsoleColor Critical = ConsoleColor.DarkRed;

    public ConsoleLoggerOptions()
    {
    }

    public readonly ConsoleColor GetColor(LogLevel logLevel, ConsoleColor defaultColor) =>
        logLevel switch
        {
            LogLevel.Trace => Trace,
            LogLevel.Debug => Debug,
            LogLevel.Information => Information,
            LogLevel.Warning => Warning,
            LogLevel.Error => Error,
            LogLevel.Critical => Critical,
            _ => defaultColor,
        };
}
