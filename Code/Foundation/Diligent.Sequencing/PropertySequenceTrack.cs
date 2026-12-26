using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.PropertyAnimation;
using Diligent.Scenes;

namespace Diligent.Sequencing;

/// Any property a target source finds (a component on the bound entity, or its transform; a
/// scene's settings), as property animation's track (its keys, its target, its sampling).
[DisplayName("Property")]
[Reflect]
public sealed class PropertySequenceTrack : SequenceTrack
{
    /// Edited in the panel (its keys, its curves), not the inspector.
    [Hidden]
    public PropertyTrack Property = new PropertyTrack();

    public override float Duration => Property.Duration;

    public override int Order => SequenceTrackOrder.Property;

    /// Bound to one of the cast when its target's source needs an entity (a component), to no one
    /// otherwise (a scene's settings).
    public override bool NeedsBinding
    {
        get
        {
            PropertyTargetSource? source = PropertyTargetSources.Find(Property.Source);
            return (source == null) || source.NeedsEntity;
        }
    }

    // === Editing: a channel per curve (x, y, z; r, g, b, a), or the rotation's keys ===

    public override int KeyChannelCount =>
        IsRotation ? 1 : (int)Property.Kind.ChannelCount();

    private bool IsRotation => Property.Kind == TrackValueKind.Quat;

    public override string GetKeyChannelName(int channel) => Property.Kind switch
    {
        TrackValueKind.Float3 => (channel < 3) ? "xyz"[channel].ToString() : string.Empty,
        TrackValueKind.Color => (channel < 4) ? "rgba"[channel].ToString() : string.Empty,
        TrackValueKind.Quat => "rotation",
        _ => "value",
    };

