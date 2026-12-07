using Diligent.Core;
using Xunit;

namespace Diligent.Animation.Tests;

/// Root motion deltas from the single clip player: a looping clip's frames sum to its travel with
/// nothing lost at the wrap, whole loops in one step and backward steps included; a turn
/// accumulates and the travel after it goes the new way.
///
/// The three cases over a graph (a blend tree's mean speed, a crossfade without a step, only the
/// base layer moving) land with the graph layer.
public class RootMotionTests
{
    [Fact]
    public void ALoopsFramesSumToItsTravelNothingLostAtTheWrap()
    {
        AnimationClip walk = Walker("walk", 2.0f);
        Skeleton skeleton = OneBone();
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(walk);

        RootMotionDelta total = default;

        // 3 s at 25 Hz: three loops, wrapping mid frame.
        for (int frame = 0; frame < 75; frame++)
        {
            player.Update(0.04f);
            total = RootMotion.Compose(total, player.ConsumeRootMotion());
        }

        Near(6.0f, total.Translation.Z, 1e-4f);
        Assert.True(System.Math.Abs(total.Translation.X) < 1e-5f);

        // Read: reset.
        Assert.True(player.ConsumeRootMotion().IsZero);

        // One step of two and a half loops counts every loop.
        AnimationPlayer far = new AnimationPlayer(skeleton);
        far.Play(walk);
        far.Update(0.3f);
        _ = far.ConsumeRootMotion();
        far.Update(2.5f);
        Near(5.0f, far.ConsumeRootMotion().Translation.Z, 1e-4f);

        // Played backwards it walks back.
        AnimationPlayer back = new AnimationPlayer(skeleton);
        back.Play(walk);
        back.Speed = -1.0f;
        back.Update(1.5f);
        Near(-3.0f, back.ConsumeRootMotion().Translation.Z, 1e-4f);

        // A clip that does not loop stops at its end.
        AnimationClip once = Walker("once", 2.0f, 1.0f, 0.0f, false);
        AnimationPlayer stop = new AnimationPlayer(skeleton);
        stop.Play(once);
        stop.Update(0.75f);
        stop.Update(0.75f);
        Near(2.0f, stop.ConsumeRootMotion().Translation.Z, 1e-4f);
    }

    /// A quarter turn while walking 2 m, per loop: four loops come round, the walk drawing a
    /// closed path back near its start rather than a straight 8 m line.
    [Fact]
    public void ATurnAccumulatesAndTheTravelAfterItGoesTheNewWay()
    {
        AnimationClip arc = Walker("arc", 2.0f, 1.0f, Core.Math.HalfPi);
        Skeleton skeleton = OneBone();
        AnimationPlayer player = new AnimationPlayer(skeleton);
        player.Play(arc);

        RootMotionDelta total = default;
        for (int frame = 0; frame < 120; frame++)
        {
            player.Update(1.0f / 30.0f);
            total = RootMotion.Compose(total, player.ConsumeRootMotion());
        }

        Near(4.0f * Core.Math.HalfPi, total.Yaw, 1e-3f);

        // Round the square, back where it began.
        Assert.True(Core.Math.Length(total.Translation) < 0.1f);

        // One loop on its own: a quarter turn, and its travel in the frame it started facing.
        RootMotionDelta one = RootMotion.ClipRootMotion(arc, 0.0f, 1.0f, true);
        Near(Core.Math.HalfPi, one.Yaw, 1e-4f);
        Near(2.0f, one.Translation.Z, 1e-3f);
    }

    /// A clip whose root walks `metres` along +Z over `seconds` (and turns `turn` radians), as the
    /// cook bakes it, with a track so a graph state has a pose to sample.
    internal static AnimationClip Walker(string name, float metres, float seconds = 1.0f,
        float turn = 0.0f, bool loop = true)
    {
        AnimationClip clip = new AnimationClip(name)
        {
            Duration = seconds,
            IsLooping = loop,
        };

        clip.RootMotion.Horizontal = true;
        clip.RootMotion.Yaw = turn != 0.0f;
        for (int i = 0; i <= 30; i++)
        {
            float t = i / 30.0f;
            clip.RootMotion.Times.Add(t * seconds);
            clip.RootMotion.Positions.Add(new Float3(0, 0, metres * t));
            clip.RootMotion.Yaws.Add(turn * t);
        }

        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, 1, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(seconds, new Float3(0, 1, 0));
        return clip;
    }

    internal static Skeleton OneBone()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        return skeleton;
    }

    /// Relative, as the Beef's was: a tolerance proportional to the magnitude, with a floor so a
    /// comparison against nought still works.
    private static void Near(float expected, float actual, float relative)
    {
        float tolerance = float.Max(
            relative * float.Max(System.Math.Abs(expected), System.Math.Abs(actual)), 1e-5f);
        Assert.True(System.Math.Abs(expected - actual) <= tolerance,
            $"expected {expected}, got {actual}");
    }
}
