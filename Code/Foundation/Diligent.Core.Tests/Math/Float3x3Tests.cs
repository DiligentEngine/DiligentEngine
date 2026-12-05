using System;
using System.Runtime.CompilerServices;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

public class Float3x3Tests
{
    /// Nine contiguous floats, which the Beef asserted at build time. A 3x3 padded out to rows of
    /// four would still pass every arithmetic case here and write the wrong bytes to a buffer.
    [Fact]
    public void LayoutIsNinePackedFloats()
    {
        Assert.Equal(36, Unsafe.SizeOf<Float3x3>());
    }

    [Fact]
    public void IdentityMultiplyTranspose()
    {
        Float3x3 id = Float3x3.Identity();
        Float3x3 r = Float3x3.FromMat4(Float4x4.RotationZ(DegreesToRadians(90.0f)));

        Assert.True(NearlyEqual(id * r, r));
        Assert.True(NearlyEqual(Transpose(Transpose(r)), r));
        Assert.Equal(1.0f, Float3x3.Identity()[1, 1]);
        Assert.Equal(0.0f, Float3x3.Identity()[0, 1]);
    }

    [Fact]
    public void RowVectorRotationMatchesFloat4x4()
    {
        Float3x3 rz = Float3x3.FromMat4(Float4x4.RotationZ(DegreesToRadians(90.0f)));
        Assert.True(NearlyEqual(Float3.UnitX * rz, Float3.UnitY));
    }

    /// FromMat4 has to take the upper-left block and drop translation. A version that read the
    /// wrong rows would still pass a pure-rotation case, so this uses a matrix carrying both.
    [Fact]
    public void FromMat4TakesTheUpperLeftAndDropsTranslation()
    {
        Float4x4 m = Float4x4.Scale(new Float3(2.0f, 3.0f, 4.0f))
            * Float4x4.Translation(new Float3(9.0f, 8.0f, 7.0f));
        Float3x3 upper = Float3x3.FromMat4(m);

        Assert.Equal(2.0f, upper[0, 0]);
        Assert.Equal(3.0f, upper[1, 1]);
        Assert.Equal(4.0f, upper[2, 2]);

        // Translation is gone: a direction scales but does not shift.
        Assert.True(NearlyEqual(Float3.UnitX * upper, new Float3(2.0f, 0.0f, 0.0f)));
    }

    [Fact]
    public void DeterminantAndInverse()
    {
        Float3x3 rz = Float3x3.FromMat4(Float4x4.RotationZ(DegreesToRadians(37.0f)));
        Assert.True(NearlyEqual(Determinant(rz), 1.0f));   // a pure rotation

        Float3x3 inv = Inverse(rz);
        Assert.True(NearlyEqual(rz * inv, Float3x3.Identity(), 1.0e-4f));

        // For a rotation the inverse is the transpose.
        Assert.True(NearlyEqual(inv, Transpose(rz), 1.0e-4f));

        // Singular returns Identity.
        Float3x3 zero = default;
        Assert.True(NearlyEqual(Inverse(zero), Float3x3.Identity()));
    }

    /// Inverting a rotation would not tell, since its inverse happens to equal the transpose and a
    /// transposing implementation passes. This uses a non-orthogonal matrix.
    [Fact]
    public void InverseHandlesNonOrthogonalMatrices()
    {
        Float3x3 m = new Float3x3(
            2.0f, 1.0f, 0.0f,
            0.0f, 3.0f, 1.0f,
            1.0f, 0.0f, 4.0f);

        Assert.True(NearlyEqual(Determinant(m), 25.0f, 1.0e-3f));   // 2*12 - 1*(-1) + 0

        Float3x3 inv = Inverse(m);
        Assert.True(NearlyEqual(m * inv, Float3x3.Identity(), 1.0e-4f));
        Assert.True(NearlyEqual(inv * m, Float3x3.Identity(), 1.0e-4f));

        // And it is genuinely not the transpose here.
        Assert.False(NearlyEqual(inv, Transpose(m), 1.0e-3f));
    }

    /// A scale matrix's determinant is the product of the scales, which pins the sign convention
    /// as well as the magnitude.
    [Fact]
    public void DeterminantOfScaleIsTheProduct()
    {
        Float3x3 s = Float3x3.FromMat4(Float4x4.Scale(new Float3(2.0f, 3.0f, 4.0f)));
        Assert.True(NearlyEqual(Determinant(s), 24.0f, 1.0e-3f));

        Float3x3 mirrored = Float3x3.FromMat4(Float4x4.Scale(new Float3(2.0f, 3.0f, -4.0f)));
        Assert.True(NearlyEqual(Determinant(mirrored), -24.0f, 1.0e-3f));
    }
}
