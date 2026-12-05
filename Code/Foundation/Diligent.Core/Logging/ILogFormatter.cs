using System;
using System.Text;

namespace Diligent.Core.Logging;

/// Turns a logger, a level and a message into the line that gets written.
///
/// The Beef called the template property `Format` as well as the method. C# will not have a
/// property and a method of one name on one type, so the template is <see cref="Template"/>,
/// which is what it was called in prose anyway.
public interface ILogFormatter
{
    /// The template this formatter applies, for callers that want to show or edit it.
    string Template { get; }

    void Format(
        ILogger logger, LogLevel logLevel, ReadOnlySpan<char> message, StringBuilder output);
}
