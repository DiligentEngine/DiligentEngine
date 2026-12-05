using System;
using System.Text;

namespace Diligent.Core.Logging;

/// The default line shape: "[name] [level] message", driven by a template so a host can change
/// the arrangement without writing a formatter.
public sealed class DefaultLogFormatter : ILogFormatter
{
    public const string DefaultTemplate = "[[loggerName]] [[logLevel]] [message]";

    private const string LoggerNamePlaceholder = "[loggerName]";
    private const string LogLevelPlaceholder = "[logLevel]";
    private const string MessagePlaceholder = "[message]";

    public DefaultLogFormatter(string template = DefaultTemplate)
    {
        Template = template;
    }

    public string Template { get; }

    /// The Beef appended the template and then ran three `Replace` passes over it, each of which
    /// had to turn the message into a string of its own. This walks the template once instead,
    /// appending each run of literal text and substituting each placeholder where it stands, so
    /// nothing in between is built. The result is the same, the doubled brackets of the default
    /// template included: at the first '[' of "[[loggerName]]" no placeholder matches, so it goes
    /// out as a literal bracket, and the one after it matches.
    public void Format(
        ILogger logger, LogLevel logLevel, ReadOnlySpan<char> message, StringBuilder output)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(output);

        ReadOnlySpan<char> template = Template;
        int at = 0;
        while (at < template.Length)
        {
            int next = template[at..].IndexOf('[');
            if (next < 0)
            {
                _ = output.Append(template[at..]);
                return;
            }

            _ = output.Append(template.Slice(at, next));
            at += next;

            ReadOnlySpan<char> rest = template[at..];
            if (rest.StartsWith(LoggerNamePlaceholder, StringComparison.Ordinal))
            {
                _ = output.Append(logger.Name);
                at += LoggerNamePlaceholder.Length;
            }
            else if (rest.StartsWith(LogLevelPlaceholder, StringComparison.Ordinal))
            {
                _ = output.Append(NameOf(logLevel));
                at += LogLevelPlaceholder.Length;
            }
            else if (rest.StartsWith(MessagePlaceholder, StringComparison.Ordinal))
            {
                _ = output.Append(message);
                at += MessagePlaceholder.Length;
            }
            else
            {
                _ = output.Append('[');
                at++;
            }
        }
    }

    /// Spelled out rather than `logLevel.ToString()`, which allocates a string for a name that is
    /// one of six constants.
    public static string NameOf(LogLevel logLevel) => logLevel switch
    {
        LogLevel.Trace => "Trace",
        LogLevel.Debug => "Debug",
        LogLevel.Information => "Information",
        LogLevel.Warning => "Warning",
        LogLevel.Error => "Error",
        LogLevel.Critical => "Critical",
        LogLevel.None => "None",
        _ => "Unknown",
    };
}
