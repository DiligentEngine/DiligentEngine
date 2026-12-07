using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.PropertyAnimation.Resource.Tests;

/// The cooked clip's wire: flatten, serialize, read back, rebuild.
public class PropertyAnimationClipSourceTests
{
    /// The counts pin the flattening's SHAPE: three tracks, seven channel entries, which is three
    /// plus four plus none, thirteen scalar keys and two rotation keys.
    [Fact]
    public void FlatteningLaysTheClipOutFlat()
    {
        PropertyAnimationClip made = ClipFixture.Make();

        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        PropertyAnimationClipSource.FromClip(made, source);

        Assert.Equal(3, source.TrackKind.Count);
        Assert.Equal(7, source.ChannelKeyStart.Count);
        Assert.Equal(7, source.ChannelKeyCount.Count);
        Assert.Equal(13, source.KeyTime.Count);
        Assert.Equal(2, source.QuatValue.Count);
        Assert.Equal(3, source.TrackQuatStart.Count);
    }

    [Fact]
    public void TheWireRoundTripsThroughTheSerializer()
    {
        PropertyAnimationClip original = ClipFixture.Make();

        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        PropertyAnimationClipSource.FromClip(original, source);

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(stream, SerializeMode.Write);
            ((ISerializable)source).Serialize(writer);
            Assert.True(writer.IsOk);
        }

        _ = stream.Seek(0, SeekOrigin.Begin);

        PropertyAnimationClipSource restored = new PropertyAnimationClipSource();
        {
            BinarySerializer reader = new BinarySerializer(stream, SerializeMode.Read);
            ((ISerializable)restored).Serialize(reader);
            Assert.True(reader.IsOk);
        }

        PropertyAnimationClip rebuilt = new PropertyAnimationClip();
        restored.FillClip(rebuilt);

        Assert.Equal(original.Tracks.Count, rebuilt.Tracks.Count);
        Assert.True(Near(rebuilt.Duration, original.Duration));

        Assert.Equal("Transform", rebuilt.Tracks[0].Target);
        Assert.Equal("Position", rebuilt.Tracks[0].PropertyPath);
        Assert.Equal(TrackValueKind.Float3, rebuilt.Tracks[0].Kind);
        Assert.Equal("Light.Tint", rebuilt.Tracks[1].PropertyPath);
        Assert.Equal(TrackValueKind.Quat, rebuilt.Tracks[2].Kind);

