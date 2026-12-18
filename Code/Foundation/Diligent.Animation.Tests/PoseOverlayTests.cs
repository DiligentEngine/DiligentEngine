using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// PoseOverlay on the players: a one-shot blends in over the clip's pose, plays once whatever its
/// own looping, blends out and says it ended; it plays its loops, or until stopped; a stop blends
/// it out; a crossfade eases from the old clip's pose into the new.
///
/// The graph player's own case lands with the graph layer.
public class PoseOverlayTests
{
    [Fact]
    public void AOneShotBlendsInPlaysOnceThoughItLoopsBlendsOutAndEnds()
    {
        Skeleton skeleton = OneBone();
        AnimationClip stand = Holding("Stand", 1.0f, true, 0.0f);

        // A looping clip: the one-shot still plays it once.
        AnimationClip hop = Holding("Hop", 1.0f, true, 1.0f);
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(stand);
        player.Overlay.PlayOneShot(hop, new OneShotSettings(1.0f, 0.2f, 0.2f, 0));
        Assert.True(player.Overlay.IsPlayingOneShot);

        Assert.Equal(0, Run(player, 0.1f));

        // Halfway in.
        Near(0.5f, Height(player), 0.06f);
        Assert.Equal(0, Run(player, 0.4f));

        // In full.
        Near(1.0f, Height(player));
        Assert.Equal(0, Run(player, 0.4f));

        // On its way out.
        Assert.True(Height(player) < 0.6f);

        // Ended once.
        Assert.Equal(1, Run(player, 0.2f));
        Assert.False(player.Overlay.IsPlayingOneShot);

        // The clip's own pose again, and the clip played on underneath.
        Near(0.0f, Height(player));
        Assert.Equal(PlaybackState.Playing, player.State);
        Assert.Equal(0, Run(player, 1.0f));
    }

    [Fact]
    public void AOneShotPlaysItsLoopsOrUntilStoppedAndAStopBlendsItOut()
    {
        Skeleton skeleton = OneBone();
        AnimationClip stand = Holding("Stand", 1.0f, true, 0.0f);
        AnimationClip wave = Holding("Wave", 0.5f, false, 1.0f);
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(stand);

        // Once more after the first: two plays, a second in all.
        player.Overlay.PlayOneShot(wave, new OneShotSettings(1.0f, 0.0f, 0.0f, 1));
        Assert.Equal(0, Run(player, 0.9f));
        Near(1.0f, Height(player));
        Assert.Equal(1, Run(player, 0.2f));

        // Until stopped: still playing long after its length; a stop takes it out over 0.2 s.
        player.Overlay.PlayOneShot(wave, new OneShotSettings(1.0f, 0.0f, 0.0f, -1));
        Assert.Equal(0, Run(player, 3.0f));
        Assert.True(player.Overlay.IsPlayingOneShot);
        player.Overlay.StopOneShot(0.2f);
        Assert.Equal(0, Run(player, 0.1f));
        Near(0.5f, Height(player), 0.06f);
        Assert.Equal(1, Run(player, 0.15f));
        Near(0.0f, Height(player));

        // A stop with no blend ends it at once.
        player.Overlay.PlayOneShot(wave, new OneShotSettings(1.0f, 0.0f, 0.0f, -1));
        Assert.Equal(0, Run(player, 0.1f));
        player.Overlay.StopOneShot(0.0f);
        Assert.Equal(1, Run(player, 0.01f));
    }

