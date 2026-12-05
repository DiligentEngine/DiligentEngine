using System;
using System.Text;

namespace Diligent.Core.Logging;

/// The shared part of a logger: the level filter, the name, and the formatter.
///
/// The level is checked before the message is built at all, in the interpolated string handler,
/// and again here for a line that arrived as a plain string. Subclasses implement
/// <see cref="WriteFormatted"/> and receive a line that is already formatted. The Beef called
/// that one `LogMessage`, which is the name <see cref="LogMessage"/> the handler now carries.
///
/// The Beef carried formatter OWNERSHIP as well: `SetFormatter` took an owns flag and a formatter
/// the logger had made for itself was deleted by the logger. The collector owns objects here, so
/// the flag, the release path and the two-argument setter are all gone; a formatter is a
/// property, and setting it to null restores the default.
///
/// The Beef's name defaulted to `Compiler.ProjectName`, resolved at the construction site. C# has
/// no comptime equivalent that names the calling project, so the name is a parameter the
/// constructor requires rather than one it guesses wrong.
public abstract class BaseLogger : ILogger
{
    /// One line's scratch per thread. A logger can be called from any thread, and a line is
    /// built and handed on inside one call, so a thread-static buffer costs one allocation per
    /// thread for the life of the process. A formatter must therefore not log.
    [ThreadStatic]
    private static StringBuilder? t_line;

    private ILogFormatter m_formatter;

    protected BaseLogger(LogLevel minimumLogLevel, string name, ILogFormatter? formatter = null)
    {
        MinimumLogLevel = minimumLogLevel;
        Name = name;
        m_formatter = formatter ?? new DefaultLogFormatter();
    }

    public LogLevel MinimumLogLevel { get; set; }

    public string Name { get; }

    /// Setting this to null restores a default formatter.
    public ILogFormatter? Formatter
    {
        get => m_formatter;
        set => m_formatter = value ?? new DefaultLogFormatter();
    }

    public bool IsEnabled(LogLevel logLevel) =>
        logLevel >= MinimumLogLevel && logLevel < LogLevel.None;

    public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        StringBuilder line = t_line ??= new StringBuilder();
        _ = line.Clear();
        m_formatter.Format(this, logLevel, message, line);

        WriteFormatted(logLevel, line);
    }

    /// Spelled out rather than left to the interface's default, so it is reachable through a
    /// logger held as its own type and not only through <see cref="ILogger"/>.
    public virtual void WriteReferenced(
        LogLevel logLevel, ReadOnlySpan<LogReference> references, ReadOnlySpan<char> message) =>
        Write(logLevel, message);

    /// The formatted line, as the StringBuilder it was built in. The Beef handed over a
    /// StringView; a builder lets a sink copy it out in whatever shape it wants (a span for a
    /// ring record, bytes for a file) without the line being turned into a string first.
    protected abstract void WriteFormatted(LogLevel logLevel, StringBuilder line);
}
