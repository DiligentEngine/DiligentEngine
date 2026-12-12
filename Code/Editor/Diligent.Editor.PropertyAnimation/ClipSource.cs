using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.GUI;
using Diligent.PropertyAnimation;
using PropertyValue = Diligent.PropertyAnimation.PropertyValue;

namespace Diligent.Editor.PropertyAnimation;

/// The clip as the toolkit's dopesheet and curve view see it: a channel per scalar curve of each
/// track (a Float3's x, y, z, a Color's r, g, b, a) and a rotation track one channel of its keys;
/// the curve view the chosen tracks' scalar curves. Each move, deletion, insertion and curve edit
/// is one step of the document's, a first key on an empty channel taking the application's value of
/// its target.
public sealed class ClipSource : ICurveSource, ITimelineSource
{
    /// Keys this close are at one time.
    private const float SameTime = 1e-4f;

    /// Borrowed: its owner's, which outlives it.
    private readonly ClipDocument m_document;

    /// The dopesheet's.
    private readonly List<Channel> m_channels = [];

    /// The curve view's: the shown tracks' scalar channels.
    private readonly List<Channel> m_curves = [];

    private readonly List<int> m_shown = [];

    /// A move's clip as it began.
    private readonly PropertyAnimationClip m_moveFrom = new PropertyAnimationClip();

    private readonly List<ITimelineSourceClient> m_timelineClients = [];

    public ClipSource(ClipDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        m_document = document;
        Rebuild();
    }

    /// The application's value of a track's target now (the bound entity's), for a first key; empty:
    /// the type's zero.
    public Func<PropertyTrack, PropertyValue>? CurrentValue { get; set; }

    public ReadOnlySpan<Channel> Channels => CollectionsMarshal.AsSpan(m_channels);

    public ReadOnlySpan<int> ShownTracks => CollectionsMarshal.AsSpan(m_shown);

    // === ITimelineSource ===

    public int ChannelCount => m_channels.Count;

    public override int CurveCount => m_curves.Count;

    /// A track's channels' path ("Light.Tint").
    public static string TrackPath(PropertyTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        return string.Create(CultureInfo.InvariantCulture,
            $"{track.Target}.{track.PropertyPath}");
    }

    /// The tracks whose curves the curve view shows (the chosen ones); empty: none.
    public void ShowTracks(ReadOnlySpan<int> tracks)
    {
        m_shown.Clear();
        m_shown.AddRange(tracks);
        Refresh();
    }

    /// The document changed (its owner calls this from the document's OnChanged): the channels and
    /// curves read again, the views told.
    public void Refresh()
    {
        Rebuild();
        for (int i = 0; i < m_timelineClients.Count; ++i)
        {
            m_timelineClients[i].OnTimelineChanged();
        }

        NotifyCurvesChanged();
    }

    public string GetChannelPath(int channel)
    {
        if ((channel < 0) || (channel >= m_channels.Count) || !Valid(m_channels[channel]))
        {
            return string.Empty;
        }

        return ChannelName(m_channels[channel]);
    }

    public void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        if ((channel < 0) || (channel >= m_channels.Count) || !Valid(m_channels[channel]))
        {
            return;
        }

