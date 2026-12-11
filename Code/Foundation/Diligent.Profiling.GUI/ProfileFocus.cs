using System;
using System.Collections.Generic;

namespace Diligent.Profiling.GUI;

// What a profiler page looks at, held once and read by every view on it: the source, the frames
// chosen (one or a range, from the frame strip), the name chosen (a scope or a GPU pass, from the
// timeline or the table) and a span marked on the timeline. A view sets them through the focus and
// draws what it says; none keeps a copy, so the strip, the counters, the timeline, the table and
// the detail stay in step, as TimeAxis keeps a ruler and its views. Nothing here draws: the
// questions the views ask of the frames (a name's time in a frame, the longest and the median
// frame) are answered here, where tests ask them too.
//
// WHERE THE BEEF COUNTED REFERENCES: ProfileFocus was RefCounted, and a view took a reference of
// its own. Here it is an ordinary object the views join and leave, and whoever made it keeps it
// alive, as the toolkit's TimeAxis is.

/// A name chosen: a CPU scope's or a GPU pass's (the same id may name both).
public struct ChosenName : IEquatable<ChosenName>
{
    public uint Name;
    public bool Gpu;
    public bool Any;

    public ChosenName(uint name, bool gpu)
    {
        Name = name;
        Gpu = gpu;
        Any = true;
    }

    public static bool operator ==(ChosenName a, ChosenName o) => a.Equals(o);

    public static bool operator !=(ChosenName a, ChosenName o) => !a.Equals(o);

    public readonly bool Is(uint other, bool otherGpu) =>
        Any && (Name == other) && (Gpu == otherGpu);

    public readonly bool Equals(ChosenName other) =>
        (Name == other.Name) && (Gpu == other.Gpu) && (Any == other.Any);

    public override readonly bool Equals(object? obj) =>
        (obj is ChosenName other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Name, Gpu, Any);
}

/// A span marked on the timeline, in the source's ticks.
public struct MarkedSpan : IEquatable<MarkedSpan>
{
    public long BeginTick;
    public long EndTick;
    public bool Any;

    public static bool operator ==(MarkedSpan a, MarkedSpan o) => a.Equals(o);

    public static bool operator !=(MarkedSpan a, MarkedSpan o) => !a.Equals(o);

    public readonly bool Equals(MarkedSpan other) =>
        (BeginTick == other.BeginTick) && (EndTick == other.EndTick) && (Any == other.Any);

    public override readonly bool Equals(object? obj) =>
        (obj is MarkedSpan other) && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(BeginTick, EndTick, Any);
}

/// What a focus tells the views on it.
public interface IProfileFocusClient
{
    /// The source or its frames changed (new frames recorded, another capture shown).
    void OnProfileSourceChanged();

    /// The frames chosen changed.
    void OnProfileFramesChanged();

    /// The name chosen or the span marked changed.
    void OnProfileChoiceChanged();
}

public sealed class ProfileFocus
{
    // Not owned: it outlives the focus or is set to null first.
    private IProfileSource? m_source;
    private FrameRange m_frames = new FrameRange();
    private ChosenName m_chosen;
    private MarkedSpan m_span;

    // Not owned: each view leaves as it goes.
    private readonly List<IProfileFocusClient> m_clients = [];

    public IProfileSource? Source => m_source;

    public FrameRange Frames => m_frames;

    public ChosenName Name => m_chosen;

    public MarkedSpan Span => m_span;

    public int ClientCount => m_clients.Count;

    // === The source ===

    /// What the views read. The choices are let go: the frames and names they name belong to the
    /// old source.
    public void SetSource(IProfileSource? source)
    {
        m_source = source;
        m_frames = new FrameRange();
        m_chosen = default;
        m_span = default;
        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileSourceChanged();
        }

        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileFramesChanged();
        }

        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileChoiceChanged();
        }
    }

    /// The source has new frames (or dropped old ones): the views read it again.
    public void SourceGrew()
    {
        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileSourceChanged();
        }
    }

    // === The frames ===

    /// Chooses frames (empty: none). The marked span goes: it was a part of the frames before.
    public void SetFrames(FrameRange frames)
    {
        FrameRange chosen = frames.Empty ? new FrameRange() : frames;
        if ((chosen.Empty == m_frames.Empty) && (chosen.First == m_frames.First)
            && (chosen.Last == m_frames.Last))
        {
            return;
        }

        m_frames = chosen;
        bool hadSpan = m_span.Any;
        m_span = default;
        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileFramesChanged();
        }

        if (hadSpan)
        {
            Chosen();
        }
    }

    /// One frame chosen.
    public void SetFrame(ulong frame)
    {
        FrameRange range = new FrameRange
        {
            First = frame,
            Last = frame,
            Empty = false,
        };

        SetFrames(range);
    }

    // === The name and the span ===

    public void SetName(ChosenName name)
    {
        ChosenName chosen = name.Any ? name : default;
        if (chosen.Equals(m_chosen))
        {
            return;
        }

        m_chosen = chosen;
        Chosen();
    }

    public void ChooseName(uint name, bool gpu) => SetName(new ChosenName(name, gpu));

    public void ClearName() => SetName(default);

    /// Marks [begin, end] (in either order; an empty one clears it).
    public void SetSpan(long beginTick, long endTick)
    {
        MarkedSpan span = new MarkedSpan
        {
            BeginTick = System.Math.Min(beginTick, endTick),
            EndTick = System.Math.Max(beginTick, endTick),
        };

        span.Any = span.EndTick > span.BeginTick;
        if (!span.Any)
        {
            span = default;
        }

        if (span.Equals(m_span))
        {
            return;
        }

        m_span = span;
        Chosen();
    }

    public void ClearSpan() => SetSpan(0, 0);

    // === Views ===

    public void Join(IProfileFocusClient client) => m_clients.Add(client);

    public void Leave(IProfileFocusClient client)
    {
        for (int i = 0; i < m_clients.Count; i++)
        {
            if (ReferenceEquals(m_clients[i], client))
            {
                m_clients.RemoveAt(i);
                return;
            }
        }
    }

    private void Chosen()
    {
        foreach (IProfileFocusClient client in m_clients)
        {
            client.OnProfileChoiceChanged();
        }
    }
}

