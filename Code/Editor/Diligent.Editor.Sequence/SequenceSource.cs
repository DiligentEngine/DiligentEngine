using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.GUI;
using Diligent.Sequencing;
using SequenceData = Diligent.Sequencing.Sequence;

namespace Diligent.Editor.Sequence;

/// A sequence document as the toolkit's dopesheet and curve view see it, whatever its track kinds:
/// each kind says what it holds as key channels or sections (SequenceTrack's editing calls), so a
/// kind a domain or a plugin adds edits here with no change. The rows fold by path: a binding's
/// name, then the track (its name, or its property for a property track, or its kind's name), then
/// the channel when the track has more than one ("Hero.Transform.Position.x", "Hero.Clip",
/// "Sequence.Event"); tracks bound to no one sit under "Sequence". A track with no key channels is
/// one row of sections. The curve view shows the curves of the tracks the panel shows (a property's
/// parts, a fade's amount). Every edit goes through the document: a drag is a gesture that previews
/// from where it began and becomes one undo step when it ends; a deletion or an insertion is one
/// step. Its markers are the ruler's (Markers): a hold says so on its label, and a drag moves one as
/// a gesture.
public sealed class SequenceSource : ICurveSource, ITimelineSource
{
    /// The group of tracks bound to no one.
    private const string Unbound = "Sequence";

    /// BORROWED: its owner's, which outlives it.
    private readonly SequenceDocument m_document;

    /// The dopesheet's rows that hold keys or sections.
    private readonly List<Channel> m_channels = [];

    /// The curve view's: the shown tracks' curve channels.
    private readonly List<Channel> m_curves = [];

    private readonly List<int> m_shown = [];

    private readonly List<ITimelineSourceClient> m_timelineClients = [];

    private readonly SequenceMarkerSource m_markers;

    public SequenceSource(SequenceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        m_document = document;
        m_markers = new SequenceMarkerSource(document);
        Rebuild();
    }

    /// The sequence's markers, as the ruler sees them (a source of its own: a curve source and a
    /// marker source are each a class).
    public ITimeMarkerSource Markers => m_markers;

    public ReadOnlySpan<Channel> Channels => CollectionsMarshal.AsSpan(m_channels);

    public ReadOnlySpan<int> ShownTracks => CollectionsMarshal.AsSpan(m_shown);

    public int ChannelCount => m_channels.Count;

    public override int CurveCount => m_curves.Count;

    /// The row a track's name gives it ("Transform.Position", "Clip", "Event").
    public static string TrackLabel(SequenceTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);

        if (track.Name.Length != 0)
        {
            return track.Name;
        }