    public override void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        if (IsRotation)
        {
            foreach (QuatKey key in Property.QuatKeys)
            {
                outTimes.Add(key.Time);
            }
        }
        else if (channel < KeyChannelCount)
        {
            foreach (CurveKey key in Property.Channels[channel].Keys)
            {
                outTimes.Add(key.Time);
            }
        }
    }

    public override void MoveKeys(int channel, ReadOnlySpan<int> keys, float delta,
        List<int> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);

        moved.Clear();
        if (!IsRotation && (channel >= KeyChannelCount))
        {
            return;
        }

        List<float> times = [];
        GetKeyTimes(channel, times);
        List<int> order = [];
        SequenceKeys.MoveInTime(times, keys, delta, order, moved);
        if (IsRotation)
        {
            SequenceKeys.Reorder(Property.QuatKeys, order);
            for (int i = 0; i < times.Count; i++)
            {
                // A list of structs hands back a COPY on indexing, so the whole key is written
                // back. The Beef wrote through the element.
                QuatKey key = Property.QuatKeys[i];
                key.Time = times[i];
                Property.QuatKeys[i] = key;
            }

            return;
        }

        Curve curve = Property.Channels[channel];
        SequenceKeys.Reorder(curve.Keys, order);
        for (int i = 0; i < times.Count; i++)
        {
            CurveKey key = curve.Keys[i];
            key.Time = times[i];
            curve.Keys[i] = key;
        }

        curve.ApplyTangentModes();
    }

    public override void DeleteKeys(int channel, ReadOnlySpan<int> keys)
    {
        if (IsRotation)
        {
            for (int i = Property.QuatKeys.Count - 1; i >= 0; i--)
            {
                if (SequenceKeys.Contains(keys, i))
                {
                    Property.QuatKeys.RemoveAt(i);
                }
            }

            return;
        }

        if (channel >= KeyChannelCount)
        {
            return;
        }

        Curve curve = Property.Channels[channel];
        for (int i = curve.Keys.Count - 1; i >= 0; i--)
        {
            if (SequenceKeys.Contains(keys, i))
            {
                curve.Keys.RemoveAt(i);
            }
        }

        curve.ApplyTangentModes();
    }

    public override int InsertKey(int channel, float time)
    {
        float at = System.Math.Max(0.0f, time);
        if (IsRotation)
        {
            Quaternion value = (Property.QuatKeys.Count == 0)
                ? Quaternion.Identity
                : Property.SampleQuat(at);
            int index = 0;
            while ((index < Property.QuatKeys.Count) && (Property.QuatKeys[index].Time < at))
            {
                index++;
            }

            Property.QuatKeys.Insert(index, new QuatKey
            {
                Time = at,
                Value = value,
            });
            return index;
        }

        if (channel >= KeyChannelCount)
        {
            return -1;
        }

        Curve curve = Property.Channels[channel];
        List<float> times = [];
        GetKeyTimes(channel, times);
        int existing = SequenceKeys.IndexAt(times, at);

        // A key is already there.
        if (existing >= 0)
        {
            return existing;
        }

        CurveKey key = new CurveKey(at, curve.IsEmpty ? 0.0f : curve.Evaluate(at),
            CurveKeyInterpolation.Cubic)
        {
            TangentMode = CurveTangentMode.Auto,
        };
        curve.AddKey(key);
        curve.ApplyTangentModes();
        GetKeyTimes(channel, times);
        return SequenceKeys.IndexAt(times, at);
    }

    public override Curve? KeyCurve(int channel) =>
        (!IsRotation && (channel < KeyChannelCount)) ? Property.Channels[channel] : null;

    public override bool TryGetKeyRotation(int channel, int key, out Quaternion rotation)
    {
        rotation = Quaternion.Identity;
        if (!IsRotation || (channel != 0) || (key < 0) || (key >= Property.QuatKeys.Count))
        {
            return false;
        }

        rotation = Property.QuatKeys[key].Value;
        return true;
    }

    public override bool SetKeyRotation(int channel, int key, Quaternion rotation)
    {
        if (!IsRotation || (channel != 0) || (key < 0) || (key >= Property.QuatKeys.Count))
        {
            return false;
        }

        QuatKey held = Property.QuatKeys[key];
        held.Value = Diligent.Core.Math.Normalized(rotation);
        Property.QuatKeys[key] = held;
        return true;
    }

    public override SequenceTrackRunner? Begin(SequenceTrackContext context)
    {
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(context.Scene!, Property, target);
        switch (target.Status)
        {
            case TrackTargetStatus.Resolved:
                return new PropertyRunner(context.Scene!, context.Entity, Property, target);

            case TrackTargetStatus.UnknownSource:
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sequence: track '{Name}': no target source '{Property.Source}' is registered, skipped");
                break;

            case TrackTargetStatus.UnknownTarget:
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sequence: track '{Name}': the scene has no {Property.Source} '{Property.Target}', skipped");
                break;

            case TrackTargetStatus.UnknownProperty:
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sequence: track '{Name}': property '{Property.PropertyPath}' not found on '{Property.Target}', skipped");
                break;

            case TrackTargetStatus.KindMismatch:
            default:
                GlobalLogger.Log(LogLevel.Warning,
                    $"Sequence: track '{Name}': '{Property.Target}.{Property.PropertyPath}' is not of the track's kind, skipped");
                break;
        }

        return null;
    }

    public override void Serialize(ISerializer ar)
    {
        base.Serialize(ar);
        PropertyTrackSerialization.Serialize(ar, Property);
    }

    public override void ReadPreviousLayout(ISerializer ar)
    {
        base.Serialize(ar);
        PropertyTrackSerialization.Serialize(ar, Property, true);
    }

    /// Writes a property track each step, on its entity when its source needs one. The value it
    /// found before its first write is kept, so a Restore finish (and the editor's preview) can
    /// put it back; what its source does around the writes (a scene's settings detached from
    /// their profile) is told when it has.
    private sealed class PropertyRunner : SequenceTrackRunner
    {
        /// BORROWED, both.
        private readonly Scene m_scene;
        private readonly PropertyTrack m_track;
        private readonly EntityHandle m_entity;
        private readonly TrackTarget m_target;

        private PropertyTargetWrites? m_writes;
        private PropertyValue m_original = PropertyValue.Empty;
        private bool m_changed;

        public PropertyRunner(Scene scene, EntityHandle entity, PropertyTrack track,
            TrackTarget target)
        {
            m_scene = scene;
            m_entity = entity;
            m_track = track;
            m_target = target;
        }

        /// The entity is there, or the source needs none.
        private bool HasPlace => !m_target.Source!.NeedsEntity || m_scene.IsValid(m_entity);

        public override void Evaluate(SequenceStep sequenceStep)
        {
            if (!HasPlace)
            {
                return;
            }

            if (!m_changed)
            {
                m_original = TrackTargets.Read(m_scene, m_target, m_entity);
                m_changed = true;
                m_writes = m_target.Source!.BeginWrites(m_scene, m_target);
            }

            _ = TrackTargets.Apply(m_scene, m_target, m_entity, m_track, sequenceStep.Time);
        }

        public override void Release(bool restore)
        {
            if (restore && m_changed && HasPlace)
            {
                if (m_original.HasValue)
                {
                    _ = TrackTargets.Write(m_scene, m_target, m_entity, m_original);
                }

                m_writes?.Restored();
            }

            m_writes = null;
            m_changed = false;
        }
    }
}
