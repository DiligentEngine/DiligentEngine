using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Transformable: eepp's behaviour (position, rotation and scale composed into a lazily cached
/// transform).
public class TransformableTests
{
    private const float HalfPi = 1.57079632679489662f;

    [Fact]
    public void DefaultsAreIdentity()
    {
        Transformable t = new Transformable();
        Assert.Equal(new Float2(0.0f, 0.0f), t.Position);
        Assert.Equal(new Float2(1.0f, 1.0f), t.Scale);
        Assert.Equal(0.0f, t.Rotation);
        Assert.True(t.Transform.IsIdentity);
        CheckPoint(t.Transform.TransformPoint(new Float2(3.0f, 4.0f)), 3.0f, 4.0f);
    }

    [Fact]
    public void PositionTranslatesPoints()
    {
        Transformable t = new Transformable
        {
            Position = new Float2(10.0f, 20.0f),
        };

        Assert.Equal(new Float2(10.0f, 20.0f), t.Position);
        CheckPoint(t.Transform.TransformPoint(new Float2(0.0f, 0.0f)), 10.0f, 20.0f);
        CheckPoint(t.Transform.TransformPoint(new Float2(5.0f, 5.0f)), 15.0f, 25.0f);
    }

    [Fact]
    public void ScaleAboutOrigin()
    {
        Transformable t = new Transformable
        {
            ScaleOrigin = new Float2(10.0f, 10.0f),
            Scale = new Float2(2.0f, 2.0f),
        };

        // The origin stays fixed.
        CheckPoint(t.Transform.TransformPoint(new Float2(10.0f, 10.0f)), 10.0f, 10.0f);
        CheckPoint(t.Transform.TransformPoint(new Float2(11.0f, 10.0f)), 12.0f, 10.0f);
    }

    [Fact]
    public void RotationAboutOrigin()
    {
        Transformable t = new Transformable
        {
            RotationOrigin = new Float2(5.0f, 5.0f),
            Rotation = HalfPi,
        };

        // The pivot stays fixed.
        CheckPoint(t.Transform.TransformPoint(new Float2(5.0f, 5.0f)), 5.0f, 5.0f);
    }

    [Fact]
    public void RelativeMoveRotateScale()
    {
        Transformable t = new Transformable();
        t.Move(new Float2(1.0f, 2.0f));
        t.Move(new Float2(3.0f, 4.0f));
        Assert.Equal(new Float2(4.0f, 6.0f), t.Position);
        t.ScaleBy(new Float2(2.0f, 3.0f));
        t.ScaleBy(new Float2(2.0f, 1.0f));
        Assert.Equal(new Float2(4.0f, 3.0f), t.Scale);
        t.Rotate(0.5f);
        t.Rotate(0.25f);
        Assert.True(System.Math.Abs(t.Rotation - 0.75f) < 1e-6f);
    }

    [Fact]
    public void InverseRoundTrips()
    {
        Transformable t = new Transformable
        {
            Position = new Float2(10.0f, -5.0f),
            Scale = new Float2(2.0f, 4.0f),
        };

        Float2 p = new Float2(3.0f, 7.0f);
        Float2 mapped = t.Transform.TransformPoint(p);
        CheckPoint(t.InverseTransform.TransformPoint(mapped), p.X, p.Y);
    }

    [Fact]
    public void TransformRecomputesAfterChange()
    {
        Transformable t = new Transformable();
        CheckPoint(t.Transform.TransformPoint(new Float2(0.0f, 0.0f)), 0.0f, 0.0f);
        t.Position = new Float2(100.0f, 0.0f);
        CheckPoint(t.Transform.TransformPoint(new Float2(0.0f, 0.0f)), 100.0f, 0.0f);
    }

    /// The extra transform (CSS's `transform`) applies about its own origin, after the rest.
    [Fact]
    public void AnExtraTransformAppliesAboutItsOrigin()
    {
        Transformable t = new Transformable
        {
            Position = new Float2(10.0f, 0.0f),
        };

        Transform2D spin = new Transform2D();
        spin.Rotate(HalfPi);
        t.SetExtraTransform(spin, new Float2(5.0f, 5.0f));
        CheckPoint(t.Transform.TransformPoint(new Float2(5.0f, 5.0f)), 15.0f, 5.0f);
        CheckPoint(t.Transform.TransformPoint(new Float2(6.0f, 5.0f)), 15.0f, 6.0f);
    }

    [Fact]
    public void ASubclassHooksASetterAndTheTransformStillFollows()
    {
        Hooked t = new Hooked();
        t.Move(new Float2(2.0f, 3.0f));
        Assert.Equal(1, t.Moves);
        CheckPoint(t.Transform.TransformPoint(new Float2(0.0f, 0.0f)), 2.0f, 3.0f);
    }

    private static void CheckPoint(Float2 got, float x, float y)
    {
        Assert.True(System.Math.Abs(got.X - x) < 1e-4f, $"x {got.X}, expected {x}");
        Assert.True(System.Math.Abs(got.Y - y) < 1e-4f, $"y {got.Y}, expected {y}");
    }

    /// What Node does: hooks a setter to invalidate.
    private sealed class Hooked : Transformable
    {
        public int Moves { get; private set; }

        public override Float2 Position
        {
            get => base.Position;
            set
            {
                base.Position = value;
                Moves++;
            }
        }
    }
}
