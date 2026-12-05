using System;
using System.Collections.Generic;

namespace Diligent.Core.Logging;

/// Fans one log call out to several loggers.
///
/// Keeping it as an ILogger rather than as a sink list inside every logger means a caller who
/// wants console-and-file composes two loggers, and a caller who wants one pays for nothing.
///
/// It implements <see cref="ILogger"/> directly rather than extending <see cref="BaseLogger"/>,
/// so each child applies its OWN level filter and formatter. Running the formatter here and
/// passing the result down would flatten every child's formatter into this one's. What IS done
/// once is the interpolation, which was never per child: the Beef re-formatted the message inside
/// every one of them.
///
/// The Beef's Add took an owns flag, because something had to delete a child. Here one rule
/// replaces it: adding a logger hands it over, Remove takes it back, and
/// <see cref="Dispose"/> disposes the children that hold anything. That is the same chain the
/// Beef had when a global logger owned a composite that owned a file logger.
public sealed class CompositeLogger : ILogger, IDisposable
{
    private readonly List<ILogger> m_loggers = [];

    public CompositeLogger(LogLevel minimumLogLevel, string name)
    {
        MinimumLogLevel = minimumLogLevel;
        Name = name;
    }

    public LogLevel MinimumLogLevel { get; set; }

    public string Name { get; }

    public int Count => m_loggers.Count;

    public bool IsEnabled(LogLevel logLevel) =>
        logLevel >= MinimumLogLevel && logLevel < LogLevel.None;

    public void Add(ILogger? logger)
    {
        // Ignored rather than stored as a hole that would fault on dispatch.
        if (logger is null)
        {
            return;
        }

        m_loggers.Add(logger);
    }

    /// Removes without disposing: the caller taking it back is taking the lifetime back too.
    public bool Remove(ILogger logger) => m_loggers.Remove(logger);

    public void Dispose()
    {
        foreach (ILogger logger in m_loggers)
        {
            (logger as IDisposable)?.Dispose();
        }

        m_loggers.Clear();
    }

    /// The composite's own level gates the whole fan-out; each child then applies its own, so a
    /// child can be quieter than the composite but not louder.
    public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        foreach (ILogger logger in m_loggers)
        {
            logger.Write(logLevel, message);
        }
    }

    /// As <see cref="Write"/>, the references passed on: a child that keeps them gets them, the
    /// others the text.
    public void WriteReferenced(
        LogLevel logLevel, ReadOnlySpan<LogReference> references, ReadOnlySpan<char> message)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        foreach (ILogger logger in m_loggers)
        {
            if (references.IsEmpty)
            {
                logger.Write(logLevel, message);
            }
            else
            {
                logger.WriteReferenced(logLevel, references, message);
            }
        }
    }
}
