using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// Single clip playback: the clock, the looping, the events, and the matrices.
public class AnimationPlayerTests
{
    [Fact]
    public void AnEventFiresWhenTheClockCrossesIt()
    {
        Skeleton skeleton = Flat(2);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        int fireCount = 0;
        player.SetEventHandler((name, time) => fireCount++);

        AnimationClip clip = new AnimationClip("Test", 1.0f);
        clip.AddEvent(0.5f, "Hit");
        player.Play(clip);
        player.Update(0.6f);
        Assert.Equal(1, fireCount);
    }

    [Fact]
    public void TheEventsFireInOrderAcrossUpdates()
    {
        Skeleton skeleton = Flat(2);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        List<string> fired = [];
        player.SetEventHandler((name, time) => fired.Add(name));

        AnimationClip clip = new AnimationClip("Test", 2.0f);
        clip.AddEvent(0.3f, "A");
        clip.AddEvent(0.8f, "B");
        clip.AddEvent(1.5f, "C");
        clip.SortEvents();
        player.Play(clip);

        player.Update(0.5f);
        Assert.Equal(["A"], fired);
        player.Update(0.5f);
        Assert.Equal(["A", "B"], fired);
        player.Update(0.5f);
        Assert.Equal(["A", "B", "C"], fired);
    }

    /// A loop fires its events EVERY time round, and never stops.
    [Fact]
    public void ALoopingClipFiresEachTimeRoundAndWrapsTheClock()
    {
        Skeleton skeleton = Flat(2);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        int fireCount = 0;
        player.SetEventHandler((name, time) => fireCount++);

        AnimationClip clip = new AnimationClip("Test", 1.0f, true);
        clip.AddEvent(0.5f, "Hit");
        player.Play(clip);

        player.Update(0.8f);
        Assert.Equal(1, fireCount);
        player.Update(0.8f);
        Assert.Equal(2, fireCount);

        // Wrapped, and a loop never ends.
        Assert.True(player.CurrentTime < 1.0f);
        Assert.Equal(PlaybackState.Playing, player.State);
    }

    [Fact]
    public void ANonLoopingClipClampsAndStops()
    {
        Skeleton skeleton = Flat(2);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        AnimationClip clip = new AnimationClip("Test", 1.0f, false);
        player.Play(clip);
        player.Update(2.0f);

        Near(1.0f, player.CurrentTime);
        Assert.Equal(PlaybackState.Stopped, player.State);
    }

    /// Setting a handler REPLACES the one before it: a player drives one thing.
    [Fact]
    public void SettingAHandlerReplacesTheOneBeforeIt()
    {
        Skeleton skeleton = Flat(2);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        int first = 0;
        int second = 0;

        AnimationClip clip = new AnimationClip("Test", 1.0f);
        clip.AddEvent(0.5f, "Hit");

        player.SetEventHandler((name, time) => first++);
        player.Play(clip);
        player.Update(0.6f);
        Assert.Equal(1, first);
        Assert.Equal(0, second);

        player.SetEventHandler((name, time) => second++);
        player.Play(clip);
        player.Update(0.6f);

        // The old handler is gone, not merely quiet.
        Assert.Equal(1, first);
        Assert.Equal(1, second);
    }

    /// The whole point: a clip's keyframes become the matrices that get uploaded.
    [Fact]
    public void EvaluatingDrivesTheSkinningMatricesFromTheClip()
    {
        Skeleton skeleton = Flat(1);

        AnimationClip clip = new AnimationClip("move", 1.0f);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(1.0f, new Float3(0, 10, 0));

        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(clip);
        player.SetCurrentTime(1.0f);

        Span<Float4x4> skin = player.GetSkinningMatrices();
        Assert.Equal(1, skin.Length);

        // Ten up from a bind pose that was the identity.
        Near(10.0f, skin[0].M[3][1]);
    }

    /// Stopping puts the poses back to the bind pose and forgets the clip; pausing holds the clock
    /// exactly where it was.
    [Fact]
    public void StoppingResetsAndPausingHolds()
    {
        Skeleton skeleton = Flat(1);

        AnimationClip clip = new AnimationClip("move", 2.0f, true);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 0, 0));
        track.AddKeyframe(2.0f, new Float3(0, 20, 0));

        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(clip);
        player.Update(0.5f);

        player.Pause();
        Assert.Equal(PlaybackState.Paused, player.State);
        float held = player.CurrentTime;
        player.Update(0.5f);

        // A paused clock does not move.
        Near(held, player.CurrentTime);

        player.Resume();
        player.Update(0.5f);
        Assert.True(player.CurrentTime > held);

        player.Stop();
        Assert.Equal(PlaybackState.Stopped, player.State);
        Assert.Equal(0.0f, player.CurrentTime);
        Assert.Null(player.CurrentClip);

        // Back at the bind pose.
        Assert.Equal(new Float3(0, 0, 0), player.GetLocalPoses()[0].Position);
    }

    /// A bone written directly survives evaluation, which is what procedural animation needs; and
    /// a blend lays another clip over the poses already there.
    [Fact]
    public void ABoneCanBeSetDirectlyAndAnotherClipBlendedOver()
    {
        Skeleton skeleton = Flat(1);
        AnimationPlayer player = new AnimationPlayer(skeleton);

        player.SetBonePose(0,
            new BoneTransform(new Float3(0, 4, 0), Quaternion.Identity, new Float3(1, 1, 1)));
        Assert.Equal(new Float3(0, 4, 0), player.GetLocalPoses()[0].Position);

        AnimationClip clip = new AnimationClip("move", 1.0f);
        AnimationTrack<Float3> track = clip.GetOrCreatePositionTrack(0);
        track.AddKeyframe(0.0f, new Float3(0, 8, 0));
        track.AddKeyframe(1.0f, new Float3(0, 8, 0));

        // Halfway between what was there and what the clip says.
        player.BlendAnimation(clip, 0.0f, 0.5f);
        Near(6.0f, player.GetLocalPoses()[0].Position.Y);

        // No weight at all changes nothing.
        player.BlendAnimation(clip, 0.0f, 0.0f);
        Near(6.0f, player.GetLocalPoses()[0].Position.Y);
    }

    /// A skeleton whose bones are all roots at the identity, which is enough for anything that is
    /// about the clock rather than the hierarchy.
    private static Skeleton Flat(int boneCount)
    {
        Skeleton skeleton = new Skeleton(boneCount);
        foreach (Bone bone in skeleton.Bones)
        {
            bone.ParentIndex = -1;
        }

        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");
}
