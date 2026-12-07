using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.PropertyAnimation;

/// One property track, keyed: its source and target, its kind, each channel's keys and the
/// quaternion keys. For data that holds tracks one by one (a sequence's property tracks); a clip's
/// cooked form is its own flat wire.
public static class PropertyTrackSerialization
{
    /// previousLayout reads a track saved before its target had a source (its target under
    /// `component`, a component's name): the legacy reader of the assets that hold tracks, one
    /// data version back.
    public static void Serialize(ISerializer ar, PropertyTrack track,
        bool previousLayout = false)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ArgumentNullException.ThrowIfNull(track);

        bool reading = ar.Mode == SerializeMode.Read;

        string target = track.Target;
        if (reading && previousLayout)
        {
            // Before a target had a source, every target was a component's name.
            track.Source = PropertyTargetSources.Component;
            Serializing.Serialize(ar, "component", ref target);
            track.Target = target;
        }
        else
        {
            string source = track.Source;
            Serializing.Serialize(ar, "source", ref source);
            Serializing.Serialize(ar, "target", ref target);
            track.Source = source;
            track.Target = target;
        }

        string path = track.PropertyPath;
        Serializing.Serialize(ar, "path", ref path);
        track.PropertyPath = path;

        byte kind = (byte)track.Kind;
        SerializeValue(ar, "kind", ref kind);

        // Every channel's keys in one pool, channel after channel, with each channel's count.
        List<uint> keyCount = [];
        List<float> keyTime = [];
        List<float> keyValue = [];
        List<float> keyTangentIn = [];
        List<float> keyTangentOut = [];
        List<byte> keyInterpolation = [];
        List<byte> keyTangentMode = [];
        List<float> quatTime = [];
        List<Float4> quatValue = [];
        if (!reading)
        {
            for (int c = 0; c < PropertyTrack.MaxChannels; c++)
            {
                Curve channel = track.Channels[c];
                keyCount.Add((uint)channel.KeyCount);
                foreach (CurveKey key in channel.Keys)
                {
                    keyTime.Add(key.Time);
                    keyValue.Add(key.Value);
                    keyTangentIn.Add(key.TangentIn);
                    keyTangentOut.Add(key.TangentOut);
                    keyInterpolation.Add((byte)key.Interpolation);
                    keyTangentMode.Add((byte)key.TangentMode);
                }
            }

            foreach (QuatKey key in track.QuatKeys)
            {
                quatTime.Add(key.Time);
                quatValue.Add(new Float4(key.Value.X, key.Value.Y, key.Value.Z, key.Value.W));
            }
        }

        ar.Key("keyCount");
        SerializeList(ar, keyCount);
        ar.Key("keyTime");
        SerializeList(ar, keyTime);
        ar.Key("keyValue");
        SerializeList(ar, keyValue);
        ar.Key("keyTangentIn");
        SerializeList(ar, keyTangentIn);
        ar.Key("keyTangentOut");
        SerializeList(ar, keyTangentOut);
        ar.Key("keyInterpolation");
        SerializeList(ar, keyInterpolation);
        ar.Key("keyTangentMode");
        SerializeList(ar, keyTangentMode);
        ar.Key("quatTime");
        SerializeList(ar, quatTime);
        ar.Key("quatValue");
        SerializeList(ar, quatValue);
        if (!reading)
        {
            return;
        }

        // Every count and index is checked against the pools before use: a short or damaged
        // payload leaves the track empty rather than reading past a list.
        track.Kind = (kind <= (byte)TrackValueKind.Color) ? (TrackValueKind)kind
            : TrackValueKind.Float;
        int pool = keyTime.Count;
        bool pooled = (keyValue.Count == pool) && (keyTangentIn.Count == pool)
            && (keyTangentOut.Count == pool) && (keyInterpolation.Count == pool)
            && (keyTangentMode.Count == pool);
        int cursor = 0;
        for (int c = 0; c < PropertyTrack.MaxChannels; c++)
        {
            track.Channels[c].Clear();
            int count = (pooled && (c < keyCount.Count)) ? (int)keyCount[c] : 0;
            if (count > pool - cursor)
            {
                break;
            }

            for (int k = 0; k < count; k++)
            {
                CurveKey key = new CurveKey
                {
                    Time = keyTime[cursor],
                    Value = keyValue[cursor],
                    TangentIn = keyTangentIn[cursor],
                    TangentOut = keyTangentOut[cursor],
                    Interpolation =
                        (keyInterpolation[cursor] <= (byte)CurveKeyInterpolation.Cubic)
                            ? (CurveKeyInterpolation)keyInterpolation[cursor]
                            : CurveKeyInterpolation.Linear,
                    TangentMode = (keyTangentMode[cursor] <= (byte)CurveTangentMode.Flat)
                        ? (CurveTangentMode)keyTangentMode[cursor]
                        : CurveTangentMode.Broken,
                };
                track.Channels[c].AddKey(key);
                cursor++;
            }
        }

        track.QuatKeys.Clear();
        for (int i = 0; i < System.Math.Min(quatTime.Count, quatValue.Count); i++)
        {
            Float4 v = quatValue[i];
            track.QuatKeys.Add(new QuatKey(quatTime[i],
                new Quaternion(v.X, v.Y, v.Z, v.W)));
        }
    }
}
