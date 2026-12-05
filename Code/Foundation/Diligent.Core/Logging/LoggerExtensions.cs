using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core.Logging;

/// The frontend, as extensions so it exists once for every <see cref="ILogger"/> rather than
/// being repeated per implementation or forced through a base class.
///
/// Every one of these takes an interpolated string, and nothing inside it is evaluated unless the
/// logger's level admits the line. The Beef's version reached `Log` with the arguments boxed and
/// unformatted, which cost the boxing; this costs nothing at all.
///
/// A message that is already a string, rather than an interpolation, goes to
/// <see cref="ILogger.Write"/> directly, since there is nothing left to decide.
public static class LoggerExtensions
{
    public static void Log(
        this ILogger logger,
        LogLevel logLevel,
        [InterpolatedStringHandlerArgument(nameof(logger), nameof(logLevel))]
        ref LogMessage message)
    {
        try
        {
            if (message.Enabled)
            {
                logger.Write(logLevel, message.Written);
            }
        }
        finally
        {
            message.Dispose();
        }
    }

    /// A line with the references it carries (borrowed for the call): a line a tool can follow,
    /// a file at a line, an asset.
    public static void LogReferenced(
        this ILogger logger,
        LogLevel logLevel,
        ReadOnlySpan<LogReference> references,
        [InterpolatedStringHandlerArgument(nameof(logger), nameof(logLevel))]
        ref LogMessage message)
    {
        try
        {
            if (!message.Enabled)
            {
                return;
            }

            if (references.IsEmpty)
            {
                logger.Write(logLevel, message.Written);
            }
            else
            {
                logger.WriteReferenced(logLevel, references, message.Written);
            }
        }
        finally
        {
            message.Dispose();
        }
    }

    public static void LogTrace(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))] ref LogMessage<TraceLevel> message) =>
        WriteLevelled(logger, LogLevel.Trace, ref message);

    public static void LogDebug(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))] ref LogMessage<DebugLevel> message) =>
        WriteLevelled(logger, LogLevel.Debug, ref message);

    public static void LogInformation(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))]
        ref LogMessage<InformationLevel> message) =>
        WriteLevelled(logger, LogLevel.Information, ref message);

    public static void LogWarning(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))] ref LogMessage<WarningLevel> message) =>
        WriteLevelled(logger, LogLevel.Warning, ref message);

    public static void LogError(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))] ref LogMessage<ErrorLevel> message) =>
        WriteLevelled(logger, LogLevel.Error, ref message);

    public static void LogCritical(
        this ILogger logger,
        [InterpolatedStringHandlerArgument(nameof(logger))] ref LogMessage<CriticalLevel> message) =>
        WriteLevelled(logger, LogLevel.Critical, ref message);

    private static void WriteLevelled<TLevel>(
        ILogger logger, LogLevel logLevel, ref LogMessage<TLevel> message)
        where TLevel : struct, ILogLevelTag
    {
        try
        {
            if (message.Enabled)
            {
                logger.Write(logLevel, message.Written);
            }
        }
        finally
        {
            message.Dispose();
        }
    }
}
