using System;
using System.Runtime.CompilerServices;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Distance, DistanceSquared, the operators and the indexer.
public class Float2Tests
{
    /// The layout is part of the contract, because these reach GPU buffers. The Beef asserted it
    /// at build time with Compiler.Assert; see Layout for why it is a test here.
    [Fact]
    public void LayoutIsTwoPackedFloats()
    {
        Assert.Equal(8, Unsafe.SizeOf<Float2>());

        Float2 v = default;
        Assert.Equal(0, Layout.OffsetOf(ref v, ref v.X));
        Assert.Equal(4, Layout.OffsetOf(ref v, ref v.Y));
    }

    [Fact]
    public void Basics()
    {
        Assert.Equal(11.0f, Dot(new Float2(1.0f, 2.0f), new Float2(3.0f, 4.0f)));
        Assert.True(NearlyEqual(Length(new Float2(3.0f, 4.0f)), 5.0f));
    }

    [Fact]
    public void Normalize()
    {
        Assert.True(NearlyEqual(Length(Normalized(new Float2(3.0f, 4.0f))), 1.0f));
        Assert.Equal(Float2.Zero, Normalized(Float2.Zero));
    }

    [Fact]
    public void Arithmetic()
    {
        Float2 a = new Float2(1.0f, 2.0f);
        Float2 b = new Float2(3.0f, 4.0f);

        Assert.Equal(new Float2(4.0f, 6.0f), a + b);
        Assert.Equal(new Float2(2.0f, 2.0f), b - a);
        Assert.Equal(new Float2(2.0f, 4.0f), a * 2.0f);
        Assert.Equal(new Float2(2.0f, 4.0f), 2.0f * a);
        Assert.Equal(new Float2(3.0f, 8.0f), a * b);
        Assert.Equal(new Float2(2.0f, 3.0f), new Float2(4.0f, 6.0f) / 2.0f);
        Assert.Equal(new Float2(-1.0f, -2.0f), -a);

        // The compound forms, which C# derives from the binary operators rather than declaring.
        a += b;
        Assert.Equal(new Float2(4.0f, 6.0f), a);
        a -= b;
        Assert.Equal(new Float2(1.0f, 2.0f), a);
        a *= 3.0f;
        Assert.Equal(new Float2(3.0f, 6.0f), a);
        a /= 3.0f;
        Assert.Equal(new Float2(1.0f, 2.0f), a);
    }

    [Fact]
    public void Constructors()
    {
        Assert.Equal(Float2.Zero, default(Float2));
        Assert.Equal(Float2.Zero, new Float2());
        Assert.Equal(new Float2(2.0f, 2.0f), new Float2(2.0f));
    }

    [Fact]
    public void IndexerReadsAndWritesEveryComponent()
    {
        Float2 v = Float2.Zero;
        v[0] = 1.0f;
        v[1] = 2.0f;
        Assert.Equal(new Float2(1.0f, 2.0f), v);
        Assert.True((v[0] == 1.0f) && (v[1] == 2.0f));
    }

    /// DistanceSquared exists to avoid the square root; it has to agree with Distance squared, or
    /// callers comparing squared distances get a different ordering.
    [Fact]
    public void DistanceAndDistanceSquaredAgree()
    {
        Float2 a = new Float2(1.0f, 2.0f);
        Float2 b = new Float2(4.0f, 6.0f);

        Assert.True(NearlyEqual(Distance(a, b), 5.0f));
        Assert.True(NearlyEqual(DistanceSquared(a, b), 25.0f));
        Assert.True(NearlyEqual(DistanceSquared(a, b), Distance(a, b) * Distance(a, b)));
        Assert.True(NearlyZero(DistanceSquared(a, a)));
    }

    [Fact]
    public void LerpAndNearlyEqual()
    {
        Assert.Equal(new Float2(2.0f, 4.0f), Lerp(Float2.Zero, new Float2(4.0f, 8.0f), 0.5f));
        Assert.Equal(Float2.Zero, Lerp(Float2.Zero, Float2.One, 0.0f));
        Assert.Equal(Float2.One, Lerp(Float2.Zero, Float2.One, 1.0f));

        Assert.False(NearlyEqual(Float2.One, new Float2(1.0f, 1.5f)));
        Assert.True(NearlyEqual(Float2.One, new Float2(1.0f, 1.5f), 0.6f));
    }

    [Fact]
    public void ComponentConstants()
    {
        Assert.Equal(new Float2(1.0f, 0.0f), Float2.UnitX);
        Assert.Equal(new Float2(0.0f, 1.0f), Float2.UnitY);
        Assert.Equal(new Float2(1.0f, 1.0f), Float2.One);
        Assert.Equal(new Float2(0.0f, 0.0f), Float2.Zero);
    }
}
