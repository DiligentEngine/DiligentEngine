using Diligent.Core;
using Xunit;


namespace Diligent.GUI.Tests;

/// Transform2D: eepp's Transform behaviour (translate, rotate, scale, combine, inverse,
/// transformPoint), and ToMatrix feeding TransformPoint2D (the VG DrawContext convention)
/// identically.
///
/// Where the Beef chained the composers (`t.Translate(10, 0).Scale(2, 2)`), these call them in
/// succession: a C# struct method cannot return a reference to itself, and the sequence of
/// mutations is the same. See the note on Transform2D.
public class Transform2DTests
{
    private const float HalfPi = 1.57079632679489662f;

    [Fact]
    public void DefaultIsIdentity()
    {
        Transform2D t = new Transform2D();
        Assert.True(t.IsIdentity);
        CheckPoint(t.TransformPoint(new Float2(7.0f, 9.0f)), 7.0f, 9.0f);
    }

    [Fact]
    public void Translate()
    {
        Transform2D t = new Transform2D();
        t.Translate(10.0f, 20.0f);
        Assert.False(t.IsIdentity);
        CheckPoint(t.TransformPoint(new Float2(0.0f, 0.0f)), 10.0f, 20.0f);
        CheckPoint(t.TransformPoint(new Float2(5.0f, 5.0f)), 15.0f, 25.0f);
    }

    [Fact]
    public void Scale()
    {
        Transform2D t = new Transform2D();
        t.Scale(2.0f, 3.0f);
        CheckPoint(t.TransformPoint(new Float2(4.0f, 5.0f)), 8.0f, 15.0f);
    }

    [Fact]
    public void Rotate90Degrees()
    {
        Transform2D t = new Transform2D();
        t.Rotate(HalfPi);
        CheckPoint(t.TransformPoint(new Float2(1.0f, 0.0f)), 0.0f, 1.0f);
        CheckPoint(t.TransformPoint(new Float2(0.0f, 1.0f)), -1.0f, 0.0f);
    }

    [Fact]
    public void RotateAboutCenterLeavesCenterFixed()
    {
        Transform2D t = new Transform2D();
        t.Rotate(HalfPi, new Float2(5.0f, 5.0f));
        CheckPoint(t.TransformPoint(new Float2(5.0f, 5.0f)), 5.0f, 5.0f);
    }

    /// Translate(10, 0) then Scale(2, 2): a point is scaled first, then translated.
    [Fact]
    public void CombineAppliesRightHandFirst()
    {
        Transform2D t = new Transform2D();
        t.Translate(10.0f, 0.0f);
        t.Scale(2.0f, 2.0f);
        CheckPoint(t.TransformPoint(new Float2(1.0f, 1.0f)), 12.0f, 2.0f);
    }

    [Fact]
    public void MultiplyMatchesCombine()
    {
        Transform2D a = new Transform2D();
        a.Translate(3.0f, 4.0f);
        Transform2D b = new Transform2D();
        b.Scale(2.0f, 5.0f);
        Transform2D combined = a;
        combined.Combine(b);
        Assert.True(Transform2D.NearlyEqual(combined, a * b));
    }

    [Fact]
    public void InverseRoundTrips()
    {
        Transform2D t = new Transform2D();
        t.Translate(10.0f, -3.0f);
        t.Scale(2.0f, 4.0f);
        t.Rotate(0.7f);
        Transform2D inv = t.GetInverse();
        Float2 p = new Float2(6.0f, -2.0f);
        Float2 mapped = t.TransformPoint(p);
        CheckPoint(inv.TransformPoint(mapped), p.X, p.Y);
        Assert.True(Transform2D.NearlyEqual(t * inv, Transform2D.Identity));
    }

    [Fact]
    public void SingularInverseFallsBackToIdentity()
    {
        // Determinant zero.
        Transform2D degenerate = new Transform2D(0.0f, 0.0f, 0.0f, 0.0f, 5.0f, 5.0f);
        Assert.True(degenerate.GetInverse().IsIdentity);
    }

    [Fact]
    public void TransformRectIsTheBoundsOfItsCorners()
    {
        Transform2D t = new Transform2D();

        // (x, y) -> (-y, x)
        t.Rotate(HalfPi);
        Rect r = t.TransformRect(new Rect(0.0f, 0.0f, 10.0f, 20.0f));
        Assert.True(System.Math.Abs(r.X - -20.0f) < 1e-4f);
        Assert.True(System.Math.Abs(r.Y - 0.0f) < 1e-4f);
        Assert.True(System.Math.Abs(r.Width - 20.0f) < 1e-4f);
        Assert.True(System.Math.Abs(r.Height - 10.0f) < 1e-4f);
    }

    [Fact]
    public void ToMatrixFeedsTransformPoint2DIdentically()
    {
        Transform2D t = new Transform2D();
        t.Translate(12.0f, -7.0f);
        t.Rotate(0.9f);
        t.Scale(1.5f, 2.0f);
        Float4x4 m = t.ToMatrix();
        Float2[] probes =
        [
            new Float2(0.0f, 0.0f), new Float2(1.0f, 0.0f),
            new Float2(0.0f, 1.0f), new Float2(-3.5f, 8.25f),
        ];

        foreach (Float2 p in probes)
        {
            Float2 viaTransform = t.TransformPoint(p);
            Float2 viaMatrix = Diligent.Core.Math.TransformPoint2D(p, m);
            Assert.True(System.Math.Abs(viaMatrix.X - viaTransform.X) < 1e-4f);
            Assert.True(System.Math.Abs(viaMatrix.Y - viaTransform.Y) < 1e-4f);
        }
    }

    private static void CheckPoint(Float2 got, float x, float y)
    {
        Assert.True(System.Math.Abs(got.X - x) < 1e-4f, $"x {got.X}, expected {x}");
        Assert.True(System.Math.Abs(got.Y - y) < 1e-4f, $"y {got.Y}, expected {y}");
    }
}
