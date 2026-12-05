using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Scalar math: the helpers, the Round tie rule on both parities and both signs, and the
/// trigonometry and exponentials.
///
/// The Beef also had two compile-time checks, in never-called Assert_* methods that
/// Compiler.Assert evaluated at build time so a wrong constant stopped the build rather than the
/// run. C# has no comptime assert, so those facts are only checked at run time now, by
/// ConstantsAreConsistent and ScalarHelpers.
public class MathTests
{
    [Fact]
    public void ScalarHelpers()
    {
        Assert.Equal(3.0f, Abs(-3.0f));
        Assert.True(NearlyEqual(DegreesToRadians(180.0f), Pi));
        Assert.True(NearlyEqual(RadiansToDegrees(Pi), 180.0f));
        Assert.True(NearlyEqual(Lerp(0.0f, 10.0f, 0.25f), 2.5f));
        Assert.True(NearlyEqual(Sqrt(16.0f), 4.0f));
        Assert.True(NearlyZero(1.0e-8f));
        Assert.Equal(3.0f, Floor(3.7f));
        Assert.Equal(4.0f, Ceil(3.2f));
        Assert.Equal(3.0f, Round(3.3f));
        Assert.Equal(4.0f, Round(3.5f));
        Assert.Equal(-4.0f, Round(-3.5f));

        // Past 2^24 a float cannot hold every integer; the double overload keeps the count.
        Assert.Equal(82000001.0, Round(82000001.4));
    }

    /// A delegated Round that used banker's rounding would send 3.5 to 4 and 2.5 to 2, so
    /// checking only the odd case would miss it. Both parities, both signs.
    ///
    /// This is the case that caught a real difference in the port: the framework's default
    /// midpoint mode IS banker's rounding, so MathF.Round(x) without MidpointRounding.AwayFromZero
    /// fails here while passing every other case in this file.
    [Fact]
    public void RoundsHalfAwayFromZero()
    {
        Assert.Equal(3.0f, Round(2.5f));
        Assert.Equal(-3.0f, Round(-2.5f));
        Assert.Equal(-3.0f, Round(-3.3f));
        Assert.Equal(0.0f, Round(0.0f));
    }

    /// Floor(x + 0.5f) is the obvious way to write half-away-from-zero and it is wrong: for the
    /// largest float below 0.5 the addition rounds up to exactly 1.0f, so the result is 1 where it
    /// should be 0. The cases above do not catch this, because every value they use is comfortably
    /// away from the representable boundary.
    [Fact]
    public void RoundIsExactAtTheRepresentableBoundary()
    {
        Assert.Equal(0.0f, Round(0.49999997f));
        Assert.Equal(0.0f, Round(-0.49999997f));
        Assert.Equal(1.0f, Round(0.5f));
        Assert.Equal(-1.0f, Round(-0.5f));
    }

    [Fact]
    public void AbsKeepsIntegersIntegral()
    {
        Assert.Equal(3, Abs(-3));
        Assert.Equal(3L, Abs(-3L));
        Assert.Equal(3.0, Abs(-3.0));

        // int.MinValue has no positive counterpart; this wraps, where the framework's Math.Abs
        // throws. The engine's index and pixel code was written against the wrap.
        Assert.Equal(int.MinValue, Abs(int.MinValue));
    }

    [Fact]
    public void Trigonometry()
    {
        Assert.True(NearlyZero(Sin(0.0f)));
        Assert.True(NearlyEqual(Sin(HalfPi), 1.0f));
        Assert.True(NearlyEqual(Cos(0.0f), 1.0f));
        Assert.True(NearlyZero(Cos(HalfPi)));
        Assert.True(NearlyEqual(Tan(0.0f), 0.0f));

        Assert.True(NearlyEqual(Asin(1.0f), HalfPi));
        Assert.True(NearlyEqual(Acos(1.0f), 0.0f));

        // Atan2 takes y first: the quadrant is the whole reason it exists, so an implementation
        // with the arguments swapped has to fail here.
        Assert.True(NearlyEqual(Atan2(1.0f, 0.0f), HalfPi));
        Assert.True(NearlyEqual(Atan2(0.0f, 1.0f), 0.0f));
        Assert.True(NearlyEqual(Atan2(1.0f, 1.0f), Pi * 0.25f));
    }

    [Fact]
    public void ExponentialsAndLogs()
    {
        Assert.True(NearlyEqual(Pow(2.0f, 10.0f), 1024.0f));
        Assert.True(NearlyEqual(Exp(0.0f), 1.0f));
        Assert.True(NearlyEqual(Log(1.0f), 0.0f));
        Assert.True(NearlyEqual(Log(Exp(3.0f)), 3.0f, 1.0e-5f));
        Assert.True(NearlyEqual(Log10(1000.0f), 3.0f, 1.0e-5f));
    }

    [Fact]
    public void NearlyEqualHonoursItsEpsilon()
    {
        Assert.False(NearlyEqual(1.0f, 1.1f));
        Assert.True(NearlyEqual(1.0f, 1.1f, 0.2f));

        // Inclusive at the boundary.
        Assert.True(NearlyEqual(1.0f, 2.0f, 1.0f));
        Assert.False(NearlyZero(1.0f));
    }

    [Fact]
    public void ConstantsAreConsistent()
    {
        Assert.True(NearlyEqual(TwoPi, Pi * 2.0f));
        Assert.True(NearlyEqual(HalfPi, Pi * 0.5f));
        Assert.True(NearlyEqual(InvPi * Pi, 1.0f));
        Assert.True(NearlyEqual(DegToRad * 180.0f, Pi));
        Assert.True(NearlyEqual(RadToDeg * Pi, 180.0f));

        // What the Beef checked at compile time, exactly.
        Assert.Equal(Pi * 2.0f, TwoPi);
        Assert.Equal(Pi, DegToRad * 180.0f);
    }

    [Fact]
    public void LerpEndpointsAndMidpoint()
    {
        Assert.Equal(2.0f, Lerp(2.0f, 6.0f, 0.0f));
        Assert.Equal(6.0f, Lerp(2.0f, 6.0f, 1.0f));
        Assert.Equal(4.0f, Lerp(2.0f, 6.0f, 0.5f));

        // Extrapolates rather than clamping, which is the documented behaviour.
        Assert.Equal(20.0f, Lerp(0.0f, 10.0f, 2.0f));
    }

    [Fact]
    public void MinMaxAndClampForFloats()
    {
        Assert.True(Min(2.0f, -1.0f) == -1.0f && Max(2.0f, -1.0f) == 2.0f);
        Assert.Equal(1.0f, Clamp(5.0f, 0.0f, 1.0f));
        Assert.Equal(0.0f, Clamp(-5.0f, 0.0f, 1.0f));
        Assert.Equal(0.25f, Clamp(0.25f, 0.0f, 1.0f));
    }

    /// The Beef gave the integer Min, Max and Clamp separate names on its script surface because
    /// a dynamically typed number picks neither of two overloads of one arity. With scripting
    /// dropped they are plain overloads, so what matters is that integer arithmetic stays
    /// integral rather than going through the float pair and truncating.
    [Fact]
    public void MinMaxAndClampForIntegers()
    {
        Assert.Equal(-1, Min(2, -1));
        Assert.Equal(2, Max(2, -1));
        Assert.Equal(1, Clamp(5, 0, 1));
        Assert.Equal(0, Clamp(-5, 0, 1));
        Assert.Equal(7, Clamp(7, 0, 10));
    }
}
