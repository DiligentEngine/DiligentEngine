using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Resource;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.PropertyAnimation.Resource;

/// The cooked WIRE for a clip: FLAT PARALLEL ARRAYS, so the serializer never nests.
///
/// The scalar key pool is shared by every channel and indexed per channel; the channels appear in
/// track then channel order; the rotation keys have a pool of their own, indexed per track.
///
/// Reconstruction walks the SAME order the writer used, and every index is bounded against the
/// pool it reads from: a malformed record yields a partial but safe clip rather than a read past
/// the end of an array.
///
/// Described by hand rather than by [Serialized], for the clip asset's legacy reader: a wire saved
/// before a track's target had a source keeps its targets under `trackComponent`, every one a
/// component's name.
public sealed class PropertyAnimationClipSource : ISerializable
{
    public static readonly ulong TypeId =
        Core.Serialization.TypeId.Of(
            "Diligent.PropertyAnimation.Resource.PropertyAnimationClipSource");

    public float Duration;

    // Per track: its target's source and name, and its property path.
    public List<string> TrackSource = [];
    public List<string> TrackTarget = [];
    public List<string> TrackPath = [];
    public List<byte> TrackKind = [];

    // Per scalar CHANNEL, in track then channel order.
    public List<uint> ChannelKeyStart = [];
    public List<uint> ChannelKeyCount = [];

    // The scalar key pool.
    public List<float> KeyTime = [];
    public List<float> KeyValue = [];
    public List<float> KeyTangentIn = [];
    public List<float> KeyTangentOut = [];
    public List<byte> KeyInterp = [];

    // Per track: its run of rotation keys, empty for a track that is not a rotation.
    public List<uint> TrackQuatStart = [];
    public List<uint> TrackQuatCount = [];
    public List<float> QuatTime = [];
    public List<Float4> QuatValue = [];

    /// Per scalar key: its CurveTangentMode, what an editor keeps. Appended, so a clip saved
    /// before modes reads with none, and each key Broken, its tangents as stored.
    public List<byte> KeyTangentMode = [];

    /// Flattens a runtime clip into the wire, which is the cooking half. The channels are appended
    /// in track then channel order, so the walk back reconstructs them identically.
    public static void FromClip(PropertyAnimationClip clip, PropertyAnimationClipSource outSource)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(outSource);

        outSource.Duration = clip.Duration;

        outSource.TrackSource.Clear();
        outSource.TrackTarget.Clear();
        outSource.TrackPath.Clear();
        outSource.TrackKind.Clear();
        outSource.ChannelKeyStart.Clear();
        outSource.ChannelKeyCount.Clear();
        outSource.KeyTime.Clear();
        outSource.KeyValue.Clear();
        outSource.KeyTangentIn.Clear();
        outSource.KeyTangentOut.Clear();
        outSource.KeyInterp.Clear();
        outSource.KeyTangentMode.Clear();
        outSource.TrackQuatStart.Clear();
        outSource.TrackQuatCount.Clear();
        outSource.QuatTime.Clear();
        outSource.QuatValue.Clear();