    /// A one-shot fires its clip's events through the player's handler as it passes them, each
    /// play's, its first event included, and none past its last play; a stopping one fires none.
    [Fact]
    public void AOneShotFiresItsClipsEventsEachPlay()
    {
        Skeleton skeleton = OneBone();
        AnimationClip stand = Holding("Stand", 1.0f, true, 0.0f);
        stand.AddEvent(0.7f, "Step");
        AnimationClip slash = Holding("Slash", 0.5f, false, 1.0f);
        slash.AddEvent(0.0f, "Swing");
        slash.AddEvent(0.25f, "Hit");
        AnimationPlayer player = new AnimationPlayer(skeleton);
        List<string> heard = [];
        player.SetEventHandler((name, time) => heard.Add(name));
        player.Play(stand);
        player.Update(0.01f);

        // Twice: the second play's swing fires as it starts, the first play's never (it is the
        // starting time, as a clip's).
        player.Overlay.PlayOneShot(slash, new OneShotSettings(1.0f, 0.0f, 0.0f, 1));
        _ = Run(player, 1.2f);
        Assert.Equal(["Hit", "Swing", "Step", "Hit"], heard);

        // Stopped before its hit: no hit.
        heard.Clear();
        player.Overlay.PlayOneShot(slash, new OneShotSettings(1.0f, 0.0f, 0.0f, 0));
        _ = Run(player, 0.1f);
        player.Overlay.StopOneShot(0.3f);
        _ = Run(player, 0.4f);
        Assert.DoesNotContain("Hit", heard);
    }

    [Fact]
    public void ACrossfadeEasesFromTheOldClipsPoseIntoTheNewOne()
    {
        Skeleton skeleton = OneBone();
        AnimationClip high = Holding("High", 1.0f, true, 1.0f);
        AnimationClip low = Holding("Low", 1.0f, true, 0.0f);
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(high);
        _ = Run(player, 0.1f);
        Near(1.0f, Height(player));

        player.CrossFadeTo(low, 0.5f);

        // A fade is no one-shot: nothing ends.
        Assert.Equal(0, Run(player, 0.25f));
        Near(0.5f, Height(player), 0.06f);
        _ = Run(player, 0.3f);
        Near(0.0f, Height(player));
        Assert.Same(low, player.CurrentClip);

        // No fade time: a plain switch.
        player.CrossFadeTo(high, 0.0f);
        _ = Run(player, 0.01f);
        Near(1.0f, Height(player));
    }

    [Fact]
    public void ADrivenOneShotShowsTheTimeAndWeightItsDriverSetsAndUpdateLeavesIt()
    {
        Skeleton skeleton = OneBone();
        AnimationClip stand = Holding("Stand", 1.0f, true, 0.0f);

        // The bone climbs from 0 to 2 over the second.
        AnimationClip rise = new AnimationClip("Rise", 1.0f, false);
        rise.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 0, 0));
        rise.GetOrCreatePositionTrack(0).AddKeyframe(1.0f, new Float3(0, 2, 0));
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(stand);

        player.Overlay.DriveOneShot(rise, 0.5f, 1.0f);
        Assert.True(player.Overlay.IsDriven);
        Assert.Equal(0, Run(player, 0.3f));

        // Still at 0.5 s: Update did not move it.
        Near(1.0f, Height(player));

        // A seek back, half shown.
        player.Overlay.DriveOneShot(rise, 0.25f, 0.5f);
        _ = Run(player, 0.01f);
        Near(0.25f, Height(player));

        // A stop blends it out from there on its own, and it ends.
        player.Overlay.DriveOneShot(rise, 0.5f, 1.0f);
        player.Overlay.StopOneShot(0.2f);
        Assert.False(player.Overlay.IsDriven);
        Assert.Equal(1, Run(player, 0.3f));
        Assert.False(player.Overlay.IsPlayingOneShot);
        Near(0.0f, Height(player));
    }

    private static Skeleton OneBone()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        skeleton.ComputeInverseBindPoses();
        return skeleton;
    }

    /// A clip that holds the bone at height y for its whole duration.
    private static AnimationClip Holding(string name, float duration, bool looping, float y)
    {
        AnimationClip clip = new AnimationClip(name, duration, looping);
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, y, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(duration, new Float3(0, y, 0));
        return clip;
    }

    /// The bone's height as the player last showed it.
    private static float Height(AnimationPlayer player)
    {
        // Evaluates.
        _ = player.GetSkinningMatrices();
        return player.GetFinalPoses()[0].Position.Y;
    }

    /// Runs the player `seconds` in 1/100 s steps; how many one-shots ended meanwhile.
    private static int Run(AnimationPlayer player, float seconds)
    {
        int ended = 0;
        for (float t = 0.0f; t < (seconds - 1.0e-4f); t += 0.01f)
        {
            player.Update(0.01f);
            if (player.ConsumeOneShotEnded())
            {
                ended++;
            }
        }

        return ended;
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");
}
