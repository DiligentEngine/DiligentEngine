using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Particles.Tests;

/// The value types: ranges, curves, emission shapes and the flipbook grid.
public class ParticleValueTests
{
    [Fact]
    public void ARangeLerpsBetweenItsEnds()
    {
        RangeFloat range = new RangeFloat(2.0f, 6.0f);
        Assert.Equal(2.0f, range.Evaluate(0.0f), 0.001f);
        Assert.Equal(6.0f, range.Evaluate(1.0f), 0.001f);
        Assert.Equal(4.0f, range.Evaluate(0.5f), 0.001f);
        Assert.True(RangeFloat.Constant(3.0f).IsConstant);
    }

    [Fact]
    public void AColourRangeMovesOnOneFactor()
    {
        // One factor for all four channels, so the midpoint is the colour halfway between
        // the ends rather than a mixture of their channels.
        RangeColor range = new RangeColor(new Float4(0, 0, 0, 0), new Float4(1, 2, 3, 4));
        Float4 mid = range.Evaluate(0.5f);
        Assert.Equal(0.5f, mid.X, 0.001f);
        Assert.Equal(2.0f, mid.W, 0.001f);
    }

    [Fact]
    public void AnEmptyCurveIsNotActive()
    {
        Assert.False(new ParticleCurveFloat().IsActive);
        Assert.False(new ParticleCurveColor().IsActive);
    }

    [Fact]
    public void AConstantCurveHoldsEverywhere() =>
        Assert.Equal(5.0f, ParticleCurveFloat.Constant(5.0f).Evaluate(0.37f), 0.001f);

    [Fact]
    public void ACurveClampsOutsideItsKeys()
    {
        ParticleCurveFloat curve = ParticleCurveFloat.Linear(0.0f, 10.0f);
        Assert.Equal(0.0f, curve.Evaluate(0.0f), 0.001f);
        Assert.Equal(10.0f, curve.Evaluate(1.0f), 0.001f);
        Assert.Equal(0.0f, curve.Evaluate(-1.0f), 0.001f);
        Assert.Equal(10.0f, curve.Evaluate(2.0f), 0.001f);
        Assert.True((curve.Evaluate(0.5f) > 0.0f) && (curve.Evaluate(0.5f) < 10.0f));
    }

    [Fact]
    public void AFadeOutHoldsThenFalls()
    {
        ParticleCurveFloat curve = ParticleCurveFloat.FadeOut(1.0f, 0.75f);
        Assert.Equal(1.0f, curve.Evaluate(0.0f), 0.001f);
        Assert.Equal(1.0f, curve.Evaluate(0.5f), 0.001f);
        Assert.Equal(0.0f, curve.Evaluate(1.0f), 0.001f);
    }

    [Fact]
    public void ACurveDropsKeysPastItsCap()
    {
        ParticleCurveFloat curve = new ParticleCurveFloat();
        for (int i = 0; i < ParticleCurve.MaxKeys; i++)
        {
            Assert.True(curve.AddKey((float)i / ParticleCurve.MaxKeys, 1.0f));
        }

        // The cap is a cap, not an error: the ninth key is refused and the curve stays whole.
        Assert.False(curve.AddKey(1.0f, 2.0f));
        Assert.Equal(ParticleCurve.MaxKeys, curve.KeyCount);
    }

