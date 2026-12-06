using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Profiling;

/// The one encoding of profiler frames: a capture file (.aeprofile) is a stream saved, and later a
/// socket carries the same bytes. A stream is a header (the recording process: application,
/// platform, build, tick frequency), then chunks, each a tag, a byte length and its payload, so a
/// reader skips a chunk it does not know. The tables a frame's ids point into travel beside it as
/// deltas: names, threads and counters are sent when new, each once. Little-endian, as every
/// target is. The layout is fixed byte for byte, so another writer's captures read the same.
public static class ProfileStream
{
    public const uint Magic = 0x46504541; // "AEPF"
    public const uint Version = 1;
}

public enum StreamChunk : byte
{
    /// First id, then names in id order.
    Names = 1,

    /// First index, then (index, name).
    Threads = 2,

    /// First id, then (name, unit).
    Counters = 3,

    /// One frame record.
    Frame = 4,
}

/// Who recorded a stream.
public sealed class StreamHeader
{
    public ulong TickFrequency;
    public string Application = string.Empty;
    public string Platform = string.Empty;
    public string Build = string.Empty;
}

/// Writes a stream: the header once, then frames, each preceded by whatever table entries it needs
/// that were not sent yet.
public sealed class ProfileStreamWriter
{
    private readonly BinaryWriter m_out;

    /// Each chunk's payload is built here first, for its length.
    private readonly MemoryStream m_payload = new MemoryStream();

    private uint m_namesSent;
    private uint m_threadsSent;
    private uint m_countersSent;

    /// The stream is borrowed and must outlive the writer.
    public ProfileStreamWriter(IStream output) => m_out = new BinaryWriter(output);

    public bool IsOk => m_out.IsOk;

    public bool WriteHeader(StreamHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);

        m_out.Write(ProfileStream.Magic);
        m_out.Write(ProfileStream.Version);
        m_out.Write(header.TickFrequency);
        m_out.WriteString(header.Application);
        m_out.WriteString(header.Platform);
        m_out.WriteString(header.Build);
        return m_out.IsOk;
    }

    /// One frame of `source`, the tables it leans on first.
    public bool WriteFrame(IProfileSource source, FrameRecord frame)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(frame);

        SendTables(source);
        m_payload.Clear();
        BinaryWriter w = new BinaryWriter(m_payload);
        w.Write(frame.FrameNumber);
        w.Write(frame.BeginTick);
        w.Write(frame.EndTick);
        w.Write((uint)frame.Threads.Count);
        foreach (ThreadFrame thread in frame.Threads)
        {
            w.Write(thread.Thread);
            w.Write(thread.Dropped);
            w.Write((uint)thread.Scopes.Count);
            foreach (ScopeEvent scopeEvent in thread.Scopes)
            {
                w.Write(scopeEvent.Name);
                w.Write(scopeEvent.Depth);
                w.Write(scopeEvent.BeginTick);
                w.Write(scopeEvent.EndTick);
            }
        }

        w.Write((byte)(frame.GpuValid ? 1 : 0));
        w.Write((uint)frame.Gpu.Count);
        foreach (GpuPassEvent pass in frame.Gpu)
        {
            w.Write(pass.Name);
            w.Write(pass.Depth);
            w.Write(pass.Queue);
            w.Write(pass.BeginTick);
            w.Write(pass.EndTick);
            w.Write((byte)(pass.HasCounts ? 1 : 0));
            if (pass.HasCounts)
            {
                w.Write(pass.Counts);
            }
        }

        w.Write((uint)frame.Counters.Count);
        foreach (CounterValue value in frame.Counters)
        {
            w.Write(value.Counter);
            w.Write(value.Value);
        }

        return WriteChunk(StreamChunk.Frame);
    }

    private void SendTables(IProfileSource source)
    {
        uint nameCount = source.NameCount;
        if (nameCount > m_namesSent)
        {
            m_payload.Clear();
            BinaryWriter w = new BinaryWriter(m_payload);
            w.Write(m_namesSent);
            w.Write(nameCount - m_namesSent);
            for (uint id = m_namesSent; id < nameCount; id++)
            {
                w.WriteString(source.NameOf(id));
            }

            WriteChunk(StreamChunk.Names);
            m_namesSent = nameCount;
        }

        ReadOnlySpan<ThreadInfo> threads = source.Threads;
        if ((uint)threads.Length > m_threadsSent)
        {
            m_payload.Clear();
            BinaryWriter w = new BinaryWriter(m_payload);
            w.Write(m_threadsSent);
            w.Write((uint)threads.Length - m_threadsSent);
            for (int i = (int)m_threadsSent; i < threads.Length; i++)
            {
                w.Write(threads[i].Index);
                w.WriteString(threads[i].Name);
            }

            WriteChunk(StreamChunk.Threads);
            m_threadsSent = (uint)threads.Length;
        }

        ReadOnlySpan<CounterInfo> counters = source.Counters;
        if ((uint)counters.Length > m_countersSent)
        {
            m_payload.Clear();
            BinaryWriter w = new BinaryWriter(m_payload);
            w.Write(m_countersSent);
            w.Write((uint)counters.Length - m_countersSent);
            for (int i = (int)m_countersSent; i < counters.Length; i++)
            {
                w.WriteString(counters[i].Name);
                w.Write((byte)counters[i].Unit);
            }

            WriteChunk(StreamChunk.Counters);
            m_countersSent = (uint)counters.Length;
        }
    }

    /// The payload built in m_payload, behind its tag and length.
    private bool WriteChunk(StreamChunk tag)
    {
        ReadOnlySpan<byte> bytes = m_payload.Bytes;
        m_out.Write((byte)tag);
        m_out.Write((uint)bytes.Length);
        m_out.WriteBytes(bytes);
        return m_out.IsOk;
    }
}