        // The clip is IDENTICAL where it counts: what it samples to, across every kind.
        float[] times = [0.0f, 0.5f, 1.0f, 1.5f, 2.0f];
        foreach (float time in times)
        {
            Float3 a = original.Tracks[0].Sample(time).Vector;
            Float3 b = rebuilt.Tracks[0].Sample(time).Vector;
            Assert.True(Near(a.X, b.X));
            Assert.True(Near(a.Y, b.Y));
            Assert.True(Near(a.Z, b.Z));

            Color ca = original.Tracks[1].Sample(time).Color;
            Color cb = rebuilt.Tracks[1].Sample(time).Color;
            Assert.True(Near(ca.R, cb.R));
            Assert.True(Near(ca.A, cb.A));

            Quaternion qa = original.Tracks[2].Sample(time).Rotation;
            Quaternion qb = rebuilt.Tracks[2].Sample(time).Rotation;
            Assert.True(Near(qa.W, qb.W));
            Assert.True(Near(qa.Y, qb.Y));
        }
    }

    /// The interpolation mode and the tangents survive, rather than quietly becoming linear with
    /// none.
    [Fact]
    public void AKeysShapeSurvivesTheWire()
    {
        PropertyAnimationClip original = ClipFixture.Make();

        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        PropertyAnimationClipSource.FromClip(original, source);

        PropertyAnimationClip rebuilt = new PropertyAnimationClip();
        source.FillClip(rebuilt);

        List<CurveKey> keys = rebuilt.Tracks[0].Channels[0].Keys;
        Assert.Equal(2, keys.Count);
        Assert.Equal(CurveKeyInterpolation.Cubic, keys[0].Interpolation);
        Assert.True(Near(keys[0].TangentOut, 2.0f));
        Assert.Equal(CurveKeyInterpolation.Constant,
            rebuilt.Tracks[0].Channels[2].Keys[0].Interpolation);
    }

    /// A key's tangent mode survives the wire; a wire from before modes reads every key Broken,
    /// its tangents as stored.
    [Fact]
    public void AKeysTangentModeRoundTripsAndAnOlderWireReadsBroken()
    {
        PropertyAnimationClip original = ClipFixture.Make();

        // Written through a SPAN: a C# list indexer gives a copy, so `Keys[0].TangentMode = x`
        // would be lost, which is the trap the scene's transform writes hit too.
        CollectionsMarshal.AsSpan(original.Tracks[0].Channels[0].Keys)[0].TangentMode =
            CurveTangentMode.Auto;
        CollectionsMarshal.AsSpan(original.Tracks[0].Channels[1].Keys)[0].TangentMode =
            CurveTangentMode.Flat;

        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        PropertyAnimationClipSource.FromClip(original, source);
        Assert.Equal(source.KeyTime.Count, source.KeyTangentMode.Count);

        PropertyAnimationClip rebuilt = new PropertyAnimationClip();
        source.FillClip(rebuilt);
        Assert.Equal(CurveTangentMode.Auto,
            rebuilt.Tracks[0].Channels[0].Keys[0].TangentMode);
        Assert.Equal(CurveTangentMode.Flat,
            rebuilt.Tracks[0].Channels[1].Keys[0].TangentMode);

        // A clip saved before modes: every key keeps its tangents as stored.
        source.KeyTangentMode.Clear();
        PropertyAnimationClip older = new PropertyAnimationClip();
        source.FillClip(older);
        Assert.Equal(CurveTangentMode.Broken,
            older.Tracks[0].Channels[0].Keys[0].TangentMode);
        Assert.True(Near(older.Tracks[0].Channels[0].Keys[0].TangentOut, 2.0f));
    }

    /// A malformed record yields a partial but SAFE clip: every index is bounded against the pool
    /// it reads from, so a claim of ninety nine keys over an empty pool produces none rather than
    /// reading past the end.
    [Fact]
    public void AMalformedRecordReadsNothingItDoesNotHave()
    {
        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        source.TrackKind.Add((byte)TrackValueKind.Float3);
        source.TrackTarget.Add("C");
        source.TrackPath.Add("p");
        source.ChannelKeyStart.Add(0);
        source.ChannelKeyCount.Add(99);

        PropertyAnimationClip clip = new PropertyAnimationClip();
        source.FillClip(clip);

        Assert.Single(clip.Tracks);
        Assert.Equal(0, clip.Tracks[0].Channels[0].KeyCount);
    }

    /// An out of range kind byte would make the channel count wrong and desynchronise the cursor
    /// for every LATER track, so it reads as a float instead.
    [Fact]
    public void AnUnknownKindReadsAsASingleChannel()
    {
        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        source.TrackKind.Add(200);
        source.TrackKind.Add((byte)TrackValueKind.Float);
        source.TrackTarget.Add("A");
        source.TrackTarget.Add("B");
        source.TrackPath.Add("a");
        source.TrackPath.Add("b");

        source.ChannelKeyStart.Add(0);
        source.ChannelKeyCount.Add(1);
        source.ChannelKeyStart.Add(1);
        source.ChannelKeyCount.Add(1);
        source.KeyTime.Add(0.0f);
        source.KeyValue.Add(1.0f);
        source.KeyTime.Add(0.0f);
        source.KeyValue.Add(2.0f);

        PropertyAnimationClip clip = new PropertyAnimationClip();
        source.FillClip(clip);

        Assert.Equal(2, clip.Tracks.Count);
        Assert.Equal(TrackValueKind.Float, clip.Tracks[0].Kind);

        // The SECOND track still got its own key, the cursor having stayed in step.
        Assert.True(Near(clip.Tracks[0].Sample(0.0f).Scalar, 1.0f));
        Assert.True(Near(clip.Tracks[1].Sample(0.0f).Scalar, 2.0f));
    }

    /// A rotation track's keys are only read for a rotation track, so a stray run against a
    /// scalar one is ignored rather than mixed in.
    [Fact]
    public void RotationKeysAreOnlyReadForARotationTrack()
    {
        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        source.TrackKind.Add((byte)TrackValueKind.Float);
        source.TrackTarget.Add("C");
        source.TrackPath.Add("p");
        source.ChannelKeyStart.Add(0);
        source.ChannelKeyCount.Add(0);
        source.TrackQuatStart.Add(0);
        source.TrackQuatCount.Add(1);
        source.QuatTime.Add(0.0f);
        source.QuatValue.Add(new Float4(0, 1, 0, 0));

        PropertyAnimationClip clip = new PropertyAnimationClip();
        source.FillClip(clip);

        Assert.Single(clip.Tracks);
        Assert.Empty(clip.Tracks[0].QuatKeys);
    }

    /// Filling REPLACES what the clip held, rather than appending to it.
    [Fact]
    public void FillingReplacesTheClipsTracks()
    {
        PropertyAnimationClip original = ClipFixture.Make();

        PropertyAnimationClipSource source = new PropertyAnimationClipSource();
        PropertyAnimationClipSource.FromClip(original, source);

        PropertyAnimationClip clip = new PropertyAnimationClip();
        source.FillClip(clip);
        source.FillClip(clip);

        Assert.Equal(3, clip.Tracks.Count);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