        if (track is PropertySequenceTrack property)
        {
            if (property.Property.Target.Length != 0)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{property.Property.Target}.{property.Property.PropertyPath}");
            }
        }

        // The kind's name, as it shows it.
        DisplayNameAttribute? shown = (DisplayNameAttribute?)Attribute.GetCustomAttribute(
            track.GetType(), typeof(DisplayNameAttribute));
        return (shown != null) ? shown.Name : track.GetType().Name;
    }

    /// The tracks whose curves the curve view shows; empty: none.
    public void ShowTracks(ReadOnlySpan<int> tracks)
    {
        m_shown.Clear();
        m_shown.AddRange(tracks);
        Refresh();
    }

    /// The document changed (its owner calls this from the document's OnChanged): the channels read
    /// again, the views told.
    public void Refresh()
    {
        Rebuild();
        for (int i = 0; i < m_timelineClients.Count; ++i)
        {
            m_timelineClients[i].OnTimelineChanged();
        }

        NotifyCurvesChanged();
        m_markers.Changed();
    }

    // === ITimelineSource ===

    public string GetChannelPath(int channel)
    {
        SequenceTrack? track = TrackAt(channel);
        if (track == null)
        {
            return string.Empty;
        }

        SequenceData sequence = m_document.Sequence;
        Channel at = m_channels[channel];
        bool bound = (track.Binding >= 0) && (track.Binding < sequence.Bindings.Count);

        StringBuilder path = new StringBuilder();
        _ = path.Append(bound ? sequence.Bindings[track.Binding].Name : Unbound);
        _ = path.Append('.');
        _ = path.Append(TrackLabel(track));
        if ((at.Keys >= 0) && (track.KeyChannelCount > 1))
        {
            _ = path.Append('.');
            _ = path.Append(track.GetKeyChannelName(at.Keys));
        }

        return path.ToString();
    }

    public void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        SequenceTrack? track = TrackAt(channel);
        if ((track != null) && (m_channels[channel].Keys >= 0))
        {
            track.GetKeyTimes(m_channels[channel].Keys, outTimes);
        }
    }

    public void BeginKeysMove() => m_document.BeginGesture();

    public void PreviewKeysMove(ReadOnlySpan<TimelineKeyRef> keys, float delta,
        List<TimelineKeyRef> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);

        moved.Clear();
        if (!m_document.InGesture)
        {
            return;
        }

        // Each preview moves the keys from where they began.
        m_document.RestoreGestureStart();

        List<int> done = [];
        List<int> indices = [];
        List<int> landed = [];
        foreach (TimelineKeyRef first in keys)
        {
            if (done.Contains(first.Channel))
            {
                continue;
            }

            done.Add(first.Channel);

            SequenceTrack? track = TrackAt(first.Channel);
            if ((track == null) || (m_channels[first.Channel].Keys < 0))
            {
                continue;
            }

            indices.Clear();
            foreach (TimelineKeyRef key in keys)
            {
                if (key.Channel == first.Channel)
                {
                    indices.Add(key.Index);
                }
            }

            track.MoveKeys(m_channels[first.Channel].Keys,
                CollectionsMarshal.AsSpan(indices), delta, landed);
            foreach (int index in landed)
            {
                moved.Add(new TimelineKeyRef(first.Channel, index));
            }
        }

        m_document.PreviewGesture();
    }

    public void CommitKeysMove() => m_document.CommitGesture("sequence-move-keys");

    public void CancelKeysMove() => m_document.CancelGesture();

    public bool DeleteKeys(ReadOnlySpan<TimelineKeyRef> keys)
    {
        if (keys.IsEmpty)
        {
            return false;
        }

        // The rows as the selection saw them.
        List<Channel> channels = [.. m_channels];
        List<TimelineKeyRef> asked = [.. keys];
        List<int> done = [];
        List<int> indices = [];
        m_document.Edit("sequence-delete-keys", sequence =>
        {
            foreach (TimelineKeyRef first in asked)
            {
                if (done.Contains(first.Channel) || (first.Channel < 0)
                    || (first.Channel >= channels.Count))
                {
                    continue;
                }

                done.Add(first.Channel);

                Channel at = channels[first.Channel];
                if ((at.Keys < 0) || (at.Track >= sequence.Tracks.Count))
                {
                    continue;
                }

                indices.Clear();
                foreach (TimelineKeyRef key in asked)
                {
                    if (key.Channel == first.Channel)
                    {
                        indices.Add(key.Index);
                    }
                }

                sequence.Tracks[at.Track].DeleteKeys(at.Keys,
                    CollectionsMarshal.AsSpan(indices));
            }
        });

        return true;
    }

    public bool InsertKey(int channel, float time, out TimelineKeyRef made)
    {
        made = default;
        if ((TrackAt(channel) == null) || (m_channels[channel].Keys < 0))
        {
            return false;
        }

        Channel at = m_channels[channel];
        int index = -1;
        m_document.Edit("sequence-insert-key", sequence =>
        {
            if (at.Track < sequence.Tracks.Count)
            {
                index = sequence.Tracks[at.Track].InsertKey(at.Keys, time);
            }
        });

        if (index < 0)
        {
            return false;
        }

        made = new TimelineKeyRef(channel, index);
        return true;
    }

    public bool IsSectionChannel(int channel) =>
        (channel >= 0) && (channel < m_channels.Count) && (m_channels[channel].Keys < 0);

    public void GetSections(int channel, List<TimelineSection> outSections)
    {
        ArgumentNullException.ThrowIfNull(outSections);

        outSections.Clear();
        if (!IsSectionChannel(channel))
        {
            return;
        }

        SequenceTrack? track = TrackAt(channel);
        if (track == null)
        {
            return;
        }

        for (int i = 0; i < track.SectionCount; i++)
        {
            track.GetSection(i, out float start, out float length, out string label);
            outSections.Add(new TimelineSection(start, length, label));
        }
    }

    public void BeginSectionEdit() => m_document.BeginGesture();

    public void PreviewSectionEdit(TimelineSectionRef section, float start, float length)
    {
        if (!IsSectionChannel(section.Channel) || !m_document.InGesture)
        {
            return;
        }

        // Each preview sets the span from where it began.
        m_document.RestoreGestureStart();
        TrackAt(section.Channel)?.SetSection(section.Index, start, length);
        m_document.PreviewGesture();
    }

    public void CommitSectionEdit() => m_document.CommitGesture("sequence-edit-section");

    public void CancelSectionEdit() => m_document.CancelGesture();

    public bool DeleteSection(TimelineSectionRef section)
    {
        if (!IsSectionChannel(section.Channel))
        {
            return false;
        }

        int track = m_channels[section.Channel].Track;
        m_document.Edit("sequence-delete-section", sequence =>
        {
            if (track < sequence.Tracks.Count)
            {
                sequence.Tracks[track].RemoveSection(section.Index);
            }
        });

        return true;
    }

    /// A section through its kind's AddSection, one step; false when the kind takes none.
    public bool InsertSection(int channel, float time, out TimelineSectionRef made)
    {
        made = default;
        if (!IsSectionChannel(channel))
        {
            return false;
        }

        int track = m_channels[channel].Track;
        int index = -1;
        m_document.Edit("sequence-insert-section", sequence =>
        {
            if (track < sequence.Tracks.Count)
            {
                index = sequence.Tracks[track].AddSection(time);
            }
        });

        if (index < 0)
        {
            return false;
        }

        made = new TimelineSectionRef(channel, index);
        return true;
    }

    public void AddTimelineClient(ITimelineSourceClient client) => m_timelineClients.Add(client);

    public void RemoveTimelineClient(ITimelineSourceClient client)
    {
        for (int i = 0; i < m_timelineClients.Count; ++i)
        {
            if (ReferenceEquals(m_timelineClients[i], client))
            {
                m_timelineClients.RemoveAt(i);
                return;
            }
        }
    }

    // === ICurveSource ===

    public override void GetCurveInfo(int curve, CurveInfo outInfo)
    {
        ArgumentNullException.ThrowIfNull(outInfo);

        SequenceTrack? track = CurveTrack(curve);
        if (track == null)
        {
            return;
        }

        int channel = m_curves[curve].Keys;
        outInfo.Name = string.Create(CultureInfo.InvariantCulture,
            $"{TrackLabel(track)}.{track.GetKeyChannelName(channel)}");

        // x and r red, y and g green, z and b blue, a grey; a lone curve amber.
        Color[] colors =
        [
            new Color(0.92f, 0.38f, 0.38f, 1.0f),
            new Color(0.42f, 0.82f, 0.45f, 1.0f),
            new Color(0.42f, 0.62f, 1.0f, 1.0f),
            new Color(0.8f, 0.8f, 0.8f, 1.0f),
        ];

        outInfo.StrokeColor = (track.KeyChannelCount == 1)
            ? new Color(0.95f, 0.75f, 0.3f, 1.0f)
            : colors[System.Math.Min(channel, 3)];
    }

    public override ReadOnlySpan<CurveKey> GetKeys(int curve)
    {
        SequenceTrack? track = CurveTrack(curve);
        Curve? keys = track?.KeyCurve(m_curves[curve].Keys);
        return (keys != null) ? CollectionsMarshal.AsSpan(keys.Keys) : default;
    }

    public override void BeginKeysEdit() => m_document.BeginGesture();

    public override void PreviewKeys(int curve, ReadOnlySpan<CurveKey> keys)
    {
        if (!m_document.InGesture)
        {
            return;
        }

        SequenceTrack? track = CurveTrack(curve);
        Curve? target = track?.KeyCurve(m_curves[curve].Keys);
        if (target == null)
        {
            return;
        }

        target.Keys.Clear();
        target.Keys.AddRange(keys);
        m_document.PreviewGesture();
    }

    public override void CommitKeysEdit() => m_document.CommitGesture("sequence-edit-curve");

    public override void CancelKeysEdit() => m_document.CancelGesture();

    // === Private ===

    private void Rebuild()
    {
        SequenceData sequence = m_document.Sequence;
        m_channels.Clear();

        // By binding, in the cast's order, then the tracks bound to no one.
        for (int binding = 0; binding <= sequence.Bindings.Count; binding++)
        {
            int wanted = (binding < sequence.Bindings.Count) ? binding : -1;
            for (int t = 0; t < sequence.Tracks.Count; t++)
            {
                SequenceTrack track = sequence.Tracks[t];
                bool bound = (track.Binding >= 0) && (track.Binding < sequence.Bindings.Count);
                if ((bound ? track.Binding : -1) != wanted)
                {
                    continue;
                }

                int keyChannels = track.KeyChannelCount;
                if (keyChannels == 0)
                {
                    m_channels.Add(new Channel(t, -1));
                    continue;
                }

                for (int c = 0; c < keyChannels; c++)
                {
                    m_channels.Add(new Channel(t, c));
                }
            }
        }

        // The shown tracks that are still there; their curve channels the curves.
        for (int i = m_shown.Count - 1; i >= 0; i--)
        {
            if (m_shown[i] >= sequence.Tracks.Count)
            {
                m_shown.RemoveAt(i);
            }
        }

        m_curves.Clear();
        foreach (int t in m_shown)
        {
            SequenceTrack track = sequence.Tracks[t];
            for (int c = 0; c < track.KeyChannelCount; c++)
            {
                if (track.KeyCurve(c) != null)
                {
                    m_curves.Add(new Channel(t, c));
                }
            }
        }
    }

    /// The track of the dopesheet's channel, read from the sequence now (a gesture replaces it);
    /// null when there is none.
    private SequenceTrack? TrackAt(int channel)
    {
        if ((channel < 0) || (channel >= m_channels.Count))
        {
            return null;
        }

        SequenceData sequence = m_document.Sequence;
        int track = m_channels[channel].Track;
        return (track < sequence.Tracks.Count) ? sequence.Tracks[track] : null;
    }

    private SequenceTrack? CurveTrack(int curve)
    {
        if ((curve < 0) || (curve >= m_curves.Count))
        {
            return null;
        }

        SequenceData sequence = m_document.Sequence;
        int track = m_curves[curve].Track;
        return (track < sequence.Tracks.Count) ? sequence.Tracks[track] : null;
    }

    /// A row's channel: its track and, for keys, which of the track's key channels (-1: the track's
    /// sections).
    public readonly struct Channel
    {
        public Channel(int track, int keys)
        {
            Track = track;
            Keys = keys;
        }

        public int Track { get; }

        public int Keys { get; }
    }
}

