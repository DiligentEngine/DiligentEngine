using System;
using System.Runtime.CompilerServices;

namespace Diligent.Core;

/// Scalar math foundation: constants and float functions.
///
/// Packed vector and matrix types live in Float2/Float3/Float4/Float3x3/Float4x4; the aligned
/// SIMD types are separate. Conventions throughout: row major matrices, row vectors, XNA style.
///
/// The Beef wrote these as free functions in an anonymous namespace-scope static block, so a
/// caller said `Clamp(x, 0, 1)` with no qualifier. C# has no such block, so they hang on a static
/// class, which is partial: each of this folder's files adds its own overloads to it, which is
/// how the Beef's one-block-per-file arrangement carries over and how Lerp(Color, Color, float)
/// stays in the same overload set as Lerp(float, float, float).
///
/// This shadows System.Math inside Diligent, deliberately, so the call sites keep their
/// vocabulary. The same caveat as Random applies outside the engine's namespaces: a file not
/// under Diligent with both `using System;` and `using Diligent.Core;` must qualify.
///
/// Abs is overloaded for the integer widths as well as the floats. These are the Beef's branch
/// forms, not the framework's: Math.Abs(int.MinValue) throws, where this returns int.MinValue as
/// the two's complement negation does, which is what the engine's index and pixel code was
/// written against.
/// Every one of these is arithmetic, which is what [NoAlloc] says here: the attribute is on
/// the type, so it covers the overloads every file in this folder adds to it as well.
[NoAlloc]
public static partial class Math
{
    public const float Pi = 3.14159265358979323846f;
    public const float TwoPi = 2.0f * Pi;
    public const float HalfPi = 0.5f * Pi;
    public const float InvPi = 1.0f / Pi;
    public const float DegToRad = Pi / 180.0f;
    public const float RadToDeg = 180.0f / Pi;
    public const float Epsilon = 1.0e-6f;
    public const float FloatMax = 3.402823466e38f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Abs(float x) => x < 0.0f ? -x : x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Abs(double x) => x < 0.0 ? -x : x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Abs(int x) => x < 0 ? -x : x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Abs(long x) => x < 0 ? -x : x;

    // Single precision throughout, through MathF. The Beef computed in double and narrowed,
    // because its corlib has no float trig; Raptor calls std::sqrt(f32) and std::sin(f32), so
    // MathF is the closer of the two to the C++ as well as the faster. A last bit may differ from
    // Sedulous for the same input.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sqrt(float x) => MathF.Sqrt(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Sin(float x) => MathF.Sin(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Cos(float x) => MathF.Cos(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Tan(float x) => MathF.Tan(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Asin(float x) => MathF.Asin(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Acos(float x) => MathF.Acos(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Floor(float x) => MathF.Floor(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Ceil(float x) => MathF.Ceiling(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Pow(float b, float exp) => MathF.Pow(b, exp);

    /// Natural log.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Log(float x) => MathF.Log(x);

    /// Base ten log. Delegated rather than written as Log(x) / Log(10), which loses the exactness
    /// at powers of ten that anything picking a decade depends on.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Log10(float x) => MathF.Log10(x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Exp(float x) => MathF.Exp(x);

    /// Rounds half AWAY FROM ZERO, matching C's round rather than banker's rounding.
    ///
    /// The midpoint mode is not decoration: the framework's default is ToEven, so a literal
    /// MathF.Round(x) would round 0.5 to 0 and 2.5 to 2, silently disagreeing with both source
    /// trees wherever a tie lands. Raptor calls std::round and Beef's extern Round lands on
    /// roundf, which both round half away from zero.
    ///
    /// Also not Floor(x + 0.5f), which is wrong a different way: for the largest float below 0.5
    /// the addition rounds up to exactly 1.0f, and the answer comes back as 1 instead of 0.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Round(float x) => MathF.Round(x, MidpointRounding.AwayFromZero);

    /// For counts and averages past 2^24, which a float cannot hold every integer of.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Round(double x) => System.Math.Round(x, MidpointRounding.AwayFromZero);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DegreesToRadians(float degrees) => degrees * DegToRad;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float RadiansToDegrees(float radians) => radians * RadToDeg;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    // By value and for floats: Base's Min, Max and Clamp are generic, and an exact float match
    // wins over a generic one, so a float caller lands here either way.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Min(float a, float b) => b < a ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Max(float a, float b) => a < b ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Clamp(float x, float lo, float hi) => x < lo ? lo : (hi < x ? hi : x);

    // The whole-number twins, so integer arithmetic stays integer. The Beef gave these separate
    // names on its script surface (MinInt, MaxInt, ClampInt) because a dynamically typed number
    // picks neither of two overloads of one arity. With scripting dropped they are plain
    // overloads again.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Min(int a, int b) => b < a ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Max(int a, int b) => a < b ? b : a;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Clamp(int x, int lo, int hi) => x < lo ? lo : (hi < x ? hi : x);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool NearlyEqual(float a, float b, float epsilon = Epsilon) =>
        Abs(a - b) <= epsilon;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool NearlyZero(float x, float epsilon = Epsilon) => Abs(x) <= epsilon;
}
