using System;
using System.Collections.Generic;
using System.Diagnostics;
using Diligent.Core.Logging;

namespace Diligent.Editor.Project;

/// The log capture every editor domain host uses (the editor application's console panel, the MCP
/// hosts' log_read, the cook and export tools): ONE thread safe bounded logger, added to the global
/// composite logger first thing in main, so every line the engine logs across the run is retained
/// and nothing has to swap the logger.
///
/// Entries keep full fidelity strings, where the ring logger truncates to a record's fixed
/// capacity, useless for a build error or a file path, and the references the log call attached,
/// and carry a monotonic sequence so a main thread consumer, the console panel or the MCP
/// log_read, polls incrementally with CollectSince. When the ring is full the oldest entry drops
/// but sequences keep advancing, so a consumer can tell, and report, that it missed some.
///
/// The category is read off the message: the engine's convention is a "Subsystem: text" prefix,
/// and a line without one has an empty category.
///
/// THE TWO FORMATTING ENTRY POINTS ARE GONE, as they are everywhere else in the port: a logger
/// takes the finished line (`Write`, `WriteReferenced`), because the level check now happens in the
/// interpolated handler before a hole is evaluated.
public sealed class EditorLogBuffer : ILogger
{
    private readonly List<EditorLogEntry> m_entries = [];
    private readonly int m_capacity;
    private readonly object m_lock = new object();

    /// Since it was made: each entry's time.
    private readonly Stopwatch m_clock = Stopwatch.StartNew();

    private int m_head;
    private ulong m_nextSequence = 1;
    private ulong m_dropped;

    public EditorLogBuffer(int capacity = 4096, LogLevel minimumLogLevel = LogLevel.Trace,
        string name = "Diligent.Editor.Project")
    {
        m_capacity = (capacity > 0) ? capacity : 1;
        MinimumLogLevel = minimumLogLevel;
        Name = name;
    }

    public LogLevel MinimumLogLevel { get; set; }

    public string Name { get; }

    public int Count
    {
        get
        {
            lock (m_lock)
            {
                return m_entries.Count;
            }
        }
    }

    /// The sequence of the most recently written entry, 0 when nothing was written yet.
    public ulong LatestSequence
    {
        get
        {
            lock (m_lock)
            {
                return m_nextSequence - 1;
            }
        }
    }

    /// Entries evicted before a collection saw them, for an "N dropped" signal.
    public ulong DroppedCount
    {
        get
        {
            lock (m_lock)
            {
                return m_dropped;
            }
        }
    }

    public bool IsEnabled(LogLevel logLevel) =>
        (logLevel >= MinimumLogLevel) && (logLevel < LogLevel.None);

    /// Retains one finished line. Also the way a host drops a marker of its own into the stream.
    public void Write(LogLevel logLevel, ReadOnlySpan<char> message) =>
        WriteReferenced(logLevel, default, message);

    /// As Write, keeping copies of the references the line carries.
    public void WriteReferenced(LogLevel logLevel, ReadOnlySpan<LogReference> references,
        ReadOnlySpan<char> message)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        lock (m_lock)
        {
            EditorLogEntry entry;
            if (m_entries.Count < m_capacity)
            {
                entry = new EditorLogEntry();
                m_entries.Add(entry);
            }
            else
            {
                // Full: overwrite the oldest in place and advance the head.
                entry = m_entries[m_head];
                m_head = (m_head + 1) % m_capacity;
                m_dropped++;
            }

            entry.Level = logLevel;
            SplitCategory(message, out string category, out string text);
            entry.Category = category;
            entry.Message = text;
            entry.Sequence = m_nextSequence++;
            entry.Time = m_clock.Elapsed;
            entry.References.Clear();

            // An attached reference stands for the whole line, so the category split leaves it be.
            foreach (LogReference reference in references)
            {
                entry.References.Add(reference.Clone());
            }
        }
    }

    /// Appends a COPY of every retained entry with sequence &gt; sinceSequence to `outEntries`,
    /// oldest first, and returns the new high water sequence to pass next time.
    public ulong CollectSince(ulong sinceSequence, List<EditorLogEntry> outEntries)
    {
        ArgumentNullException.ThrowIfNull(outEntries);
        lock (m_lock)
        {
            ulong high = sinceSequence;
            for (int i = 0; i < m_entries.Count; i++)
            {
                EditorLogEntry entry = m_entries[(m_head + i) % m_entries.Count];
                if (entry.Sequence > sinceSequence)
                {
                    EditorLogEntry copy = new EditorLogEntry();
                    entry.CopyTo(copy);
                    outEntries.Add(copy);
                    high = entry.Sequence;
                }
            }

            return high;
        }
    }

    public void Clear()
    {
        lock (m_lock)
        {
            m_entries.Clear();
            m_head = 0;
        }
    }

    /// "Prefix: text" becomes ("Prefix", "text") when the prefix is one identifier like token,
    /// letters, digits and dots, which is how the engine names the subsystem that spoke. Anything
    /// else is a message with no category.
    private static void SplitCategory(ReadOnlySpan<char> line, out string category,
        out string message)
    {
        category = string.Empty;
        int colon = line.IndexOf(": ", StringComparison.Ordinal);
        if ((colon > 0) && (colon <= 40))
        {
            bool token = true;
            for (int i = 0; i < colon; i++)
            {
                char c = line[i];
                if (!char.IsLetterOrDigit(c) && (c != '.') && (c != '_'))
                {
                    token = false;
                    break;
                }
            }

            if (token)
            {
                category = line[..colon].ToString();
                message = line[(colon + 2)..].ToString();
                return;
            }
        }

        message = line.ToString();
    }
}
