using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Core;

/// An ordered scalar curve.
///
/// Keys are kept sorted by time, since AddKey inserts in order. Evaluate clamps to the end values
/// outside the key range: loop and pingpong wrapping is the clip's job, not the curve's.
public sealed class Curve
{
    private readonly List<CurveKey> m_keys = [];

    public int KeyCount => m_keys.Count;

    public List<CurveKey> Keys => m_keys;

    public bool IsEmpty => m_keys.Count == 0;

    /// The curve's time span: the last key's time, or zero when empty. A normalized clip is
    /// expected to have its first key at t = 0, but that is a convention rather than something
    /// enforced here.
    public float Duration => m_keys.Count == 0 ? 0.0f : m_keys[m_keys.Count - 1].Time;

    /// Inserts a key, keeping the list sorted by time. Stable for equal times: the new key lands
    /// after existing keys at the same time.
    public void AddKey(CurveKey key)
    {
        int i = m_keys.Count;
        while ((i > 0) && (m_keys[i - 1].Time > key.Time))
        {
            i--;
        }

        m_keys.Insert(i, key);
    }

    public void Clear() => m_keys.Clear();

    /// Samples the curve: EvaluateCurve over its keys.
    ///
    /// CollectionsMarshal.AsSpan is how a List reaches a span-taking function without copying,
    /// which is what the Beef got by passing the List straight in.
    public float Evaluate(float time) =>
        Math.EvaluateCurve(CollectionsMarshal.AsSpan(m_keys), time);

    /// Sets its keys' tangents by their modes. The span is writable, so this edits the list in
    /// place as the Beef did.
    public void ApplyTangentModes() =>
        Math.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(m_keys));
}

/// The curve evaluation, which the Beef wrote as a namespace-scope static block.
///
/// EvaluateCurve is the engine's ONE cubic Hermite over keys: Curve samples with it, the
/// particles' fixed curves do, and an editor draws with it, so what is edited is what plays. A
/// key's tangent mode says how its tangents are kept (ApplyCurveTangentModes sets them), so an
/// editor and an importer agree.
public static partial class Math
{
    /// Cubic Hermite basis: p0 at t = 0, p1 at t = 1, with m0 and m1 the endpoint tangents,
    /// already scaled.
    public static float HermiteBasis(float p0, float m0, float p1, float m1, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return (((2.0f * t3) - (3.0f * t2) + 1.0f) * p0)
            + ((t3 - (2.0f * t2) + t) * m0)
            + (((-2.0f * t3) + (3.0f * t2)) * p1)
            + ((t3 - t2) * m1);
    }

    /// Samples keys sorted by time. None gives zero, one gives its value, and outside the keys the
    /// nearest end value. Between two keys the LEFT key's interpolation drives the segment;
    /// coincident keys jump to the later value.
    public static float EvaluateCurve(ReadOnlySpan<CurveKey> keys, float time)
    {
        int count = keys.Length;
        if (count == 0)
        {
            return 0.0f;
        }

        if ((count == 1) || (time <= keys[0].Time))
        {
            return keys[0].Value;
        }

        if (time >= keys[count - 1].Time)
        {
            return keys[count - 1].Value;
        }

        // Find the segment containing time. A linear scan, since key counts are small.
        int i = 0;
        while ((i + 1 < count) && (keys[i + 1].Time <= time))
        {
            i++;
        }

        CurveKey a = keys[i];
        CurveKey b = keys[i + 1];

        float segment = b.Time - a.Time;
        if (segment <= 1e-6f)
        {
            return b.Value;
        }

        float localT = (time - a.Time) / segment;

        switch (a.Interpolation)
        {
            case CurveKeyInterpolation.Constant:
                return a.Value;
            case CurveKeyInterpolation.Linear:
                return a.Value + ((b.Value - a.Value) * localT);
            default:
                // Tangents are slopes, scaled by the segment length into the [0,1] basis.
                return HermiteBasis(
                    a.Value, a.TangentOut * segment, b.Value, b.TangentIn * segment, localT);
        }
    }

    /// Sets each key's tangents by its mode: Auto from its neighbours, Smooth in from out, Flat to
    /// zero; Broken keys are left as they are. Keys sorted by time.
    public static void ApplyCurveTangentModes(Span<CurveKey> keys)
    {
        int count = keys.Length;
        for (int i = 0; i < count; i++)
        {
            ref CurveKey key = ref keys[i];
            switch (key.TangentMode)
            {
                case CurveTangentMode.Broken:
                    break;
                case CurveTangentMode.Flat:
                    key.TangentIn = 0.0f;
                    key.TangentOut = 0.0f;
                    break;
                case CurveTangentMode.Smooth:
                    key.TangentIn = key.TangentOut;
                    break;
                default:
                    {
                        CurveKey before = keys[(i > 0) ? i - 1 : i];
                        CurveKey after = keys[(i + 1 < count) ? i + 1 : i];
                        float span = after.Time - before.Time;
                        float slope = (span > 1e-6f)
                            ? (after.Value - before.Value) / span
                            : 0.0f;
                        key.TangentIn = slope;
                        key.TangentOut = slope;
                        break;
                    }
            }
        }
    }
}
