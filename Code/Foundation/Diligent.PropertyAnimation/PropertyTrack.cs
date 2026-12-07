using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.PropertyAnimation;

/// One animated property.
///
/// Source names the target source that finds it (PropertyTargetSources: `component` by default);
/// Target is what that source finds (a component type's reflected name, a settings id); the path
/// is dot joined for a nested property, such as "light.tint". A float drives the first channel, a
/// vector the first three, a colour all four, and a rotation its own keys instead.
public sealed class PropertyTrack
{
    /// The widest a scalar kind needs, which is a colour's four.
    public const int MaxChannels = 4;

    public string Source { get; set; } = PropertyTargetSources.Component;

    public string Target { get; set; } = string.Empty;

    public string PropertyPath { get; set; } = string.Empty;

    public TrackValueKind Kind { get; set; } = TrackValueKind.Float;

    public Curve[] Channels { get; } =
        [new Curve(), new Curve(), new Curve(), new Curve()];

    public List<QuatKey> QuatKeys { get; } = [];

    /// The track's own span: the longest of the channels it uses, and its rotation keys.
    public float Duration
    {
        get
        {
            float duration = 0.0f;
            int channelCount = (int)Kind.ChannelCount();
            for (int i = 0; i < channelCount; i++)
            {
                duration = System.Math.Max(duration, Channels[i].Duration);
            }

            if (QuatKeys.Count != 0)
            {
                duration = System.Math.Max(duration, QuatKeys[^1].Time);
            }

            return duration;
        }
    }

    /// Samples the track. The caller wraps or clamps the time: looping is the clip's business, not
    /// a track's.
    public PropertyValue Sample(float time) =>
        Kind switch
        {
            TrackValueKind.Float => PropertyValue.FromFloat(Channels[0].Evaluate(time)),
            TrackValueKind.Float3 => PropertyValue.FromFloat3(new Float3(
                Channels[0].Evaluate(time), Channels[1].Evaluate(time),
                Channels[2].Evaluate(time))),
            TrackValueKind.Color => PropertyValue.FromColor(new Color(
                Channels[0].Evaluate(time), Channels[1].Evaluate(time),
                Channels[2].Evaluate(time), Channels[3].Evaluate(time))),
            _ => PropertyValue.FromQuaternion(SampleQuat(time)),
        };

    /// Samples, but KEEPS the current value for any channel that has no keys.
    ///
    /// An empty channel does not drive its component. Without this an entity animated only in one
    /// axis would be teleported to nought in the other two, the empty curves sampling zero. A
    /// current value that could not be read falls back to nought, and a track whose channels are
    /// all empty answers the current value unchanged, which writes nothing.
    public PropertyValue SampleMerged(float time, PropertyValue current)
    {
        switch (Kind)
        {
            case TrackValueKind.Float:
                return (Channels[0].KeyCount > 0)
                    ? PropertyValue.FromFloat(Channels[0].Evaluate(time))
                    : current;

            case TrackValueKind.Float3:
            {
                Float3 vector = current.HasValue ? current.Vector : new Float3(0, 0, 0);
                return PropertyValue.FromFloat3(new Float3(
                    (Channels[0].KeyCount > 0) ? Channels[0].Evaluate(time) : vector.X,
                    (Channels[1].KeyCount > 0) ? Channels[1].Evaluate(time) : vector.Y,
                    (Channels[2].KeyCount > 0) ? Channels[2].Evaluate(time) : vector.Z));
            }

            case TrackValueKind.Color:
            {
                Color color = current.HasValue ? current.Color : new Color(0, 0, 0, 0);
                return PropertyValue.FromColor(new Color(
                    (Channels[0].KeyCount > 0) ? Channels[0].Evaluate(time) : color.R,
                    (Channels[1].KeyCount > 0) ? Channels[1].Evaluate(time) : color.G,
                    (Channels[2].KeyCount > 0) ? Channels[2].Evaluate(time) : color.B,
                    (Channels[3].KeyCount > 0) ? Channels[3].Evaluate(time) : color.A));
            }

            default:
                return (QuatKeys.Count == 0)
                    ? current
                    : PropertyValue.FromQuaternion(SampleQuat(time));
        }
    }

    /// Interpolates the rotation keys, clamped to the ends and along the shorter arc.
    public Quaternion SampleQuat(float time)
    {
        int count = QuatKeys.Count;
        if (count == 0)
        {
            return Quaternion.Identity;
        }

        if ((count == 1) || (time <= QuatKeys[0].Time))
        {
            return QuatKeys[0].Value;
        }

        if (time >= QuatKeys[count - 1].Time)
        {
            return QuatKeys[count - 1].Value;
        }

        int i = 0;
        while (((i + 1) < count) && (QuatKeys[i + 1].Time <= time))
        {
            i++;
        }

        QuatKey a = QuatKeys[i];
        QuatKey b = QuatKeys[i + 1];
        float segment = b.Time - a.Time;
        if (segment <= 1e-6f)
        {
            return b.Value;
        }

        return Core.Math.Slerp(a.Value, b.Value, (time - a.Time) / segment);
    }
}

/// A cooked or authored clip: a duration and its tracks.
///
/// IMMUTABLE SHARED DATA at runtime. A playing component owns only its time, its state and its
/// binding cache, so one clip serves every entity playing it. How it loops belongs to the
/// component, not here: two entities can play the same clip differently.
public sealed class PropertyAnimationClip
{
    public float Duration { get; set; }

    public List<PropertyTrack> Tracks { get; } = [];

    /// The longest track's span. Called after editing, to refresh the duration.
    public float ComputeDuration()
    {
        float duration = 0.0f;
        foreach (PropertyTrack track in Tracks)
        {
            duration = System.Math.Max(duration, track.Duration);
        }

        return duration;
    }
}