        foreach (PropertyTrack track in clip.Tracks)
        {
            outSource.TrackSource.Add(track.Source);
            outSource.TrackTarget.Add(track.Target);
            outSource.TrackPath.Add(track.PropertyPath);
            outSource.TrackKind.Add((byte)track.Kind);

            int channelCount = (int)track.Kind.ChannelCount();
            for (int c = 0; c < channelCount; c++)
            {
                List<CurveKey> keys = track.Channels[c].Keys;
                outSource.ChannelKeyStart.Add((uint)outSource.KeyTime.Count);
                outSource.ChannelKeyCount.Add((uint)keys.Count);

                foreach (CurveKey key in keys)
                {
                    outSource.KeyTime.Add(key.Time);
                    outSource.KeyValue.Add(key.Value);
                    outSource.KeyTangentIn.Add(key.TangentIn);
                    outSource.KeyTangentOut.Add(key.TangentOut);
                    outSource.KeyInterp.Add((byte)key.Interpolation);
                    outSource.KeyTangentMode.Add((byte)key.TangentMode);
                }
            }

            outSource.TrackQuatStart.Add((uint)outSource.QuatTime.Count);
            outSource.TrackQuatCount.Add((uint)track.QuatKeys.Count);
            foreach (QuatKey key in track.QuatKeys)
            {
                outSource.QuatTime.Add(key.Time);
                outSource.QuatValue.Add(new Float4(key.Value.X, key.Value.Y, key.Value.Z,
                    key.Value.W));
            }
        }
    }

    public void Serialize(ISerializer ar) => SerializeFields(ar, false);

    /// The wire, key by key. previousLayout reads one saved before a target had a source (its
    /// targets under `trackComponent`): the clip asset's legacy reader, one data version back.
    public void SerializeFields(ISerializer ar, bool previousLayout)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        ar.Key("duration");
        SerializeValue(ar, ref Duration);
        if ((ar.Mode == SerializeMode.Read) && previousLayout)
        {
            ar.Key("trackComponent");
            SerializeList(ar, TrackTarget);
            TrackSource.Clear();
            for (int i = 0; i < TrackTarget.Count; i++)
            {
                TrackSource.Add(PropertyTargetSources.Component);
            }
        }
        else
        {
            ar.Key("trackSource");
            SerializeList(ar, TrackSource);
            ar.Key("trackTarget");
            SerializeList(ar, TrackTarget);
        }

        ar.Key("trackPath");
        SerializeList(ar, TrackPath);
        ar.Key("trackKind");
        SerializeList(ar, TrackKind);
        ar.Key("channelKeyStart");
        SerializeList(ar, ChannelKeyStart);
        ar.Key("channelKeyCount");
        SerializeList(ar, ChannelKeyCount);
        ar.Key("keyTime");
        SerializeList(ar, KeyTime);
        ar.Key("keyValue");
        SerializeList(ar, KeyValue);
        ar.Key("keyTangentIn");
        SerializeList(ar, KeyTangentIn);
        ar.Key("keyTangentOut");
        SerializeList(ar, KeyTangentOut);
        ar.Key("keyInterp");
        SerializeList(ar, KeyInterp);
        ar.Key("trackQuatStart");
        SerializeList(ar, TrackQuatStart);
        ar.Key("trackQuatCount");
        SerializeList(ar, TrackQuatCount);
        ar.Key("quatTime");
        SerializeList(ar, QuatTime);
        ar.Key("quatValue");
        SerializeList(ar, QuatValue);

        // Appended: a keyed wire saved before modes has no key for it, and reads each key Broken.
        if ((ar.Mode != SerializeMode.Read) || ar.HasKey("keyTangentMode"))
        {
            ar.Key("keyTangentMode");
            SerializeList(ar, KeyTangentMode);
        }

        ar.EndObject();
    }

    /// Rebuilds a runtime clip from the wire, which is the loading half.
    public void FillClip(PropertyAnimationClip outClip)
    {
        ArgumentNullException.ThrowIfNull(outClip);

        outClip.Duration = Duration;
        outClip.Tracks.Clear();

        int trackCount = TrackKind.Count;
        int channelCursor = 0;

        for (int i = 0; i < trackCount; i++)
        {
            PropertyTrack track = new PropertyTrack();

            if ((i < TrackSource.Count) && !string.IsNullOrEmpty(TrackSource[i]))
            {
                track.Source = TrackSource[i];
            }

            if (i < TrackTarget.Count)
            {
                track.Target = TrackTarget[i];
            }

            if (i < TrackPath.Count)
            {
                track.PropertyPath = TrackPath[i];
            }

            // RANGE GUARD the kind: an out of range byte would make the channel count wrong and
            // desynchronise the cursor for every LATER track. Corrupt reads as a float, which is a
            // deterministic single channel walk.
            byte rawKind = TrackKind[i];
            track.Kind = (rawKind <= (byte)TrackValueKind.Color)
                ? (TrackValueKind)rawKind
                : TrackValueKind.Float;

            int channelCount = (int)track.Kind.ChannelCount();
            for (int c = 0; (c < channelCount) && (channelCursor < ChannelKeyStart.Count); c++)
            {
                uint start = ChannelKeyStart[channelCursor];
                uint count = (channelCursor < ChannelKeyCount.Count)
                    ? ChannelKeyCount[channelCursor]
                    : 0;

                for (uint j = 0; j < count; j++)
                {
                    int index = (int)(start + j);
                    if (index >= KeyTime.Count)
                    {
                        break;
                    }

                    CurveKey key = new CurveKey
                    {
                        Time = KeyTime[index],
                        Value = (index < KeyValue.Count) ? KeyValue[index] : 0.0f,
                        TangentIn = (index < KeyTangentIn.Count) ? KeyTangentIn[index] : 0.0f,
                        TangentOut = (index < KeyTangentOut.Count) ? KeyTangentOut[index] : 0.0f,
                    };

                    // A truncated or out of range mode keeps the key's own default, which is
                    // linear, rather than silently becoming a hold.
                    if ((index < KeyInterp.Count)
                        && (KeyInterp[index] <= (byte)CurveKeyInterpolation.Cubic))
                    {
                        key.Interpolation = (CurveKeyInterpolation)KeyInterp[index];
                    }

                    // A wire without modes, or a mode out of range: Broken, the tangents as
                    // stored.
                    if ((index < KeyTangentMode.Count)
                        && (KeyTangentMode[index] <= (byte)CurveTangentMode.Flat))
                    {
                        key.TangentMode = (CurveTangentMode)KeyTangentMode[index];
                    }

                    if (c < PropertyTrack.MaxChannels)
                    {
                        track.Channels[c].AddKey(key);
                    }
                }

                channelCursor++;
            }

            if ((track.Kind == TrackValueKind.Quat) && (i < TrackQuatStart.Count))
            {
                uint start = TrackQuatStart[i];
                uint count = (i < TrackQuatCount.Count) ? TrackQuatCount[i] : 0;

                for (uint j = 0; j < count; j++)
                {
                    int index = (int)(start + j);
                    if ((index >= QuatTime.Count) || (index >= QuatValue.Count))
                    {
                        break;
                    }

                    Float4 value = QuatValue[index];
                    track.QuatKeys.Add(new QuatKey(QuatTime[index],
                        new Quaternion(value.X, value.Y, value.Z, value.W)));
                }
            }

            outClip.Tracks.Add(track);
        }
    }
}

