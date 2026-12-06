using System;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Heightfield.Tests;

/// The grid and the sampling maths over it.
public class HeightfieldTests
{
    [Fact]
    public void OnlySquareGridsOfSixtyFourKPlusOneAreValid()
    {
        Assert.True(Heightfield.IsValidSize(65));
        Assert.True(Heightfield.IsValidSize(129));
        Assert.True(Heightfield.IsValidSize(257));
        Assert.True(Heightfield.IsValidSize(1025));

        // One short, then not 64k + 1, then too small.
        Assert.False(Heightfield.IsValidSize(64));
        Assert.False(Heightfield.IsValidSize(66));
        Assert.False(Heightfield.IsValidSize(1));
        Assert.False(Heightfield.IsValidSize(128));
    }

    /// What an importer resamples to, and never below the smallest legal grid.
    [Fact]
    public void TheNextValidSizeRoundsUp()
    {
        Assert.Equal(65, Heightfield.NextValidSize(1));

        // Already legal.
        Assert.Equal(65, Heightfield.NextValidSize(65));
        Assert.Equal(129, Heightfield.NextValidSize(66));
        Assert.Equal(129, Heightfield.NextValidSize(129));
        Assert.Equal(257, Heightfield.NextValidSize(200));
    }

    /// A default grid answers rather than faulting, which is what a failed build leaves.
    [Fact]
    public void AnEmptyGridIsInert()
    {
        Heightfield field = new Heightfield();

        Assert.True(field.IsEmpty);
        Assert.Equal(0, field.Size);
        Assert.Equal(0.0f, field.GetHeightAt(0.0f, 0.0f));
        Assert.Equal(new Float3(0.0f, 1.0f, 0.0f), field.GetNormalAt(0.0f, 0.0f));
        Assert.False(field.QueryRay(new Float3(0, 100, 0), new Float3(0, -1, 0), out _));
    }