    [Fact]
    public void APointShapeSamplesTheOrigin()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random(1234);
        EmissionShape.Point().Sample(ref rng, out Float3 position, out _);
        Assert.Equal(0.0f, LengthSquared(position), 0.001f);
    }

    [Fact]
    public void ASphereSamplesInsideItsRadius()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random(1234);
        EmissionShape shape = EmissionShape.Sphere(2.0f);
        for (int i = 0; i < 200; i++)
        {
            shape.Sample(ref rng, out Float3 position, out Float3 direction);
            Assert.True(Length(position) <= 2.01f);
            Assert.Equal(1.0f, Length(direction), 0.01f);
        }
    }

    [Fact]
    public void ACircleIsFlatAndAnEdgeIsALine()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random();
        EmissionShape circle = EmissionShape.Circle(2.0f);
        EmissionShape edge = EmissionShape.Edge(3.0f);
        for (int i = 0; i < 64; i++)
        {
            circle.Sample(ref rng, out Float3 position, out _);
            Assert.Equal(0.0f, position.Y, 0.001f);
            Assert.True(Length(new Float3(position.X, 0.0f, position.Z)) <= 2.01f);

            edge.Sample(ref rng, out position, out _);
            Assert.Equal(0.0f, position.Y, 0.001f);
            Assert.Equal(0.0f, position.Z, 0.001f);
            Assert.True((position.X >= -3.01f) && (position.X <= 3.01f));
        }
    }

    [Fact]
    public void AnArcRestrictsTheAzimuth()
    {
        Diligent.Core.Random rng = new Diligent.Core.Random();
        EmissionShape shape = EmissionShape.Circle(1.0f, true);

        // A quarter turn puts every sample in the first quadrant.
        shape.Arc = 0.25f;
        for (int i = 0; i < 64; i++)
        {
            shape.Sample(ref rng, out Float3 position, out _);
            Assert.True(position.X >= -0.001f);
            Assert.True(position.Z >= -0.001f);
        }
    }

    [Fact]
    public void AFlipbookWalksItsGridOverLifetime()
    {
        FlipbookSettings flipbook = new FlipbookSettings
        {
            Enabled = true,
            Columns = 4,
            Rows = 4,
            OverLifetime = true,
        };

        Assert.True(flipbook.IsActive);
        Assert.Equal(16, flipbook.FrameCount);

        Float4 first = flipbook.FrameUV(0.0f, 0.0f);
        Assert.Equal(0.0f, first.X, 0.001f);
        Assert.Equal(0.0f, first.Y, 0.001f);
        Assert.Equal(0.25f, first.Z, 0.001f);
        Assert.Equal(0.25f, first.W, 0.001f);

        // Halfway is frame eight, which is the first cell of the third row.
        Float4 middle = flipbook.FrameUV(0.5f, 0.0f);
        Assert.Equal(0.0f, middle.X, 0.001f);
        Assert.Equal(0.5f, middle.Y, 0.001f);

        Float4 last = flipbook.FrameUV(0.999f, 0.0f);
        Assert.Equal(0.75f, last.X, 0.001f);
        Assert.Equal(0.75f, last.Y, 0.001f);
    }

    /// A particle's own start moves it along the sheet by that share of it, on from the start
    /// frame and wrapping: a quarter of a sixteen-cell sheet is four cells on.
    [Fact]
    public void AParticlesOwnStartOffsetsItsFrame()
    {
        FlipbookSettings flipbook = new FlipbookSettings
        {
            Enabled = true,
            Columns = 4,
            Rows = 4,
            OverLifetime = true,
            StartFrame = 1,
        };

        // Frame 1 + 4 = 5: the second cell of the second row.
        Float4 cell = flipbook.FrameUV(0.0f, 0.0f, 0.25f);
        Assert.Equal(0.25f, cell.X, 0.001f);
        Assert.Equal(0.25f, cell.Y, 0.001f);

        // Late in life, frame 15 + 1 + 4 wraps to 4: the first cell of the second row.
        Float4 wrapped = flipbook.FrameUV(0.99f, 0.0f, 0.25f);
        Assert.Equal(0.0f, wrapped.X, 0.001f);
        Assert.Equal(0.25f, wrapped.Y, 0.001f);
    }

    [Fact]
    public void ASingleFrameSheetIsNotAnAnimation()
    {
        FlipbookSettings flipbook = new FlipbookSettings
        {
            Enabled = true,
        };

        Assert.False(flipbook.IsActive);
    }
}