/// A stream read back: its frames and tables, owned, read as a source.
public sealed class ProfileCapture : IProfileSource
{
    private readonly List<string> m_names = [];
    private readonly List<ThreadInfo> m_threads = [];
    private readonly List<CounterInfo> m_counters = [];
    private readonly List<FrameRecord> m_frames = [];

    public StreamHeader Header { get; } = new StreamHeader();

    public int FrameCount => m_frames.Count;

    public ulong TickFrequency => Header.TickFrequency;

    public bool HasFrames => m_frames.Count > 0;

    public ulong OldestFrame => (m_frames.Count == 0) ? 0 : m_frames[0].FrameNumber;

    public ulong NewestFrame => (m_frames.Count == 0) ? 0 : m_frames[^1].FrameNumber;

    public uint NameCount => (uint)m_names.Count;

    public ReadOnlySpan<ThreadInfo> Threads =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_threads);

    public ReadOnlySpan<CounterInfo> Counters =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_counters);

    /// Reads a whole stream; false (and a partial capture) on a malformed or foreign one.
    public bool Read(IStream input)
    {
        ArgumentNullException.ThrowIfNull(input);

        BinaryReader r = new BinaryReader(input);
        r.Read(out uint magic);
        r.Read(out uint version);
        if (!r.IsOk || (magic != ProfileStream.Magic) || (version != ProfileStream.Version))
        {
            return false;
        }

        r.Read(out ulong tickFrequency);
        Header.TickFrequency = tickFrequency;
        r.ReadString(out string application);
        r.ReadString(out string platform);
        r.ReadString(out string build);
        Header.Application = application;
        Header.Platform = platform;
        Header.Build = build;
        if (!r.IsOk)
        {
            return false;
        }

        MemoryStream payload = new MemoryStream();
        List<byte> bytes = [];
        while (true)
        {
            byte[] one = new byte[1];
            if (input.Read(one) != 1)
            {
                return true; // the end
            }

            byte tag = one[0];
            r.Read(out uint length);
            if (!r.IsOk)
            {
                return false;
            }

            // A length longer than what is left cannot be real; refused before it sizes a buffer.
            if (length > input.Size() - input.Tell())
            {
                return false;
            }

            byte[] body = new byte[length];
            if (!r.ReadBytes(body))
            {
                return false;
            }

            payload.Clear();
            payload.Write(body);
            payload.Seek(0, SeekOrigin.Begin);
            if (!ReadChunk((StreamChunk)tag, payload))
            {
                return false;
            }
        }
    }

    public FrameRecord? Frame(ulong frameNumber)
    {
        // Frames are in number order: a binary search.
        int lo = 0;
        int hi = m_frames.Count;
        while (lo < hi)
        {
            int mid = lo + ((hi - lo) / 2);
            if (m_frames[mid].FrameNumber < frameNumber)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return ((lo < m_frames.Count) && (m_frames[lo].FrameNumber == frameNumber))
            ? m_frames[lo]
            : null;
    }

    public string NameOf(uint id) => (id < (uint)m_names.Count) ? m_names[(int)id] : string.Empty;

    private bool ReadChunk(StreamChunk tag, IStream payload)
    {
        BinaryReader r = new BinaryReader(payload);
        switch (tag)
        {
            case StreamChunk.Names:
            {
                r.Read(out uint first);
                r.Read(out uint count);
                if (!r.IsOk || (first != (uint)m_names.Count))
                {
                    return false;
                }

                for (uint i = 0; (i < count) && r.IsOk; i++)
                {
                    r.ReadString(out string name);
                    m_names.Add(name);
                }

                return r.IsOk;
            }

            case StreamChunk.Threads:
            {
                r.Read(out uint first);
                r.Read(out uint count);
                if (!r.IsOk || (first != (uint)m_threads.Count))
                {
                    return false;
                }

                for (uint i = 0; (i < count) && r.IsOk; i++)
                {
                    ThreadInfo info = new ThreadInfo();
                    r.Read(out uint index);
                    r.ReadString(out string name);
                    info.Index = index;
                    info.Name = name;
                    m_threads.Add(info);
                }

                return r.IsOk;
            }

            case StreamChunk.Counters:
            {
                r.Read(out uint first);
                r.Read(out uint count);
                if (!r.IsOk || (first != (uint)m_counters.Count))
                {
                    return false;
                }

                for (uint i = 0; (i < count) && r.IsOk; i++)
                {
                    CounterInfo info = new CounterInfo();
                    r.ReadString(out string name);
                    r.Read(out byte unit);
                    info.Name = name;
                    info.Unit = (CounterUnit)unit;
                    m_counters.Add(info);
                }

                return r.IsOk;
            }

            case StreamChunk.Frame:
                return ReadFrame(r);

            default:
                return true; // a chunk this reader does not know: skipped
        }
    }

    private bool ReadFrame(BinaryReader r)
    {
        FrameRecord frame = new FrameRecord();
        r.Read(out ulong frameNumber);
        r.Read(out long beginTick);
        r.Read(out long endTick);
        frame.FrameNumber = frameNumber;
        frame.BeginTick = beginTick;
        frame.EndTick = endTick;
        r.Read(out uint threadCount);
        for (uint t = 0; (t < threadCount) && r.IsOk; t++)
        {
            ThreadFrame thread = new ThreadFrame();
            frame.Threads.Add(thread);
            r.Read(out uint index);
            r.Read(out uint dropped);
            thread.Thread = index;
            thread.Dropped = dropped;
            r.Read(out uint scopeCount);
            for (uint i = 0; (i < scopeCount) && r.IsOk; i++)
            {
                ScopeEvent scopeEvent = default;
                r.Read(out scopeEvent.Name);
                r.Read(out scopeEvent.Depth);
                r.Read(out scopeEvent.BeginTick);
                r.Read(out scopeEvent.EndTick);
                thread.Scopes.Add(scopeEvent);
            }
        }

        r.Read(out byte gpuValid);
        r.Read(out uint gpuCount);
        frame.GpuValid = gpuValid != 0;
        for (uint i = 0; (i < gpuCount) && r.IsOk; i++)
        {
            GpuPassEvent pass = default;
            r.Read(out pass.Name);
            r.Read(out pass.Depth);
            r.Read(out pass.Queue);
            r.Read(out pass.BeginTick);
            r.Read(out pass.EndTick);
            r.Read(out byte hasCounts);
            pass.HasCounts = hasCounts != 0;
            if (pass.HasCounts)
            {
                r.Read(out pass.Counts);
            }

            frame.Gpu.Add(pass);
        }

        r.Read(out uint counterCount);
        for (uint i = 0; (i < counterCount) && r.IsOk; i++)
        {
            CounterValue value = default;
            r.Read(out value.Counter);
            r.Read(out value.Value);
            frame.Counters.Add(value);
        }

        // Frames come in number order.
        if (!r.IsOk
            || ((m_frames.Count > 0) && (frame.FrameNumber <= m_frames[^1].FrameNumber)))
        {
            return false;
        }

        m_frames.Add(frame);
        return true;
    }
}
