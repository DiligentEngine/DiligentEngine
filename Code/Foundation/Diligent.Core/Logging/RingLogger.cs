namespace Diligent.Core.Logging;

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Math = Diligent.Core.Math;

/// Retains the most recent messages, for tools and in-app consoles.
///
/// A List with an explicit head index rather than a ring buffer type, so a full buffer overwrites
/// in place rather than shifting every record on each write.
public sealed class RingLogger : BaseLogger
{
    private readonly List<LogRecord> m_records = [];
    private readonly int m_capacity;
    private int m_head;

    public RingLogger(
        int capacity,
        LogLevel minimumLogLevel,
        string name,
        ILogFormatter? formatter = null)
        : base(minimumLogLevel, name, formatter)
    {
        m_capacity = capacity > 0 ? capacity : 1;
        m_head = 0;
    }

    public int Count => m_records.Count;

    /// The level of a retained record. Index zero is the oldest.
    public LogLevel GetLevel(int index) => m_records[(m_head + index) % m_records.Count].Level;

    /// A retained message. Index zero is the oldest. Valid until the next write.
    ///
    /// The Beef copied the text out into a string the caller owned, because a record is a value
    /// type and a view into one would have pointed into whichever copy the caller held. This
    /// takes the span from the list's own storage, which is alive and is not a copy, so there is
    /// nothing to copy out.
    public ReadOnlySpan<char> GetMessage(int index)
    {
        ref LogRecord record =
            ref CollectionsMarshal.AsSpan(m_records)[(m_head + index) % m_records.Count];
        return ((ReadOnlySpan<char>)record.Message)[..record.Length];
    }

    public void Clear()
    {
        m_records.Clear();
        m_head = 0;
    }

    protected override void WriteFormatted(LogLevel logLevel, StringBuilder line)
    {
        // Deliberately uninitialised, as the Beef's `LogRecord record = ?` was: zeroing the whole
        // record would clear 512 bytes per line only to overwrite the front of it. The stored
        // length bounds every read, so nothing looks past what was written. `Unsafe.SkipInit` is
        // what C# has for saying so, and it is sound here because every field is unmanaged.
        Unsafe.SkipInit(out LogRecord record);
        record.Level = logLevel;
        record.Length = Math.Min(line.Length, LogRecord.MessageCapacity);
        line.CopyTo(0, record.Message, record.Length);

        if (m_records.Count < m_capacity)
        {
            m_records.Add(record);
            return;
        }

        // Full: overwrite the oldest and advance the head.
        m_records[m_head] = record;
        m_head = (m_head + 1) % m_capacity;
    }
}
