using System;
using Diligent.Core;

namespace Diligent.Animation;

/// A step of root motion: how far the character moves, in the frame it faces at the step's start
/// (model space when the clip does not extract its turn), and how far it turns about +Y.
public struct RootMotionDelta
{
    public Float3 Translation;

    /// Radians about +Y.
    public float Yaw;

    public RootMotionDelta(Float3 translation, float yaw)
    {
        Translation = translation;
        Yaw = yaw;
    }

    public readonly bool IsZero =>
        (Core.Math.LengthSquared(Translation) == 0.0f) && (Yaw == 0.0f);
}

/// The travel a clip's baked root motion curve carries between two of its times. A delta is
/// expressed in the frame the character faces at its start, so applying deltas one after another
/// (Compose) turns each by the turns before it, the way a character that already turned walks on
/// in its new direction. A step that wraps a looping clip is split at the end, and a step spanning
/// whole loops adds the full loop's delta once per loop: nothing is lost however far one step goes.
public static class RootMotion
{
    /// a, then b: b's translation was measured after a's turn.
    public static RootMotionDelta Compose(RootMotionDelta a, RootMotionDelta b) =>
        new RootMotionDelta(
            a.Translation + Core.Math.RotateVector(
                Quaternion.FromAxisAngle(new Float3(0, 1, 0), a.Yaw), b.Translation),
            a.Yaw + b.Yaw);

    /// Deltas blend as poses do: t of the way from a to b (a crossfade, a blend tree).
    public static RootMotionDelta Blend(RootMotionDelta a, RootMotionDelta b, float t) =>
        new RootMotionDelta(
            a.Translation + ((b.Translation - a.Translation) * t),
            a.Yaw + ((b.Yaw - a.Yaw) * t));

    /// The root motion clip carries from `from` to `to`, seconds, UNWRAPPED: for a looping clip a
    /// time past the end is a later loop (0.9 to 2.1 in a one second clip crosses the end twice),
    /// and a backward step (to below from) runs it in reverse. A clip that does not loop clamps
    /// both times to its length. Zero for a clip with no root motion.
    public static RootMotionDelta ClipRootMotion(AnimationClip clip, float from, float to,
        bool looping)
    {
        ArgumentNullException.ThrowIfNull(clip);

        float duration = clip.Duration;
        if (clip.RootMotion.IsEmpty || (duration <= 0.0f) || (from == to))
        {
            return default;
        }

        if (!looping)
        {
            return Between(clip, Core.Math.Clamp(from, 0.0f, duration),
                Core.Math.Clamp(to, 0.0f, duration));
        }

        float loopFrom = Core.Math.Floor(from / duration);
        float loopTo = Core.Math.Floor(to / duration);
        float inFrom = from - (loopFrom * duration);
        float inTo = to - (loopTo * duration);
        if (loopFrom == loopTo)
        {
            return Between(clip, inFrom, inTo);
        }

        bool forward = to > from;
        float end = forward ? duration : 0.0f;
        float start = forward ? 0.0f : duration;
        RootMotionDelta delta = Between(clip, inFrom, end);
        RootMotionDelta loop = Between(clip, start, end);
        int whole = (int)System.Math.Abs(loopTo - loopFrom) - 1;
        for (int i = 0; i < whole; i++)
        {
            delta = Compose(delta, loop);
        }

        return Compose(delta, Between(clip, start, inTo));
    }

    /// A clip's root motion over normalized, unwrapped times.
    public static RootMotionDelta ClipRootMotionNormalized(AnimationClip? clip, float from,
        float to, bool looping) =>
        (clip != null)
            ? ClipRootMotion(clip, from * clip.Duration, to * clip.Duration, looping)
            : default;

    /// The curve at time, clamped to its ends, linear between its samples.
    private static void At(RootMotionCurve curve, float time, out Float3 outPosition,
        out float outYaw)
    {
        int n = int.Min(curve.Times.Count, int.Min(curve.Positions.Count, curve.Yaws.Count));
        outPosition = default;
        outYaw = 0.0f;
        if (n == 0)
        {
            return;
        }

        if (time <= curve.Times[0])
        {
            outPosition = curve.Positions[0];
            outYaw = curve.Yaws[0];
            return;
        }

        if (time >= curve.Times[n - 1])
        {
            outPosition = curve.Positions[n - 1];
            outYaw = curve.Yaws[n - 1];
            return;
        }

        int lo = 0;
        int hi = n - 1;
        while ((hi - lo) > 1)
        {
            int mid = (lo + hi) / 2;
            if (curve.Times[mid] <= time)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        float span = curve.Times[hi] - curve.Times[lo];
        float t = (span > 0.0f) ? ((time - curve.Times[lo]) / span) : 0.0f;
        outPosition = curve.Positions[lo] + ((curve.Positions[hi] - curve.Positions[lo]) * t);
        outYaw = curve.Yaws[lo] + ((curve.Yaws[hi] - curve.Yaws[lo]) * t);
    }

    /// From `from` to `to`, both within the clip: the extracted parts only, in the facing frame at
    /// `from` (a clip that does not extract its turn moves in model space).
    private static RootMotionDelta Between(AnimationClip clip, float from, float to)
    {
        RootMotionCurve curve = clip.RootMotion;
        At(curve, from, out Float3 aPosition, out float aYaw);
        At(curve, to, out Float3 bPosition, out float bYaw);
        Float3 travel = bPosition - aPosition;
        if (!curve.Horizontal)
        {
            travel.X = 0.0f;
            travel.Z = 0.0f;
        }

        if (!curve.Vertical)
        {
            travel.Y = 0.0f;
        }

        if (!curve.Yaw)
        {
            return new RootMotionDelta(travel, 0.0f);
        }

        // The character already turned by (a's yaw less the clip's first): measure in its frame.
        float turned = aYaw - ((curve.Yaws.Count == 0) ? 0.0f : curve.Yaws[0]);
        return new RootMotionDelta(
            Core.Math.RotateVector(
                Quaternion.FromAxisAngle(new Float3(0, 1, 0), -turned), travel),
            bYaw - aYaw);
    }
}
