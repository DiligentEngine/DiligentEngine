using System;

namespace Diligent.Core.Logging;

/// Somewhere log messages go.
///
/// The Beef's `Log` took the format and its arguments rather than a finished string, so an
/// implementation could check the level before paying to format. That check now happens one step
/// earlier, in <see cref="LogMessage"/>'s constructor, before the interpolated string's holes are
/// evaluated at all; by the time a message reaches a logger the decision has been made and the
/// text exists. So this member takes the finished line, and is called Write rather than Log to
/// say that it no longer formats anything. The level-named frontend is in
/// <see cref="LoggerExtensions"/>, so every implementation gets it without inheriting anything.
///
/// <see cref="IsEnabled"/> is on the interface because the handler asks it through this, which is
/// also the one place that knows whether a composite's own level has already said no.
public interface ILogger
{
    LogLevel MinimumLogLevel { get; set; }

    string Name { get; }

    bool IsEnabled(LogLevel logLevel);

    void Write(LogLevel logLevel, ReadOnlySpan<char> message);

    /// A line with the references it carries (borrowed for the call). A logger that keeps none (a
    /// console, a file, the fixed size ring) writes the text alone, which is the default.
    void WriteReferenced(
        LogLevel logLevel, ReadOnlySpan<LogReference> references, ReadOnlySpan<char> message) =>
        Write(logLevel, message);
}
