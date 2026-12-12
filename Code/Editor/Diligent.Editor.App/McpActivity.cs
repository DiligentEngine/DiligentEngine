using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Json;
using Diligent.Mcp;

namespace Diligent.Editor.App;

/// What agents did through the editor's MCP host in this run, for the MCP panel and the status bar.
/// Each tools/call is one entry, added when the host reports it and updated as it finishes, with its
/// arguments, its answer, how long it took and whether its tool changes authored data; between them
/// sit the host's own events (it started, it stopped, a client connected). It is kept in memory only,
/// outlives the host's restarts, and is capped (the oldest trimmed).
public sealed class McpActivity
{
    public const int MaxEntries = 500;

    private readonly List<Entry> m_entries = [];

    private readonly List<InFlight> m_inFlight = [];

    // FROM ONE, as the Beef's did: the panel keeps the id of the entry its detail shows and
    // takes 0 for "none shown yet", so an entry numbered 0 would never have its detail written
    // (Editor.App.Tests found it).
    private ulong m_nextId = 1;

    public enum Kind : byte
    {
        /// A tools/call.
        Call,

        /// The host's own: started, stopped, a client connected.
        Event,
    }

    public enum Outcome : byte
    {
        Running,
        Done,
        Failed,

        /// Its caller went away, or the host stopped, before it answered.
        Abandoned,

        /// No tool ran: an unknown tool, or arguments its schema refuses.
        Refused,
    }

    public int Count => m_entries.Count;

    /// The newest call still running, or null.
    public Entry? RunningCall =>
        (m_inFlight.Count == 0) ? null : FindEntry(m_inFlight[^1].Id);

    /// The newest call, or null.
    public Entry? LastCall
    {
        get
        {
            for (int i = m_entries.Count - 1; i >= 0; i--)
            {
                if (m_entries[i].IsCall)
                {
                    return m_entries[i];
                }
            }

            return null;
        }
    }

    /// Changes with every record, so a view knows when to refresh.
    public ulong Revision { get; private set; }

    /// The entries oldest first. BORROWED.
    public Entry this[int index] => m_entries[index];

    /// Summary cut at 160.
    public static string Summary(Entry entry) => Summary(entry, 160);

    /// One line saying what a call was about, for its row: a failure's or a refusal's first line,
    /// else its arguments as `name: value` pairs (strings bare, the rest as JSON), cut at
    /// `maxLength`.
    ///
    /// The cut counts CHARACTERS and never splits a surrogate pair, where the Beef counted bytes
    /// and never split a UTF-8 sequence: the same intent over the string each language has.
    public static string Summary(Entry entry, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(entry);
        StringBuilder text = new StringBuilder();
        if (!entry.IsCall)
        {
            _ = text.Append(entry.Tool);
        }
        else if ((entry.Outcome == Outcome.Failed) || (entry.Outcome == Outcome.Refused))
        {
            int end = entry.Result.IndexOf('\n', StringComparison.Ordinal);
            _ = text.Append((end < 0) ? entry.Result : entry.Result[..end]);
        }
        else
        {
            JsonValue? parsed = JsonValue.Parse(entry.Arguments);
            if ((parsed != null) && parsed.IsObject)
            {
                for (int i = 0; i < parsed.Count; i++)
                {
                    string key = new string(parsed.KeyAt(i));
                    JsonValue? value = parsed.Get(key);
                    if (text.Length > 0)
                    {
                        _ = text.Append(", ");
                    }

                    _ = text.Append(key).Append(": ");
                    _ = ((value != null) && value.IsString)
                        ? text.Append(value.AsString())
                        : text.Append(value?.ToJson() ?? "null");
                    if (text.Length > maxLength)
                    {
                        break;
                    }
                }
            }
        }

        string line = text.ToString();
        if (line.Length > maxLength)
        {
            int cut = maxLength;
            while ((cut > 0) && char.IsLowSurrogate(line[cut]))
            {
                // Never inside a character.
                cut--;
            }

            line = line[..cut] + "...";
        }

        return line;
    }