    [Fact]
    public void ConstructionZeroesTheGridAndSamplesRoundTrip()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), -5.0f, 5.0f);

        Assert.False(field.IsEmpty);
        Assert.Equal(65, field.Size);
        Assert.Equal(65 * 65, field.Samples.Length);
        Assert.Equal(-5.0f, field.MinY);
        Assert.Equal(5.0f, field.MaxY);

        field.SetSample(3, 7, 40000);
        Assert.Equal(40000, field.GetSample(3, 7));

        // The neighbour was untouched.
        Assert.Equal(0, field.GetSample(4, 7));
    }

    /// Every instance has its OWN identity, which is what a GPU cache keys on: a freed grid's
    /// address can be handed to a fresh one, and every fresh grid starts at version one.
    [Fact]
    public void EveryGridHasItsOwnIdentity()
    {
        Heightfield first = new Heightfield(65, new Float2(64, 64), 0, 10);
        Heightfield second = new Heightfield(65, new Float2(64, 64), 0, 10);

        Assert.NotEqual(first.Uid, second.Uid);

        // And they both start at one.
        Assert.Equal(first.Version, second.Version);
    }

    [Fact]
    public void EditingBumpsTheVersion()
    {
        Heightfield field = new Heightfield(65, new Float2(64, 64), 0, 10);
        ulong before = field.Version;

        field.BumpVersion();
        Assert.Equal(before + 1, field.Version);
    }

    [Fact]
    public void QuantisationSpansTheWorldYRange()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);

        Assert.True(Near(field.SampleToWorldY(0.0f), 0.0f));
        Assert.True(Near(field.SampleToWorldY(65535.0f), 10.0f));
        Assert.True(Near(field.SampleToWorldY(32767.5f), 5.0f));

        Assert.Equal(0, field.WorldYToSample(0.0f));
        Assert.Equal(65535, field.WorldYToSample(10.0f));

        // Clamped below, and above.
        Assert.Equal(0, field.WorldYToSample(-1.0f));
        Assert.Equal(65535, field.WorldYToSample(99.0f));
    }

    /// A grid with no Y range at all quantises to the floor rather than dividing by zero.
    [Fact]
    public void AZeroYRangeQuantisesToTheFloor()
    {
        Heightfield field = new Heightfield(65, new Float2(64, 64), 5.0f, 5.0f);
        Assert.Equal(0, field.WorldYToSample(5.0f));
        Assert.Equal(5.0f, field.SampleToWorldY(65535.0f));
    }

    [Fact]
    public void GridPointHeightsAreExact()
    {
        Heightfield field = MakeRampX();

        Assert.True(Near(field.GetHeightAtGrid(0, 0), 0.0f));
        Assert.True(Near(field.GetHeightAtGrid(64, 0), 10.0f));
        Assert.True(Near(field.GetHeightAtGrid(32, 0), 5.0f));
    }

    [Fact]
    public void HeightsBetweenGridPointsInterpolate()
    {
        Heightfield field = MakeRampX();

        // World x of zero is the grid's centre column.
        Assert.True(Near(field.GetHeightAt(0.0f, 0.0f), 5.0f));
        Assert.True(Near(field.GetHeightAt(-32.0f, 0.0f), 0.0f));
        Assert.True(Near(field.GetHeightAt(32.0f, 0.0f), 10.0f));

        // Halfway between the low edge and the centre.
        Assert.True(Near(field.GetHeightAt(-16.0f, 0.0f), 2.5f));
    }

    /// Outside the footprint CLAMPS to the nearest edge rather than falling away, so a query off
    /// the side of the terrain still answers with the terrain's height.
    [Fact]
    public void SamplingClampsAtTheEdges()
    {
        Heightfield field = MakeRampX();

        Assert.True(Near(field.GetHeightAt(-1000.0f, 0.0f), 0.0f));
        Assert.True(Near(field.GetHeightAt(1000.0f, 0.0f), 10.0f));
    }

    [Fact]
    public void WorldAndGridCoordinatesRoundTrip()
    {
        Heightfield field = MakeRampX();

        float[] samples = [-32.0f, -10.0f, 0.0f, 15.5f, 32.0f];
        foreach (float wx in samples)
        {
            Float2 grid = field.WorldToGrid(wx, wx);
            Float2 world = field.GridToWorld(grid.X, grid.Y);
            Assert.True(Near(world.X, wx, 0.001f));
            Assert.True(Near(world.Y, wx, 0.001f));
        }

        // The footprint's corners are the grid's extremes.
        Float2 low = field.WorldToGrid(-32.0f, -32.0f);
        Assert.True(Near(low.X, 0.0f));
        Assert.True(Near(low.Y, 0.0f));
        Float2 high = field.WorldToGrid(32.0f, 32.0f);
        Assert.True(Near(high.X, 64.0f));
        Assert.True(Near(high.Y, 64.0f));
    }

    [Fact]
    public void AFlatFieldPointsUpAndARampTilts()
    {
        Heightfield flat = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        Span<ushort> samples = flat.Samples;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = 30000;
        }

        Float3 up = flat.GetNormalAt(0.0f, 0.0f);
        Assert.True(Near(up.X, 0.0f));
        Assert.True(Near(up.Y, 1.0f));
        Assert.True(Near(up.Z, 0.0f));

        Heightfield ramp = MakeRampX();

        Float3 tilted = ramp.GetNormalAt(0.0f, 0.0f);

        // The surface rises toward +X, so the normal leans to -X.
        Assert.True(tilted.X < 0.0f);
        Assert.True(tilted.Y > 0.0f);
        Assert.True(Near(tilted.Z, 0.0f));
    }

    [Fact]
    public void CellBoundsReportTheRangeOverABlock()
    {
        Heightfield field = MakeRampX();

        field.CellBounds(0, 0, 64, 64, out float wholeLow, out float wholeHigh);
        Assert.True(Near(wholeLow, 0.0f));
        Assert.True(Near(wholeHigh, 10.0f));

        // The first column is all zero.
        field.CellBounds(0, 0, 0, 64, out float firstLow, out float firstHigh);
        Assert.True(Near(firstLow, 0.0f));
        Assert.True(Near(firstHigh, 0.0f));

        // And the last is all ten.
        field.CellBounds(64, 0, 64, 64, out float lastLow, out float lastHigh);
        Assert.True(Near(lastLow, 10.0f));
        Assert.True(Near(lastHigh, 10.0f));
    }

    [Fact]
    public void AStraightDownRayHitsTheSurface()
    {
        Heightfield field = MakeRampX();

        Assert.True(field.QueryRay(new Float3(0.0f, 100.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), out float t));

        // The centre of the ramp.
        Assert.True(Near(100.0f - t, 5.0f, 0.05f));

        Assert.True(field.QueryRay(new Float3(31.9f, 100.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), out float edgeT));

        // And the tall edge.
        Assert.True(Near(100.0f - edgeT, 10.0f, 0.1f));
    }

    [Fact]
    public void ARayThatMissesTheFootprintReturnsNothing()
    {
        Heightfield field = MakeRampX();

        Assert.False(field.QueryRay(new Float3(1000.0f, 100.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), out _));

        // The footprint ends at 32.
        Assert.False(field.QueryRay(new Float3(32.5f, 100.0f, 0.0f),
            new Float3(0.0f, -1.0f, 0.0f), out _));

        // Pointing away from the surface.
        Assert.False(field.QueryRay(new Float3(0.0f, 100.0f, 0.0f),
            new Float3(0.0f, 1.0f, 0.0f), out _));
    }

    [Fact]
    public void AnAngledRayDescendsOntoTheRamp()
    {
        Heightfield field = MakeRampX();

        Assert.True(field.QueryRay(new Float3(-30.0f, 20.0f, 0.0f),
            new Float3(1.0f, -1.0f, 0.0f), out float t));

        const float unit = 0.70710678f;
        Float3 hit = new Float3(-30.0f + (unit * t), 20.0f - (unit * t), 0.0f);
        Assert.True(Near(hit.Y, field.GetHeightAt(hit.X, hit.Z), 0.05f));
    }

    /// A ray that STARTS below the surface hits immediately, rather than marching out the far side
    /// of the grid and reporting a miss.
    [Fact]
    public void ARayStartingUnderTheSurfaceHitsAtOnce()
    {
        Heightfield field = MakeRampX();

        Assert.True(field.QueryRay(new Float3(0.0f, 1.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            out float t));

        // At the entry point.
        Assert.True(Near(t, 0.0f));
    }

    internal static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// A 65 grid over a 64 by 64 world with a Y range of zero to ten, ramping along +X: the height
    /// at a point is then a known number rather than an assertion about itself.
    internal static Heightfield MakeRampX()
    {
        Heightfield field = new Heightfield(65, new Float2(64.0f, 64.0f), 0.0f, 10.0f);
        for (int z = 0; z < 65; z++)
        {
            for (int x = 0; x < 65; x++)
            {
                float t = x / 64.0f;
                field.SetSample(x, z, (ushort)((t * 65535.0f) + 0.5f));
            }
        }

        return field;
    }
}
