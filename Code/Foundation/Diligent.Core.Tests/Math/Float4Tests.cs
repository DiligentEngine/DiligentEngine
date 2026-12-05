using System;
using System.Runtime.CompilerServices;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Float4: the operators, the indexer, Lerp and NearlyEqual.
public class Float4Tests
{
    /// The layout is part of the contract, because these reach GPU buffers. The Beef asserted it
    /// at build time with Compiler.Assert; see Layout for why it is a test here.
    [Fact]
    public void LayoutIsFourPackedFloats()
    {
        Assert.Equal(16, Unsafe.SizeOf<Float4>());

        Float4 v = default;
        Assert.Equal(0, Layout.OffsetOf(ref v, ref v.X));
        Assert.Equal(4, Layout.OffsetOf(ref v, ref v.Y));
        Assert.Equal(8, Layout.OffsetOf(ref v, ref v.Z));
        Assert.Equal(12, Layout.OffsetOf(ref v, ref v.W));
    }

    [Fact]
    public void Basics()
    {
        Float4 v = new Float4(new Float3(1.0f, 2.0f, 3.0f), 1.0f);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), v.XYZ());
        Assert.Equal(1.0f, v.W);
        Assert.Equal(4.0f, Dot(Float4.One, Float4.One));
    }

    [Fact]
    public void Normalize()
    {
        Assert.True(NearlyEqual(
            Length(Normalized(new Float4(1.0f, 2.0f, 2.0f, 4.0f))), 1.0f));
        Assert.Equal(Float4.Zero, Normalized(Float4.Zero));
    }

    [Fact]
    public void Arithmetic()
    {
        Float4 a = new Float4(1.0f, 2.0f, 3.0f, 4.0f);
        Float4 b = new Float4(5.0f, 6.0f, 7.0f, 8.0f);

        Assert.Equal(new Float4(6.0f, 8.0f, 10.0f, 12.0f), a + b);
        Assert.Equal(new Float4(4.0f, 4.0f, 4.0f, 4.0f), b - a);
        Assert.Equal(new Float4(2.0f, 4.0f, 6.0f, 8.0f), a * 2.0f);
        Assert.Equal(new Float4(2.0f, 4.0f, 6.0f, 8.0f), 2.0f * a);
        Assert.Equal(new Float4(-1.0f, -2.0f, -3.0f, -4.0f), -a);

        a += b;
        Assert.Equal(new Float4(6.0f, 8.0f, 10.0f, 12.0f), a);
        a -= b;
        Assert.Equal(new Float4(1.0f, 2.0f, 3.0f, 4.0f), a);
        a *= 2.0f;
        Assert.Equal(new Float4(2.0f, 4.0f, 6.0f, 8.0f), a);
    }

    [Fact]
    public void Constructors()
    {
        Assert.Equal(Float4.Zero, default(Float4));
        Assert.Equal(Float4.Zero, new Float4());
        Assert.Equal(new Float4(2.0f, 2.0f, 2.0f, 2.0f), new Float4(2.0f));
        Assert.Equal(
            new Float4(1.0f, 2.0f, 3.0f, 4.0f),
            new Float4(new Float3(1.0f, 2.0f, 3.0f), 4.0f));
    }

    /// The w component is the one an indexer written for Float3 would drop.
    [Fact]
    public void IndexerReadsAndWritesEveryComponent()
    {
        Float4 v = Float4.Zero;
        v[0] = 1.0f;
        v[1] = 2.0f;
        v[2] = 3.0f;
        v[3] = 4.0f;
        Assert.Equal(new Float4(1.0f, 2.0f, 3.0f, 4.0f), v);
        Assert.True((v[0] == 1.0f) && (v[1] == 2.0f) && (v[2] == 3.0f) && (v[3] == 4.0f));
    }

    [Fact]
    public void LengthUsesAllFourComponents()
    {
        // 1 + 4 + 4 + 16 = 25, so a Length that ignored w would report 3 instead of 5.
        Assert.Equal(25.0f, LengthSquared(new Float4(1.0f, 2.0f, 2.0f, 4.0f)));
        Assert.True(NearlyEqual(Length(new Float4(1.0f, 2.0f, 2.0f, 4.0f)), 5.0f));
    }

    [Fact]
    public void LerpAndNearlyEqual()
    {
        Assert.Equal(
            new Float4(1.0f, 2.0f, 3.0f, 4.0f),
            Lerp(Float4.Zero, new Float4(2.0f, 4.0f, 6.0f, 8.0f), 0.5f));
        Assert.Equal(Float4.Zero, Lerp(Float4.Zero, Float4.One, 0.0f));
        Assert.Equal(Float4.One, Lerp(Float4.Zero, Float4.One, 1.0f));

        Assert.False(NearlyEqual(Float4.One, new Float4(1.0f, 1.0f, 1.0f, 1.5f)));
        Assert.True(NearlyEqual(Float4.One, new Float4(1.0f, 1.0f, 1.0f, 1.5f), 0.6f));
    }
}