/// The questions the views ask of the frames.
public static class ProfileFrames
{
    /// The ticks `name` took in `frame`: its CPU scopes on every thread (a scope inside another of
    /// the same name counted once, by the outer) or its GPU passes.
    public static long NameTicksInFrame(FrameRecord frame, ChosenName name)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (!name.Any)
        {
            return 0;
        }

        long ticks = 0;
        if (name.Gpu)
        {
            foreach (GpuPassEvent pass in frame.Gpu)
            {
                if (pass.Name == name.Name)
                {
                    ticks += pass.EndTick - pass.BeginTick;
                }
            }

            return ticks;
        }

        foreach (ThreadFrame thread in frame.Threads)
        {
            // Scopes are in the order they ended, so an outer one of the name comes after the
            // inner ones it holds (a recursive scope): each is counted unless one of the name
            // ended later at a lesser depth around it.
            List<ScopeEvent> scopes = thread.Scopes;
            for (int i = 0; i < scopes.Count; i++)
            {
                ScopeEvent scopeEvent = scopes[i];
                if (scopeEvent.Name != name.Name)
                {
                    continue;
                }

                bool inside = false;
                for (int j = i + 1; (j < scopes.Count) && !inside; j++)
                {
                    inside = (scopes[j].Name == name.Name) && (scopes[j].Depth < scopeEvent.Depth)
                        && (scopes[j].BeginTick <= scopeEvent.BeginTick)
                        && (scopeEvent.EndTick <= scopes[j].EndTick);
                }

                if (!inside)
                {
                    ticks += scopeEvent.EndTick - scopeEvent.BeginTick;
                }
            }
        }

        return ticks;
    }

    /// The frame in `range` that took longest (its CPU time), or none.
    public static FrameRange LongestFrame(IProfileSource? source, FrameRange range)
    {
        FrameRange longest = new FrameRange();
        if (source == null)
        {
            return longest;
        }

        long most = 0;
        for (ulong n = range.First; !range.Empty && (n <= range.Last); n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            long ticks = frame.EndTick - frame.BeginTick;
            if (longest.Empty || (ticks > most))
            {
                most = ticks;
                longest.First = n;
                longest.Last = n;
                longest.Empty = false;
            }
        }

        return longest;
    }

    /// The frame in `range` whose CPU time is the median (of an even count, the shorter of the
    /// middle two), or none.
    public static FrameRange MedianFrame(IProfileSource? source, FrameRange range)
    {
        FrameRange median = new FrameRange();
        if (source == null)
        {
            return median;
        }

        List<(ulong Frame, long Ticks)> frames = [];
        for (ulong n = range.First; !range.Empty && (n <= range.Last); n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame != null)
            {
                frames.Add((n, frame.EndTick - frame.BeginTick));
            }
        }

        if (frames.Count == 0)
        {
            return median;
        }

        frames.Sort((a, b) => (a.Ticks != b.Ticks)
            ? a.Ticks.CompareTo(b.Ticks)
            : a.Frame.CompareTo(b.Frame));
        median.First = frames[(frames.Count - 1) / 2].Frame;
        median.Last = median.First;
        median.Empty = false;
        return median;
    }

    /// Every frame the source holds, or none.
    public static FrameRange AllFrames(IProfileSource? source)
    {
        FrameRange all = new FrameRange();
        if ((source == null) || !source.HasFrames)
        {
            return all;
        }

        all.First = source.OldestFrame;
        all.Last = source.NewestFrame;
        all.Empty = false;
        return all;
    }
}
