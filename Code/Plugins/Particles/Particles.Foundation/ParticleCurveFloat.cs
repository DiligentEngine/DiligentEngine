using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace Particles;

/// A scalar curve over normalised lifetime: Core's CurveKeys, sampled by EvaluateCurve, so a
/// key can be constant, linear or cubic and keeps a tangent mode.
///
/// NOT ACTIVE with no keys, which is what gates the behaviours that read one: an unset curve
/// is a behaviour that does nothing rather than a behaviour that drives everything to zero.
///
/// THE KEYS ARE AN INLINE ARRAY (`Buffer8&lt;CurveKey&gt;`), where the Beef wrote a fixed sized array
/// field: the curve stays a value, as the comment on ParticleCurve says it must, and the keys
/// travel as a span rather than through a pointer to the field.
[Reflect]
public struct ParticleCurveFloat
{
    public Buffer8<CurveKey> Keys;
    public int KeyCount;

    public ParticleCurveFloat()
    {
    }

    public bool IsActive => KeyCount > 0;

    public static ParticleCurveFloat Constant(float value)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, value);
        return curve;
    }

    /// Straight from one to the other.
    public static ParticleCurveFloat Linear(float from, float to)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, from, 0.0f, 0.0f, CurveKeyInterpolation.Linear);
        _ = curve.AddKey(1.0f, to, 0.0f, 0.0f, CurveKeyInterpolation.Linear);
        return curve;
    }

    /// From one to the other, easing out of the first and into the second: flat at both ends,
    /// a smoothstep.
    public static ParticleCurveFloat Ease(float from, float to)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, from, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(1.0f, to, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        return curve;
    }

    /// Slow out of the first, fast into the second.
    public static ParticleCurveFloat EaseIn(float from, float to)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, from, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(1.0f, to, 2.0f * (to - from), 0.0f);
        return curve;
    }

    /// Fast out of the first, slow into the second.
    public static ParticleCurveFloat EaseOut(float from, float to)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, from, 0.0f, 2.0f * (to - from));
        _ = curve.AddKey(1.0f, to, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        return curve;
    }

    /// Holds, then eases to nothing over the tail. The shape almost every fade wants.
    public static ParticleCurveFloat FadeOut(float value, float fadeStart = 0.75f)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, value, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(fadeStart, value, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(1.0f, 0.0f, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        return curve;
    }

    /// Eases up to a peak and back down to nothing, which is what a puff of smoke does.
    public static ParticleCurveFloat PeakAt(float peakValue, float peakTime = 0.3f)
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        _ = curve.AddKey(0.0f, 0.0f, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(peakTime, peakValue, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        _ = curve.AddKey(1.0f, 0.0f, 0.0f, 0.0f, CurveKeyInterpolation.Cubic,
            CurveTangentMode.Flat);
        return curve;
    }

    /// CLAMPED at both ends, as EvaluateCurve is: a lifetime outside the authored range holds
    /// rather than extrapolating off the curve.
    public float Evaluate(float t)
    {
        Buffer8<CurveKey> keys = Keys;
        return EvaluateCurve(((ReadOnlySpan<CurveKey>)keys)[..Clamp(KeyCount, 0,
            ParticleCurve.MaxKeys)], t);
    }

    /// A sorted insert. Refused once full, which is the fixed cap being a cap rather than an
    /// error: an editor stops offering a ninth key.
    public bool AddKey(CurveKey key)
    {
        if (KeyCount >= ParticleCurve.MaxKeys)
        {
            return false;
        }

        int index = KeyCount;
        while ((index > 0) && (Keys[index - 1].Time > key.Time))
        {
            Keys[index] = Keys[index - 1];
            index--;
        }

        Keys[index] = key;
        KeyCount++;
        return true;
    }

    /// A key as the particles' curves always made one: cubic, its tangents as given (flat by
    /// default, so a run of them eases from key to key); another interpolation when asked.
    public bool AddKey(float time, float value, float tangentIn = 0.0f, float tangentOut = 0.0f,
        CurveKeyInterpolation interpolation = CurveKeyInterpolation.Cubic,
        CurveTangentMode mode = CurveTangentMode.Broken)
    {
        CurveKey key = new CurveKey(time, value, interpolation, tangentIn, tangentOut)
        {
            TangentMode = mode,
        };

        return AddKey(key);
    }

    /// In an object of its own, so two curves of one module keep apart, and COUNT BOUND: only
    /// the live keys are written, each in an object, and a record claiming more than the cap
    /// is clamped rather than allowed to run off the fixed array.
    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();
        SerializeValue(ar, "keyCount", ref KeyCount);
        KeyCount = Clamp(KeyCount, 0, ParticleCurve.MaxKeys);
        for (int i = 0; i < KeyCount; i++)
        {
            ar.Key("key");
            ar.BeginObject();
            SerializeValue(ar, "time", ref Keys[i].Time);
            SerializeValue(ar, "value", ref Keys[i].Value);
            SerializeValue(ar, "tangentIn", ref Keys[i].TangentIn);
            SerializeValue(ar, "tangentOut", ref Keys[i].TangentOut);
            SerializeValue(ar, "interpolation", ref Keys[i].Interpolation);
            SerializeValue(ar, "tangentMode", ref Keys[i].TangentMode);
            ar.EndObject();
        }

        ar.EndObject();
    }
}
