using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core;

/// One keyframe.
///
/// TangentIn and TangentOut are slopes in Value units per Time unit, and matter only for Cubic
/// segments: in is arriving at this key from the previous segment, out is leaving toward the next.
/// Constant and Linear ignore them.
public struct CurveKey
{
    public float Time;
    public float Value;
    public float TangentIn;
    public float TangentOut;
    public CurveKeyInterpolation Interpolation;

    /// How the tangents are kept. Broken by default, so a key keeps the tangents it was given.
    public CurveTangentMode TangentMode;

    /// Linear interpolation and Broken tangents, which is what the Beef's field initialisers gave
    /// a default constructed key. A `default(CurveKey)` is NOT the same: Constant is the zero
    /// enumerator of CurveKeyInterpolation, so a zeroed key holds its value instead of lerping.
    /// Broken is zero in CurveTangentMode, so that half does coincide.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveKey()
    {
        Time = 0.0f;
        Value = 0.0f;
        TangentIn = 0.0f;
        TangentOut = 0.0f;
        Interpolation = CurveKeyInterpolation.Linear;
        TangentMode = CurveTangentMode.Broken;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CurveKey(
        float time,
        float value,
        CurveKeyInterpolation interpolation = CurveKeyInterpolation.Linear,
        float tangentIn = 0.0f,
        float tangentOut = 0.0f)
    {
        Time = time;
        Value = value;
        Interpolation = interpolation;
        TangentIn = tangentIn;
        TangentOut = tangentOut;
        TangentMode = CurveTangentMode.Broken;
    }
}
