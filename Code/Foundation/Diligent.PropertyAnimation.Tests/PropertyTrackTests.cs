using Diligent.Core;
using Xunit;

namespace Diligent.PropertyAnimation.Tests;

/// Sampling the tracks.
public class PropertyTrackTests
{
    [Fact]
    public void AScalarTrackSamplesItsOneChannel()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Float,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));

        Assert.True(Near(track.Sample(0.0f).Scalar, 0.0f));
        Assert.True(Near(track.Sample(0.5f).Scalar, 5.0f));
        Assert.True(Near(track.Sample(1.0f).Scalar, 10.0f));
        Assert.True(Near(track.Duration, 1.0f));
    }

    [Fact]
    public void AVectorTrackSamplesEachChannelSeparately()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(2.0f, 20.0f));

        // One key alone holds its value throughout.
        track.Channels[1].AddKey(new CurveKey(0.0f, 5.0f));
        track.Channels[2].AddKey(new CurveKey(0.0f, -1.0f));
        track.Channels[2].AddKey(new CurveKey(2.0f, 1.0f));

        Float3 value = track.Sample(1.0f).Vector;
        Assert.True(Near(value.X, 10.0f));
        Assert.True(Near(value.Y, 5.0f));
        Assert.True(Near(value.Z, 0.0f));
        Assert.True(Near(track.Duration, 2.0f));
    }

    [Fact]
    public void AColourTrackSamplesAllFourChannels()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Color,
        };
        for (int c = 0; c < 4; c++)
        {
            track.Channels[c].AddKey(new CurveKey(0.0f, 0.0f));
            track.Channels[c].AddKey(new CurveKey(1.0f, (c + 1) * 0.25f));
        }

        Color value = track.Sample(1.0f).Color;
        Assert.True(Near(value.R, 0.25f));
        Assert.True(Near(value.G, 0.50f));
        Assert.True(Near(value.B, 0.75f));
        Assert.True(Near(value.A, 1.00f));
    }

    /// The rotation is interpolated along the SHORTER arc, not per component: interpolating the
    /// components independently does not describe a rotation between two orientations.
    [Fact]
    public void ARotationTrackInterpolatesBetweenItsKeys()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Quat,
        };
        track.QuatKeys.Add(new QuatKey(0.0f, Quaternion.Identity));
        Quaternion quarterTurn = Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f),
            1.57079633f);
        track.QuatKeys.Add(new QuatKey(1.0f, quarterTurn));

        Quaternion start = track.Sample(0.0f).Rotation;
        Assert.True(Near(start.W, 1.0f));

        Quaternion middle = track.Sample(0.5f).Rotation;
        Assert.True(middle.Y > 0.0f);

        // Between the two, rather than at either end.
        Assert.True(middle.Y < quarterTurn.Y);
        Assert.True(middle.W < 1.0f);
        Assert.True(Near(track.Duration, 1.0f));
    }

    [Fact]
    public void ARotationTrackClampsToItsEnds()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Quat,
        };
        Quaternion quarterTurn = Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f),
            1.57079633f);
        track.QuatKeys.Add(new QuatKey(1.0f, Quaternion.Identity));
        track.QuatKeys.Add(new QuatKey(2.0f, quarterTurn));

        Assert.True(Near(track.Sample(-5.0f).Rotation.W, 1.0f));
        Assert.True(Near(track.Sample(99.0f).Rotation.Y, quarterTurn.Y));
    }

    [Fact]
    public void ARotationTrackWithNoKeysIsTheIdentity()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Quat,
        };
        Assert.Equal(Quaternion.Identity, track.SampleQuat(0.5f));
        Assert.Equal(0.0f, track.Duration);
    }

    /// An EMPTY CHANNEL does not drive its component: without this, an entity animated only in one
    /// axis would be teleported to nought in the other two.
    [Fact]
    public void AnEmptyChannelKeepsTheCurrentValue()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));

        PropertyValue merged = track.SampleMerged(0.5f,
            PropertyValue.FromFloat3(new Float3(5.0f, 6.0f, 7.0f)));
        Assert.True(Near(merged.Vector.X, 5.0f));
        Assert.True(Near(merged.Vector.Y, 6.0f));
        Assert.True(Near(merged.Vector.Z, 7.0f));
    }

    [Fact]
    public void ATrackWithEveryChannelEmptyWritesNothingNew()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Float3,
        };

        PropertyValue merged = track.SampleMerged(0.5f,
            PropertyValue.FromFloat3(new Float3(1.0f, 2.0f, 3.0f)));
        Assert.True(Near(merged.Vector.X, 1.0f));
        Assert.True(Near(merged.Vector.Y, 2.0f));
        Assert.True(Near(merged.Vector.Z, 3.0f));
    }

    /// A target that could not be read at all leaves the empty channels at nought, there being no
    /// live value to keep.
    [Fact]
    public void AnUnreadableTargetFallsBackToNought()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Float3,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 10.0f));

        PropertyValue merged = track.SampleMerged(1.0f, PropertyValue.Empty);
        Assert.True(Near(merged.Vector.X, 10.0f));
        Assert.True(Near(merged.Vector.Y, 0.0f));
        Assert.True(Near(merged.Vector.Z, 0.0f));
    }

    [Fact]
    public void AMergedRotationWithNoKeysKeepsTheCurrentOne()
    {
        PropertyTrack track = new PropertyTrack
        {
            Kind = TrackValueKind.Quat,
        };

        PropertyValue current = PropertyValue.FromQuaternion(
            Quaternion.FromAxisAngle(new Float3(1.0f, 0.0f, 0.0f), 0.5f));
        PropertyValue merged = track.SampleMerged(0.5f, current);
        Assert.True(Near(merged.Rotation.X, current.Rotation.X));
        Assert.True(Near(merged.Rotation.W, current.Rotation.W));
    }

    [Fact]
    public void AKindKnowsHowManyChannelsItDrives()
    {
        Assert.Equal(1u, TrackValueKind.Float.ChannelCount());
        Assert.Equal(3u, TrackValueKind.Float3.ChannelCount());
        Assert.Equal(4u, TrackValueKind.Color.ChannelCount());

        // A rotation uses its own keys rather than curves.
        Assert.Equal(0u, TrackValueKind.Quat.ChannelCount());
    }

    [Fact]
    public void AClipIsAsLongAsItsLongestTrack()
    {
        PropertyAnimationClip clip = new PropertyAnimationClip();

        PropertyTrack first = new PropertyTrack
        {
            Kind = TrackValueKind.Float,
        };
        first.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        first.Channels[0].AddKey(new CurveKey(1.5f, 1.0f));
        clip.Tracks.Add(first);

        PropertyTrack second = new PropertyTrack
        {
            Kind = TrackValueKind.Float,
        };
        second.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        second.Channels[0].AddKey(new CurveKey(3.0f, 1.0f));
        clip.Tracks.Add(second);

        Assert.True(Near(clip.ComputeDuration(), 3.0f));
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