/// A sequence's markers as a ruler sees them: a hold says so on its label; a drag moves one as a
/// gesture of the document's, the markers kept by time when it ends, as the play reads them.
public sealed class SequenceMarkerSource : ITimeMarkerSource
{
    /// BORROWED.
    private readonly SequenceDocument m_document;

    public SequenceMarkerSource(SequenceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        m_document = document;
    }

    public override int MarkerCount => m_document.Sequence.Markers.Count;

    /// The document changed: the rulers read the markers again.
    public void Changed() => NotifyTimeMarkersChanged();

    public override void GetMarker(int marker, TimeMarker outMarker)
    {
        ArgumentNullException.ThrowIfNull(outMarker);

        List<SequenceMarker> markers = m_document.Sequence.Markers;
        if ((marker < 0) || (marker >= markers.Count))
        {
            return;
        }

        outMarker.Time = markers[marker].Time;
        outMarker.Label = markers[marker].Hold
            ? string.Create(CultureInfo.InvariantCulture, $"{markers[marker].Name} (hold)")
            : markers[marker].Name;
    }

    public override void BeginMarkerMove(int marker) => m_document.BeginGesture();

    public override void PreviewMarkerMove(int marker, float time)
    {
        List<SequenceMarker> markers = m_document.GestureSequence.Markers;
        if ((marker < 0) || (marker >= markers.Count))
        {
            return;
        }

        markers[marker].Time = System.Math.Max(0.0f, time);
        m_document.PreviewGesture();
    }

    public override void CommitMarkerMove()
    {
        // Kept by time, as the play reads them.
        List<SequenceMarker> markers = m_document.GestureSequence.Markers;
        for (int i = 1; i < markers.Count; i++)
        {
            for (int j = i; (j > 0) && (markers[j - 1].Time > markers[j].Time); j--)
            {
                (markers[j - 1], markers[j]) = (markers[j], markers[j - 1]);
            }
        }

        m_document.CommitGesture("sequence-move-marker");
    }

    public override void CancelMarkerMove() => m_document.CancelGesture();
}
