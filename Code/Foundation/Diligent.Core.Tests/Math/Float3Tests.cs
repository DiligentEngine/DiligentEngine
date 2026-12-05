using System;
using System.Runtime.CompilerServices;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Float3: the operators including division, Distance, the indexer setter, the Float2 constructor
/// and the anti-commutativity of Cross.
public class Float3Tests
{
    /// The layout is part of the contract, because these reach GPU buffers. The Beef asserted it
    /// at build time with Compiler.Assert; see Layout for why it is a test here. Twelve bytes,
    /// not sixteen: nothing pads a Float3 up to a register.
    [Fact]
    public void LayoutIsThreePackedFloats()
    {
        Assert.Equal(12, Unsafe.SizeOf<Float3>());

        Float3 v = default;
        Assert.Equal(0, Layout.OffsetOf(ref v, ref v.X));
        Assert.Equal(4, Layout.OffsetOf(ref v, ref v.Y));
        Assert.Equal(8, Layout.OffsetOf(ref v, ref v.Z));
    }

    /// The Beef folded these at build time, so a wrong component constant stopped the build.
    [Fact]
    public void ComponentConstantsNameTheRightAxis()
    {
        Assert.Equal(new Float3(1.0f, 0.0f, 0.0f), Float3.UnitX);
        Assert.Equal(new Float3(0.0f, 1.0f, 0.0f), Float3.UnitY);
        Assert.Equal(new Float3(0.0f, 0.0f, 1.0f), Float3.UnitZ);
    }

    [Fact]
    public void Arithmetic()
    {
        Float3 a = new Float3(1.0f, 2.0f, 3.0f);
        Float3 b = new Float3(4.0f, 5.0f, 6.0f);

        Assert.Equal(new Float3(5.0f, 7.0f, 9.0f), a + b);
        Assert.Equal(new Float3(3.0f, 3.0f, 3.0f), b - a);
        Assert.Equal(new Float3(2.0f, 4.0f, 6.0f), a * 2.0f);
        Assert.Equal(new Float3(2.0f, 4.0f, 6.0f), 2.0f * a);
        Assert.Equal(new Float3(-1.0f, -2.0f, -3.0f), -a);

        a += b;
        Assert.Equal(new Float3(5.0f, 7.0f, 9.0f), a);

        Assert.Equal(5.0f, a[0]);
        Assert.Equal(9.0f, a[2]);
    }