/// Builds a cooked clip into an evaluate ready runtime one.
///
/// PURELY CPU, so the whole build runs on a worker: a property clip is data and reflection alone,
/// with nothing to upload.
public sealed class PropertyAnimationClipFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<PropertyAnimationClip>();

    public Type CookedType => typeof(PropertyAnimationClipSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    /// Nothing is left for the main thread: the decode already produced the finished clip.
    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static PropertyAnimationClip? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a clip rather than a clip that failed
        // to read.
        if (instance.ReadObject() is not PropertyAnimationClipSource source)
        {
            return null;
        }

        PropertyAnimationClip clip = new PropertyAnimationClip();
        source.FillClip(clip);
        return clip;
    }
}

/// Registration for the property animation resource types.
///
/// Without it an instance writes its clip source fine and reads it back as null, which looks like
/// a missing asset rather than a missing call.
public static class PropertyAnimationResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("property-animation",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<PropertyAnimationClip, PropertyAnimationClipSource,
                PropertyAnimationClipFactory>(),
        ]);

    /// Hand written rather than generated: the clip source describes ITSELF (the clip asset's
    /// legacy reader), so a field walk would never see it.
    public static void RegisterAll(SerializableRegistry? registry = null)
    {
        SerializableRegistry target = registry ?? GlobalSerializableRegistry.Current;
        target.Register(PropertyAnimationClipSource.TypeId,
            () => new PropertyAnimationClipSource());
    }
}
