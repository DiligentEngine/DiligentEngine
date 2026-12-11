using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Models;

/// One animated property of one bone, as a list of keyframes plus how to read between them.
public sealed class AnimationChannel
{
    private readonly List<AnimationKeyframe> m_keyframes = [];

    /// The bone this channel drives.
    public int TargetBone;

    public AnimationPath Path = AnimationPath.Translation;
    public AnimationInterpolation Interpolation = AnimationInterpolation.Linear;

    /// MUTABLE, as the Beef's was: an import frame scales and turns a root channel's keys in
    /// place, and a root motion bake rewrites them.
    public Span<AnimationKeyframe> Keyframes => CollectionsMarshal.AsSpan(m_keyframes);

    public int KeyframeCount => m_keyframes.Count;

    public void AddKeyframe(float time, Float4 value) =>
        m_keyframes.Add(new AnimationKeyframe(time, value));

    /// A cubic spline keyframe with its tangents.
    public void AddKeyframe(float time, Float4 value, Float4 inTangent, Float4 outTangent) =>
        m_keyframes.Add(new AnimationKeyframe(time, value, inTangent, outTangent));

    /// The value at a time, clamped to the channel's own range at both ends.
    ///
    /// Clamped rather than extrapolated: a clip sampled past its end should hold its last pose,
    /// not carry on rotating.
    public Float4 Sample(float time)
    {
        if (m_keyframes.Count == 0)
        {
            return Float4.Zero;
        }

        if (m_keyframes.Count == 1)
        {
            return m_keyframes[0].Value;
        }

        if (time <= m_keyframes[0].Time)
        {
            return m_keyframes[0].Value;
        }

        if (time >= m_keyframes[m_keyframes.Count - 1].Time)
        {
            return m_keyframes[m_keyframes.Count - 1].Value;
        }

        int index = 0;
        while ((index < m_keyframes.Count - 1) && (m_keyframes[index + 1].Time < time))
        {
            index++;
        }

        AnimationKeyframe first = m_keyframes[index];
        AnimationKeyframe second = m_keyframes[index + 1];
        float t = (time - first.Time) / (second.Time - first.Time);

        switch (Interpolation)
        {
            case AnimationInterpolation.Step:
                return first.Value;

            case AnimationInterpolation.CubicSpline:
            {
                // glTF's Hermite: the tangents are per second, so scaled by the keys' gap; a
                // rotation is the same blend of its components, normalized.
                float dt = second.Time - first.Time;
                float t2 = t * t;
                float t3 = t2 * t;
                Float4 v = (first.Value * ((2.0f * t3) - (3.0f * t2) + 1.0f))
                    + (first.OutTangent * (dt * (t3 - (2.0f * t2) + t)))
                    + (second.Value * ((-2.0f * t3) + (3.0f * t2)))
                    + (second.InTangent * (dt * (t3 - t2)));
                if (Path == AnimationPath.Rotation)
                {
                    Quaternion q = Normalized(new Quaternion(v.X, v.Y, v.Z, v.W));
                    return new Float4(q.X, q.Y, q.Z, q.W);
                }

                return v;
            }

            case AnimationInterpolation.Linear:
            default:
                // A rotation is a quaternion, and interpolating its four numbers separately does
                // not produce a rotation: the result is off the unit sphere and the pose shears.
                // Slerp is what keeps it a rotation.
                if (Path == AnimationPath.Rotation)
                {
                    Quaternion a = new Quaternion(first.Value.X, first.Value.Y, first.Value.Z,
                        first.Value.W);
                    Quaternion b = new Quaternion(second.Value.X, second.Value.Y, second.Value.Z,
                        second.Value.W);
                    Quaternion result = Slerp(a, b, t);
                    return new Float4(result.X, result.Y, result.Z, result.W);
                }

                return Lerp4(first.Value, second.Value, t);
        }
    }

    private static Float4 Lerp4(Float4 a, Float4 b, float t) => a + ((b - a) * t);
}