    /// Records one report of the host's server. `at` is the local time it arrived. Started and an
    /// at-once Finished add an entry; a later Finished or Abandoned updates its own.
    public void Record(ToolCallReport report, long at)
    {
        Entry? entry = (report.Phase == ToolCallPhase.Started)
            ? null
            : FindRunning(report.Serial);
        if (entry == null)
        {
            if (report.Phase == ToolCallPhase.Abandoned)
            {
                // Never heard Started: nothing to close.
                return;
            }

            Entry added = new Entry
            {
                Kind = Kind.Call,
                Tool = report.Tool ?? string.Empty,
                Arguments = (report.Arguments != null) ? report.Arguments.ToJson() : "{}",
                Changes = (report.Phase != ToolCallPhase.Refused)
                    && report.Annotations.ChangesAuthoredData,
                At = at - (long)report.Elapsed.TotalSeconds,
            };
            entry = Add(added);
            m_inFlight.Add(new InFlight(entry.Id, report.Serial));
        }

        entry.Elapsed = report.Elapsed;
        switch (report.Phase)
        {
            case ToolCallPhase.Started:
                entry.Outcome = Outcome.Running;

                // Stays running.
                return;

            case ToolCallPhase.Finished:
                entry.Outcome = report.IsError ? Outcome.Failed : Outcome.Done;
                entry.Result = report.Result ?? string.Empty;
                break;

            case ToolCallPhase.Abandoned:
                entry.Outcome = Outcome.Abandoned;
                break;

            default:
                entry.Outcome = Outcome.Refused;
                entry.Result = report.Result ?? string.Empty;
                break;
        }

        ForgetRunning(entry.Id);
        Revision++;
    }

    /// Records one of the host's own events ("Listening on 127.0.0.1:7405", "Stopped").
    public void RecordEvent(string text, long at) =>
        _ = Add(new Entry { Kind = Kind.Event, Tool = text, At = at });

    /// The host stopped: its calls still running end unanswered, and the stop is recorded. The
    /// server's serials start again with the next host, so none is kept.
    public void HostStopped(long at)
    {
        foreach (InFlight call in m_inFlight)
        {
            Entry? entry = FindEntry(call.Id);
            if (entry != null)
            {
                entry.Outcome = Outcome.Abandoned;
            }
        }

        m_inFlight.Clear();
        RecordEvent("Stopped", at);
    }

    public void Clear()
    {
        m_entries.Clear();
        m_inFlight.Clear();
        Revision++;
    }

    public Entry? FindById(ulong id) => FindEntry(id);

    private Entry Add(Entry entry)
    {
        entry.Id = m_nextId++;
        m_entries.Add(entry);
        while (m_entries.Count > MaxEntries)
        {
            ForgetRunning(m_entries[0].Id);
            m_entries.RemoveAt(0);
        }

        Revision++;
        return entry;
    }

    private Entry? FindEntry(ulong id)
    {
        foreach (Entry entry in m_entries)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        return null;
    }

    private Entry? FindRunning(ulong serial)
    {
        foreach (InFlight call in m_inFlight)
        {
            if (call.Serial == serial)
            {
                return FindEntry(call.Id);
            }
        }

        return null;
    }

    private void ForgetRunning(ulong id)
    {
        for (int i = 0; i < m_inFlight.Count; i++)
        {
            if (m_inFlight[i].Id == id)
            {
                m_inFlight.RemoveAt(i);
                return;
            }
        }
    }

    public sealed class Entry
    {
        /// This record's number, unique for the editor's run.
        public ulong Id;

        public Kind Kind = Kind.Call;

        public Outcome Outcome = Outcome.Done;

        /// A call's tool; an event's text.
        public string Tool = string.Empty;

        /// Compact JSON.
        public string Arguments = string.Empty;

        /// The answer's text: its JSON, or the error message.
        public string Result = string.Empty;

        /// Its tool creates, overwrites or deletes authored data.
        public bool Changes;

        /// When it started, in local seconds since 1970 (CivilTimeOf reads it).
        public long At;

        /// How long it took (so far, while running).
        public TimeSpan Elapsed;

        public bool IsCall => Kind == Kind.Call;
    }

    private readonly struct InFlight
    {
        public InFlight(ulong id, ulong serial)
        {
            Id = id;
            Serial = serial;
        }

        /// The entry's.
        public ulong Id { get; }

        /// The server's.
        public ulong Serial { get; }
    }
}