    /// The component-wise product and quotient are easy to confuse with a dot or a scale, so both
    /// are pinned to values no other reading would produce.
    [Fact]
    public void ComponentWiseProductAndQuotient()
    {
        Float3 a = new Float3(2.0f, 3.0f, 4.0f);
        Float3 b = new Float3(5.0f, 7.0f, 9.0f);

        Assert.Equal(new Float3(10.0f, 21.0f, 36.0f), a * b);
        Assert.Equal(b, new Float3(10.0f, 21.0f, 36.0f) / a);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), new Float3(2.0f, 4.0f, 6.0f) / 2.0f);
    }

    [Fact]
    public void CompoundAssignment()
    {
        Float3 v = new Float3(10.0f, 20.0f, 30.0f);
        v -= new Float3(1.0f, 2.0f, 3.0f);
        Assert.Equal(new Float3(9.0f, 18.0f, 27.0f), v);
        v *= 2.0f;
        Assert.Equal(new Float3(18.0f, 36.0f, 54.0f), v);
        v /= 9.0f;
        Assert.Equal(new Float3(2.0f, 4.0f, 6.0f), v);
    }

    [Fact]
    public void Constructors()
    {
        Assert.Equal(Float3.Zero, default(Float3));
        Assert.Equal(Float3.Zero, new Float3());
        Assert.Equal(new Float3(2.0f, 2.0f, 2.0f), new Float3(2.0f));
        Assert.Equal(
            new Float3(1.0f, 2.0f, 3.0f),
            new Float3(new Float2(1.0f, 2.0f), 3.0f));
    }

    [Fact]
    public void IndexerReadsAndWritesEveryComponent()
    {
        Float3 v = Float3.Zero;
        v[0] = 1.0f;
        v[1] = 2.0f;
        v[2] = 3.0f;
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), v);
        Assert.True((v[0] == 1.0f) && (v[1] == 2.0f) && (v[2] == 3.0f));
    }

    [Fact]
    public void DotCrossLengthNormalize()
    {
        Assert.Equal(32.0f, Dot(new Float3(1.0f, 2.0f, 3.0f), new Float3(4.0f, 5.0f, 6.0f)));

        // Right-handed cross: X x Y = Z
        Assert.Equal(Float3.UnitZ, Cross(Float3.UnitX, Float3.UnitY));
        Assert.Equal(Float3.UnitX, Cross(Float3.UnitY, Float3.UnitZ));

        Assert.Equal(25.0f, LengthSquared(new Float3(3.0f, 4.0f, 0.0f)));
        Assert.True(NearlyEqual(Length(new Float3(3.0f, 4.0f, 0.0f)), 5.0f));

        Float3 n = Normalized(new Float3(0.0f, 8.0f, 0.0f));
        Assert.True(NearlyEqual(n, Float3.UnitY));
        Assert.True(NearlyEqual(Length(n), 1.0f));

        // Degenerate input yields Zero rather than a NaN from dividing by zero.
        Assert.Equal(Float3.Zero, Normalized(Float3.Zero));
    }

    /// Two positive cross products would not tell, since a sign-flipped implementation also
    /// passes those. These pin the sign and the perpendicularity.
    [Fact]
    public void CrossIsAntiCommutativeAndPerpendicular()
    {
        Assert.Equal(-Float3.UnitZ, Cross(Float3.UnitY, Float3.UnitX));
        Assert.Equal(Float3.UnitY, Cross(Float3.UnitZ, Float3.UnitX));

        Float3 a = new Float3(1.0f, 2.0f, 3.0f);
        Float3 b = new Float3(4.0f, 5.0f, 6.0f);
        Assert.Equal(-Cross(b, a), Cross(a, b));

        Float3 c = Cross(a, b);
        Assert.True(NearlyZero(Dot(c, a)));
        Assert.True(NearlyZero(Dot(c, b)));

        // Parallel inputs have no cross.
        Assert.Equal(Float3.Zero, Cross(a, a * 2.0f));
    }

    [Fact]
    public void DistanceIsSymmetricAndZeroOnItself()
    {
        Assert.True(NearlyEqual(
            Distance(new Float3(1.0f, 2.0f, 3.0f), new Float3(4.0f, 6.0f, 3.0f)), 5.0f));
        Assert.True(NearlyEqual(
            Distance(new Float3(4.0f, 6.0f, 3.0f), new Float3(1.0f, 2.0f, 3.0f)), 5.0f));
        Assert.True(NearlyZero(Distance(Float3.One, Float3.One)));
    }

    [Fact]
    public void LerpMinMax()
    {
        Assert.Equal(
            new Float3(2.0f, 4.0f, 6.0f),
            Lerp(Float3.Zero, new Float3(4.0f, 8.0f, 12.0f), 0.5f));
        Assert.Equal(
            new Float3(1.0f, 2.0f, 3.0f),
            Min(new Float3(1.0f, 5.0f, 3.0f), new Float3(4.0f, 2.0f, 6.0f)));
        Assert.Equal(
            new Float3(4.0f, 5.0f, 6.0f),
            Max(new Float3(1.0f, 5.0f, 3.0f), new Float3(4.0f, 2.0f, 6.0f)));

        // Endpoints, which a Lerp with its operands swapped would fail.
        Assert.Equal(Float3.Zero, Lerp(Float3.Zero, Float3.One, 0.0f));
        Assert.Equal(Float3.One, Lerp(Float3.Zero, Float3.One, 1.0f));
    }

    [Fact]
    public void NearlyEqualIsPerComponent()
    {
        Float3 a = new Float3(1.0f, 1.0f, 1.0f);
        Assert.False(NearlyEqual(a, new Float3(1.0f, 1.0f, 1.5f)));
        Assert.True(NearlyEqual(a, new Float3(1.0f, 1.0f, 1.5f), 0.6f));
    }
}