        Channel at = m_channels[channel];
        PropertyTrack track = m_document.Clip.Tracks[at.Track];
        if (at.Curve < 0)
        {
            foreach (QuatKey key in track.QuatKeys)
            {
                outTimes.Add(key.Time);
            }
        }
        else
        {
            foreach (CurveKey key in track.Channels[at.Curve].Keys)
            {
                outTimes.Add(key.Time);
            }
        }
    }

    public void BeginKeysMove()
    {
        m_document.BeginGesture();
        m_document.Clip.CopyTo(m_moveFrom);
    }

    public void PreviewKeysMove(ReadOnlySpan<TimelineKeyRef> keys, float delta,
        List<TimelineKeyRef> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);

        moved.Clear();
        if (!m_document.InGesture)
        {
            return;
        }

        PropertyAnimationClip clip = m_document.GestureClip;

        // Each preview from where the keys were.
        m_moveFrom.CopyTo(clip);

        // Channel by channel: its moved keys shifted, the channel sorted again.
        List<int> done = [];
        List<int> indices = [];
        List<int> placed = [];
        foreach (TimelineKeyRef first in keys)
        {
            if (done.Contains(first.Channel) || (first.Channel < 0)
                || (first.Channel >= m_channels.Count) || !Valid(m_channels[first.Channel]))
            {
                continue;
            }

            done.Add(first.Channel);
            indices.Clear();
            foreach (TimelineKeyRef key in keys)
            {
                if (key.Channel == first.Channel)
                {
                    indices.Add(key.Index);
                }
            }

            Channel at = m_channels[first.Channel];
            PropertyTrack track = clip.Tracks[at.Track];
            if (at.Curve < 0)
            {
                MoveQuatKeys(track.QuatKeys, indices, delta, placed);
            }
            else
            {
                MoveCurveKeys(track.Channels[at.Curve].Keys, indices, delta, placed);
                track.Channels[at.Curve].ApplyTangentModes();
            }

            foreach (int index in placed)
            {
                moved.Add(new TimelineKeyRef(first.Channel, index));
            }
        }

        m_document.PreviewGesture();
    }

    public void CommitKeysMove() => m_document.CommitGesture("propanim-move-keys");

    public void CancelKeysMove() => m_document.CancelGesture();

    public bool DeleteKeys(ReadOnlySpan<TimelineKeyRef> keys)
    {
        // Only keys that are there; none, nothing changes.
        List<TimelineKeyRef> there = [];
        List<float> times = [];
        foreach (TimelineKeyRef key in keys)
        {
            if ((key.Channel < 0) || (key.Channel >= m_channels.Count))
            {
                continue;
            }

            GetKeyTimes(key.Channel, times);
            if ((key.Index >= 0) && (key.Index < times.Count))
            {
                there.Add(key);
            }
        }

        if (there.Count == 0)
        {
            return false;
        }

        // Last first, so each index still names its key.
        there.Sort((a, b) => b.Index.CompareTo(a.Index));

        List<Channel> channels = [.. m_channels];
        m_document.Edit("propanim-delete-keys", clip =>
        {
            foreach (TimelineKeyRef key in there)
            {
                Channel at = channels[key.Channel];
                PropertyTrack track = clip.Tracks[at.Track];
                if (at.Curve < 0)
                {
                    track.QuatKeys.RemoveAt(key.Index);
                }
                else
                {
                    track.Channels[at.Curve].Keys.RemoveAt(key.Index);
                    track.Channels[at.Curve].ApplyTangentModes();
                }
            }
        });

        return true;
    }

    public bool InsertKey(int channel, float time, out TimelineKeyRef made)
    {
        made = default;
        if ((channel < 0) || (channel >= m_channels.Count) || !Valid(m_channels[channel])
            || !m_document.HasClip)
        {
            return false;
        }

        Channel at = m_channels[channel];
        float keyTime = System.Math.Max(0.0f, time);
        PropertyTrack track = m_document.Clip.Tracks[at.Track];

        // A key already at that time is the one made.
        List<float> times = [];
        GetKeyTimes(channel, times);
        for (int i = 0; i < times.Count; i++)
        {
            if (System.Math.Abs(times[i] - keyTime) < SameTime)
            {
                made = new TimelineKeyRef(channel, i);
                return true;
            }
        }

        PropertyValue current = (CurrentValue != null)
            ? CurrentValue(track)
            : PropertyValue.Empty;
        int index = 0;
        if (at.Curve < 0)
        {
            Quaternion value = (track.QuatKeys.Count != 0)
                ? track.SampleQuat(keyTime)
                : ((current.HasValue && (current.Kind == TrackValueKind.Quat))
                    ? current.Rotation
                    : Quaternion.Identity);
            foreach (QuatKey key in track.QuatKeys)
            {
                index += (key.Time < keyTime) ? 1 : 0;
            }

            int place = index;
            m_document.Edit("propanim-insert-key", clip =>
                clip.Tracks[at.Track].QuatKeys.Insert(place, new QuatKey(keyTime, value)));
        }
        else
        {
            Curve curve = track.Channels[at.Curve];
            float value = (curve.KeyCount > 0)
                ? curve.Evaluate(keyTime)
                : PartOf(current, track.Kind, at.Curve);
            foreach (CurveKey key in curve.Keys)
            {
                index += (key.Time < keyTime) ? 1 : 0;
            }

            m_document.Edit("propanim-insert-key", clip =>
            {
                Curve edited = clip.Tracks[at.Track].Channels[at.Curve];
                CurveKey key = new CurveKey(keyTime, value, CurveKeyInterpolation.Cubic)
                {
                    TangentMode = CurveTangentMode.Auto,
                };

                edited.AddKey(key);
                edited.ApplyTangentModes();
            });
        }

        made = new TimelineKeyRef(channel, index);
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

        if ((curve < 0) || (curve >= m_curves.Count) || !Valid(m_curves[curve]))
        {
            return;
        }

        Channel at = m_curves[curve];
        outInfo.Name = ChannelName(at);
        outInfo.StrokeColor = PartColor(m_document.Clip.Tracks[at.Track].Kind, at.Curve);
    }

    public override ReadOnlySpan<CurveKey> GetKeys(int curve)
    {
        if ((curve < 0) || (curve >= m_curves.Count) || !Valid(m_curves[curve]))
        {
            return default;
        }

        Channel at = m_curves[curve];
        return CollectionsMarshal.AsSpan(
            m_document.Clip.Tracks[at.Track].Channels[at.Curve].Keys);
    }

    public override void BeginKeysEdit() => m_document.BeginGesture();

    public override void PreviewKeys(int curve, ReadOnlySpan<CurveKey> keys)
    {
        if (!m_document.InGesture || (curve < 0) || (curve >= m_curves.Count)
            || !Valid(m_curves[curve]))
        {
            return;
        }

        Channel at = m_curves[curve];
        List<CurveKey> edited = m_document.GestureClip.Tracks[at.Track].Channels[at.Curve].Keys;
        edited.Clear();
        edited.AddRange(keys);
        m_document.PreviewGesture();
    }

    public override void CommitKeysEdit() => m_document.CommitGesture("propanim-edit-curve");

    public override void CancelKeysEdit() => m_document.CancelGesture();

    // === Private ===

    private static string PartName(TrackValueKind kind, int curve)
    {
        string[] xyz = ["x", "y", "z"];
        string[] rgba = ["r", "g", "b", "a"];
        if ((kind == TrackValueKind.Float3) && (curve >= 0) && (curve < 3))
        {
            return xyz[curve];
        }

        if ((kind == TrackValueKind.Color) && (curve >= 0) && (curve < 4))
        {
            return rgba[curve];
        }

        return string.Empty;
    }

    // A curve's stroke: x and r red, y and g green, z and b blue, a grey, a lone float amber.
    private static Color PartColor(TrackValueKind kind, int curve)
    {
        if (kind == TrackValueKind.Float)
        {
            return new Color(0.95f, 0.75f, 0.3f, 1.0f);
        }

        Color[] colors =
        [
            new Color(0.92f, 0.38f, 0.38f, 1.0f),
            new Color(0.42f, 0.82f, 0.45f, 1.0f),
            new Color(0.42f, 0.62f, 1.0f, 1.0f),
            new Color(0.8f, 0.8f, 0.8f, 1.0f),
        ];

        return ((curve >= 0) && (curve < 4))
            ? colors[curve]
            : new Color(0.9f, 0.9f, 0.9f, 1.0f);
    }

    // A scalar channel's value in the application's value of its whole track.
    private static float PartOf(PropertyValue value, TrackValueKind kind, int curve)
    {
        if (!value.HasValue)
        {
            return 0.0f;
        }

        switch (kind)
        {
            case TrackValueKind.Float:
                return (value.Kind == TrackValueKind.Float) ? value.Scalar : 0.0f;

            case TrackValueKind.Float3:
                {
                    if ((value.Kind != TrackValueKind.Float3) || (curve < 0) || (curve >= 3))
                    {
                        return 0.0f;
                    }

                    float[] xyz = [value.Vector.X, value.Vector.Y, value.Vector.Z];
                    return xyz[curve];
                }

            case TrackValueKind.Color:
                {
                    if ((value.Kind != TrackValueKind.Color) || (curve < 0) || (curve >= 4))
                    {
                        return 0.0f;
                    }

                    float[] rgba =
                        [value.Color.R, value.Color.G, value.Color.B, value.Color.A];
                    return rgba[curve];
                }

            default:
                return 0.0f;
        }
    }

    // Keys sorted again by time after some were moved (stably: a key keeps its place among
    // equals), and where each moved one went into `outPlaced`.
    private static void MoveCurveKeys(List<CurveKey> keys, List<int> moved, float delta,
        List<int> outPlaced)
    {
        Span<CurveKey> span = CollectionsMarshal.AsSpan(keys);
        List<int> from = [];
        for (int i = 0; i < span.Length; i++)
        {
            from.Add(i);
            if (moved.Contains(i))
            {
                span[i].Time = System.Math.Max(0.0f, span[i].Time + delta);
            }
        }

        for (int i = 1; i < span.Length; i++)
        {
            CurveKey key = span[i];
            int origin = from[i];
            int j = i;
            while ((j > 0) && (span[j - 1].Time > key.Time))
            {
                span[j] = span[j - 1];
                from[j] = from[j - 1];
                j--;
            }

            span[j] = key;
            from[j] = origin;
        }

        Placed(from, moved, outPlaced);
    }

    private static void MoveQuatKeys(List<QuatKey> keys, List<int> moved, float delta,
        List<int> outPlaced)
    {
        Span<QuatKey> span = CollectionsMarshal.AsSpan(keys);
        List<int> from = [];
        for (int i = 0; i < span.Length; i++)
        {
            from.Add(i);
            if (moved.Contains(i))
            {
                span[i].Time = System.Math.Max(0.0f, span[i].Time + delta);
            }
        }

        for (int i = 1; i < span.Length; i++)
        {
            QuatKey key = span[i];
            int origin = from[i];
            int j = i;
            while ((j > 0) && (span[j - 1].Time > key.Time))
            {
                span[j] = span[j - 1];
                from[j] = from[j - 1];
                j--;
            }

            span[j] = key;
            from[j] = origin;
        }

        Placed(from, moved, outPlaced);
    }

    // Where each moved key went: its index in the order now.
    private static void Placed(List<int> from, List<int> moved, List<int> outPlaced)
    {
        outPlaced.Clear();
        foreach (int index in moved)
        {
            for (int i = 0; i < from.Count; i++)
            {
                if (from[i] == index)
                {
                    outPlaced.Add(i);
                }
            }
        }
    }

    private void Rebuild()
    {
        PropertyAnimationClip clip = m_document.Clip;
        m_channels.Clear();
        for (int t = 0; t < clip.Tracks.Count; t++)
        {
            PropertyTrack track = clip.Tracks[t];
            if (track.Kind == TrackValueKind.Quat)
            {
                m_channels.Add(new Channel(t, -1));
                continue;
            }

            for (int c = 0; c < (int)track.Kind.ChannelCount(); c++)
            {
                m_channels.Add(new Channel(t, c));
            }
        }

        // The shown tracks that are still there; their scalar channels the curves.
        for (int i = m_shown.Count - 1; i >= 0; i--)
        {
            if (m_shown[i] >= clip.Tracks.Count)
            {
                m_shown.RemoveAt(i);
            }
        }

        m_curves.Clear();
        foreach (int t in m_shown)
        {
            PropertyTrack track = clip.Tracks[t];
            if (track.Kind == TrackValueKind.Quat)
            {
                // A rotation has no scalar curves.
                continue;
            }

            for (int c = 0; c < (int)track.Kind.ChannelCount(); c++)
            {
                m_curves.Add(new Channel(t, c));
            }
        }
    }

    private bool Valid(Channel channel)
    {
        PropertyAnimationClip clip = m_document.Clip;
        if ((channel.Track < 0) || (channel.Track >= clip.Tracks.Count))
        {
            return false;
        }

        PropertyTrack track = clip.Tracks[channel.Track];
        return (channel.Curve < 0)
            ? (track.Kind == TrackValueKind.Quat)
            : ((track.Kind != TrackValueKind.Quat)
                && (channel.Curve < (int)track.Kind.ChannelCount()));
    }

    // A channel's path: its track's, then a Float3's x, y, z or a Color's r, g, b, a.
    private string ChannelName(Channel channel)
    {
        PropertyTrack track = m_document.Clip.Tracks[channel.Track];
        string path = TrackPath(track);
        string part = PartName(track.Kind, channel.Curve);
        return (part.Length == 0)
            ? path
            : string.Create(CultureInfo.InvariantCulture, $"{path}.{part}");
    }

    /// A channel: its track and, for a scalar track, which of its curves (-1: a rotation's keys).
    public readonly struct Channel
    {
        public Channel(int track, int curve)
        {
            Track = track;
            Curve = curve;
        }

        public int Track { get; }

        public int Curve { get; }
    }
}
