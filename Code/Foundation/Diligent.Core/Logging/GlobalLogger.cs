namespace Diligent.Core.Logging;

using System;
using System.Runtime.CompilerServices;

/// The process-wide logger.
///
/// The same exception the job system makes, for the same reason: threading a logger through
/// everything that might want to say something costs more than it buys.
///
/// Ownership still flows down. The application constructs whatever logger it wants, composite or
/// otherwise, and installs it here; Core neither creates one nor decides its shape. The Beef
/// paired every install with an `owns` flag, because a global that owned its logger had to delete
/// it. The collector owns objects here, so there is one rule instead of a flag:
/// <see cref="Shutdown"/> disposes what is installed if it holds anything (a file logger's
/// handle), and <see cref="Detach"/> hands it back without disposing, for a caller that wants to
/// put it back afterwards.
///
/// Code must tolerate its absence: a unit test or headless tool never installs one, so
/// <see cref="Current"/> is nullable rather than an accessor that asserts.
///
/// The Beef declared these at namespace scope with a `Global` on every name, which is what Beef
/// has a static class for: `InitGlobalLogger` is <see cref="Init"/> and `GlobalLog` is
/// <see cref="Log"/>.
public static class GlobalLogger
{
    /// The installed logger, or null when there is none.
    public static ILogger? Current { get; private set; }

    public static bool HasLogger => Current is not null;

    /// A second logger every global line goes to as well, whatever is installed: the crash
    /// watcher's run log, set in a watched child before its Main runs. Init, Shutdown and Detach
    /// leave it alone, since the application's logger comes and goes around it.
    public static ILogger? RunLog { get; set; }

    /// Whether a line at <paramref name="logLevel"/> is wanted by either logger.
    public static bool IsEnabled(LogLevel logLevel) =>
        (Current?.IsEnabled(logLevel) ?? false) || (RunLog?.IsEnabled(logLevel) ?? false);

    /// Installs the global logger, replacing and disposing any previous one.
    public static void Init(ILogger logger)
    {
        Shutdown();
        Current = logger;
    }

    public static void Shutdown()
    {
        ILogger? logger = Current;
        Current = null;
        (logger as IDisposable)?.Dispose();
    }

    /// Detaches the global logger WITHOUT disposing it, handing it back to the caller: for a
    /// scope that wants to listen in, installs a composite of this and its own, and puts this one
    /// back afterwards.
    public static ILogger? Detach()
    {
        ILogger? logger = Current;
        Current = null;
        return logger;
    }

    /// Logs to the global logger if one is installed, and does nothing otherwise.
    ///
    /// This is the safe frontend for code that cannot assume an application started. Nothing in
    /// the message is evaluated when no logger is installed, or when the one installed filters
    /// the level.
    public static void Log(
        LogLevel logLevel,
        [InterpolatedStringHandlerArgument(nameof(logLevel))] ref LogMessage message)
    {
        try
        {
            if (message.Enabled)
            {
                Current?.Write(logLevel, message.Written);
                RunLog?.Write(logLevel, message.Written);
            }
        }
        finally
        {
            message.Dispose();
        }
    }

    /// <see cref="Log"/> with the references the line carries, borrowed for the call: a line a
    /// tool can follow (a file at a line, an asset).
    public static void LogReferenced(
        LogLevel logLevel,
        ReadOnlySpan<LogReference> references,
        [InterpolatedStringHandlerArgument(nameof(logLevel))] ref LogMessage message)
    {
        try
        {
            if (!message.Enabled)
            {
                return;
            }

            RunLog?.Write(logLevel, message.Written);
            ILogger? logger = Current;
            if (logger is null)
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

    /// <see cref="LogReferenced"/> with one reference, borrowed for the call.
    public static void LogAt(
        LogLevel logLevel,
        LogReference reference,
        [InterpolatedStringHandlerArgument(nameof(logLevel))] ref LogMessage message)
    {
        try
        {
            if (!message.Enabled)
            {
                return;
            }

            ReadOnlySpan<LogReference> one = new ReadOnlySpan<LogReference>(in reference);
            Current?.WriteReferenced(logLevel, one, message.Written);
            RunLog?.Write(logLevel, message.Written);
        }
        finally
        {
            message.Dispose();
        }
    }
}
