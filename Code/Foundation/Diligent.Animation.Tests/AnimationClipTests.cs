using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// The clip: its tracks, its events, and when they fire.
public class AnimationClipTests
{
    [Fact]
    public void AnEventCarriesItsTimeAndName()
    {
        AnimationEvent fired = new AnimationEvent(0.5f, "Footstep");
        Assert.Equal(0.5f, fired.Time);
        Assert.Equal("Footstep", fired.Name);
    }

    [Fact]
    public void AddingEventsCountsThem()
    {
        AnimationClip clip = new AnimationClip("Test", 2.0f);
        Assert.Empty(clip.Events);
        clip.AddEvent(0.5f, "Hit");
        Assert.Single(clip.Events);
        clip.AddEvent(1.0f, "Sound");
        Assert.Equal(2, clip.Events.Count);
    }

    [Fact]
    public void TheEventsSortByTime()
    {
        AnimationClip clip = new AnimationClip("Test", 2.0f);
        clip.AddEvent(1.5f, "C");
        clip.AddEvent(0.2f, "A");
        clip.AddEvent(0.8f, "B");
        clip.SortEvents();

        Assert.Equal(0.2f, clip.Events[0].Time);
        Assert.Equal(0.8f, clip.Events[1].Time);
        Assert.Equal(1.5f, clip.Events[2].Time);
        Assert.Equal("A", clip.Events[0].Name);
        Assert.Equal("C", clip.Events[2].Name);
    }

    /// The span is HALF OPEN on the left and closed on the right, so an event exactly on the
    /// previous time does not fire twice across two updates.
    [Fact]
    public void AnEventFiresOnlyWhenTheSpanCrossesIt()
    {
        AnimationClip inside = new AnimationClip("Test", 2.0f);
        inside.AddEvent(0.5f, "Hit");
        int count = 0;
        inside.FireEvents(0.0f, 1.0f, (name, time) => count++);
        Assert.Equal(1, count);

        AnimationClip beyond = new AnimationClip("Test", 2.0f);
        beyond.AddEvent(1.5f, "Hit");
        count = 0;
        beyond.FireEvents(0.0f, 1.0f, (name, time) => count++);
        Assert.Equal(0, count);

        // Exactly on the right hand end, which is inside the span.
        AnimationClip exact = new AnimationClip("Test", 1.0f);
        exact.AddEvent(0.5f, "Exact");
        count = 0;
        exact.FireEvents(0.3f, 0.5f, (name, time) => count++);
        Assert.Equal(1, count);
    }

    [Fact]
    public void TheEventsFireInOrderAndAcrossALoop()
    {
        AnimationClip ordered = new AnimationClip("Test", 2.0f);
        ordered.AddEvent(0.3f, "A");
        ordered.AddEvent(0.7f, "B");
        ordered.AddEvent(1.2f, "C");
        ordered.SortEvents();

        List<string> fired = [];
        ordered.FireEvents(0.0f, 1.5f, (name, time) => fired.Add(name));
        Assert.Equal(["A", "B", "C"], fired);

        // A wrap on a one second loop: the tail past the previous time fires, then the head that
        // was wrapped into. Nothing sits in the tail here, so only the early one fires.
        AnimationClip looping = new AnimationClip("Test", 1.0f, true);
        looping.AddEvent(0.2f, "Early");
        looping.AddEvent(0.8f, "Late");
        looping.SortEvents();

        fired.Clear();
        looping.FireEvents(0.9f, 1.3f, (name, time) => fired.Add(name));
        Assert.Equal(["Early"], fired);

        // Not looping, and run past the end: everything up to the duration fires and nothing
        // wraps.
        AnimationClip once = new AnimationClip("Test", 1.0f, false);
        once.AddEvent(0.8f, "NearEnd");
        once.AddEvent(1.0f, "AtEnd");
        once.SortEvents();

        int count = 0;
        once.FireEvents(0.5f, 1.5f, (name, time) => count++);
        Assert.Equal(2, count);
    }

    /// The duration is the LAST keyframe, and a track for a bone is made once and then answered
    /// again.
    [Fact]
    public void TheDurationComesFromTheLastKeyframe()
    {
        AnimationClip clip = new AnimationClip("Test");
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(1.25f, new Float3(1, 0, 0));

        clip.ComputeDuration();
        Near(1.25f, clip.Duration);

        Assert.Same(track, clip.GetOrCreatePositionTrack(0));
        Assert.Single(clip.PositionTracks);
    }

    /// A binary search over the keyframes, CLAMPED at both ends.
    [Fact]
    public void TheKeyframeLookupClampsAtBothEnds()
    {
        AnimationTrack<Float3> track = new AnimationTrack<Float3>();

        // An empty track has no interval.
        Assert.False(track.FindKeyframes(0.0f).IsValid);

        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        KeyframeLookup single = track.FindKeyframes(5.0f);
        Assert.Equal(0, single.Prev);
        Assert.Equal(0, single.Next);

        track.AddKeyframe(1.0f, new Float3(1, 0, 0));
        track.AddKeyframe(2.0f, new Float3(2, 0, 0));
        track.AddKeyframe(3.0f, new Float3(3, 0, 0));

        KeyframeLookup before = track.FindKeyframes(-1.0f);
        Assert.Equal(0, before.Prev);
        Assert.Equal(0, before.Next);

        KeyframeLookup after = track.FindKeyframes(99.0f);
        Assert.Equal(3, after.Prev);
        Assert.Equal(3, after.Next);

        KeyframeLookup middle = track.FindKeyframes(1.5f);
        Assert.Equal(1, middle.Prev);
        Assert.Equal(2, middle.Next);
        Near(0.5f, middle.T);
    }

    /// The sort is STABLE, so two keys at one time keep the order they were authored in.
    [Fact]
    public void TheKeyframeSortIsStable()
    {
        AnimationTrack<Float3> track = new AnimationTrack<Float3>();
        track.AddKeyframe(1.0f, new Float3(1, 0, 0));
        track.AddKeyframe(0.5f, new Float3(2, 0, 0));
        track.AddKeyframe(1.0f, new Float3(3, 0, 0));
        track.SortKeyframes();

        Assert.Equal(2.0f, track.Keyframes[0].Value.X);

        // Both of these were keyed at one second, in this order.
        Assert.Equal(1.0f, track.Keyframes[1].Value.X);
        Assert.Equal(3.0f, track.Keyframes[2].Value.X);
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");
}
