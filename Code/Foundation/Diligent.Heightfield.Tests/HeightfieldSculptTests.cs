using System;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Heightfield.Tests.HeightfieldTests;

namespace Diligent.Heightfield.Tests;

/// The sculpt brushes: what they move, what they leave alone, and what they report.
public class HeightfieldSculptTests
{
    [Fact]
    public void RaiseLiftsTheCentreMostAndFallsOffToTheRim()
    {
        Heightfield field = MakeFlat();
        ulong version = field.Version;

        HeightfieldRegion region = HeightfieldSculpt.Raise(field, 0.0f, 0.0f, 20.0f, 10.0f);

        Assert.False(region.IsEmpty);

        // One re-upload signal per stroke step.
        Assert.Equal(version + 1, field.Version);

        // The centre is in the region.
        Assert.True(region.MinX <= 64);
        Assert.True(region.MaxX >= 64);

        float center = field.GetHeightAtGrid(64, 64);
        float partWay = field.GetHeightAtGrid(74, 64);

        // Full weight at the centre, and no more than the strength asked for.
        Assert.True(center > 9.0f);
        Assert.True(center <= 10.01f);
        Assert.True(partWay > 0.0f);

        // The cosine falloff raised the rim less.
        Assert.True(partWay < center);

        // Outside the radius, untouched.
        Assert.Equal(0.0f, field.GetHeightAtGrid(0, 0));
    }

    /// The reported rectangle covers what was ACTUALLY touched, which is a disc rather than the
    /// scan box around it, so the corners of the box stay out of it.
    [Fact]
    public void TheRegionCoversTheDiscRatherThanItsBox()
    {
        Heightfield field = MakeFlat();

        HeightfieldRegion region = HeightfieldSculpt.Raise(field, 0.0f, 0.0f, 20.0f, 10.0f);

        Assert.True(region.Width <= 41, string.Create(CultureInfo.InvariantCulture,
            $"the disc is 20 cells either side, got {region.Width}"));

        // And it is round.
        Assert.Equal(region.Width, region.Height);

        // The corner of the rectangle was never inside the disc.
        Assert.Equal(0.0f, field.GetHeightAtGrid(region.MinX, region.MinZ));
    }

    [Fact]
    public void ANegativeStrengthLowersAndClampsAtTheFloor()
    {
        Heightfield field = MakeFlat(30000);

        _ = HeightfieldSculpt.Raise(field, 0.0f, 0.0f, 20.0f, -1000.0f);

        // Clamped rather than wrapped.
        Assert.Equal(0, field.GetSample(64, 64));
    }

    /// And at the ceiling, which is the other end of the same clamp.
    [Fact]
    public void RaisingPastTheCeilingClamps()
    {
        Heightfield field = MakeFlat(30000);

        _ = HeightfieldSculpt.Raise(field, 0.0f, 0.0f, 20.0f, 1000.0f);
        Assert.Equal(65535, field.GetSample(64, 64));
    }

    [Fact]
    public void FlattenPullsTowardTheTarget()
    {
        Heightfield field = MakeFlat();
        Fill(field, field.WorldYToSample(80.0f));

        _ = HeightfieldSculpt.Flatten(field, 0.0f, 0.0f, 20.0f, 1.0f, 25.0f);

        // The centre reached it.
        Assert.True(Near(field.GetHeightAtGrid(64, 64), 25.0f, 0.5f));
        Assert.True(field.GetHeightAtGrid(64, 64) < 80.0f);

        // Outside the radius, untouched.
        Assert.True(Near(field.GetHeightAtGrid(0, 0), 80.0f));
    }

    /// A partial amount moves PART of the way, which is what makes a stroke build up over several
    /// steps rather than snapping.
    [Fact]
    public void APartialFlattenMovesPartWay()
    {
        Heightfield field = MakeFlat();
        Fill(field, field.WorldYToSample(80.0f));

        _ = HeightfieldSculpt.Flatten(field, 0.0f, 0.0f, 20.0f, 0.5f, 0.0f);

        float center = field.GetHeightAtGrid(64, 64);
        Assert.True((center > 30.0f) && (center < 50.0f), string.Create(
            CultureInfo.InvariantCulture, $"halfway from 80 to 0, got {center}"));
    }

    [Fact]
    public void SmoothReducesASpike()
    {
        Heightfield field = MakeFlat();
        field.SetSample(64, 64, field.WorldYToSample(90.0f));
        float before = field.GetHeightAtGrid(64, 64);

        _ = HeightfieldSculpt.Smooth(field, 0.0f, 0.0f, 20.0f, 1.0f);
        float after = field.GetHeightAtGrid(64, 64);

        // Pulled toward its flat neighbourhood.
        Assert.True(after < before);
        Assert.True(after >= 0.0f);
    }

    /// Smoothing a field that is ALREADY flat changes nothing, which is what says the
    /// neighbourhood average is the average and not a drift.
    [Fact]
    public void SmoothingAFlatFieldChangesNothing()
    {
        Heightfield field = MakeFlat(30000);

        _ = HeightfieldSculpt.Smooth(field, 0.0f, 0.0f, 20.0f, 1.0f);
        Assert.Equal(30000, field.GetSample(64, 64));
        Assert.Equal(30000, field.GetSample(70, 70));
    }

    /// A brush entirely off the grid touches nothing, and says so by NOT bumping the version: a
    /// re-upload signal for an edit that never happened is wasted bandwidth.
    [Fact]
    public void ABrushOffTheGridTouchesNothing()
    {
        Heightfield field = MakeFlat();
        ulong version = field.Version;

        HeightfieldRegion region =
            HeightfieldSculpt.Raise(field, 100000.0f, 100000.0f, 5.0f, 10.0f);

        Assert.True(region.IsEmpty);
        Assert.Equal(0, region.Width);
        Assert.Equal(0, region.Height);
        Assert.Equal(version, field.Version);
    }

    /// A radius of zero or less is the same: nothing to visit.
    [Fact]
    public void ANonPositiveRadiusTouchesNothing()
    {
        Heightfield field = MakeFlat();

        Assert.True(HeightfieldSculpt.Raise(field, 0.0f, 0.0f, 0.0f, 10.0f).IsEmpty);
        Assert.True(HeightfieldSculpt.Raise(field, 0.0f, 0.0f, -5.0f, 10.0f).IsEmpty);
        Assert.Equal(0, field.GetSample(64, 64));
    }

    /// An empty grid has nothing to sculpt, and answering rather than faulting is what lets a tool
    /// run against a field that failed to build.
    [Fact]
    public void SculptingAnEmptyGridIsInert()
    {
        Heightfield field = new Heightfield();

        Assert.True(HeightfieldSculpt.Raise(field, 0, 0, 10, 1).IsEmpty);
        Assert.True(HeightfieldSculpt.Flatten(field, 0, 0, 10, 1, 0).IsEmpty);
        Assert.True(HeightfieldSculpt.Smooth(field, 0, 0, 10, 1).IsEmpty);
        Assert.Equal(1ul, field.Version);
    }

    /// A brush overlapping the EDGE clips to the grid rather than reaching past it.
    [Fact]
    public void ABrushAtTheEdgeClipsToTheGrid()
    {
        Heightfield field = MakeFlat();

        // Centred on the low corner of the footprint.
        HeightfieldRegion region = HeightfieldSculpt.Raise(field, -64.0f, -64.0f, 20.0f, 10.0f);

        Assert.False(region.IsEmpty);
        Assert.Equal(0, region.MinX);
        Assert.Equal(0, region.MinZ);

        // The corner itself was raised.
        Assert.True(field.GetHeightAtGrid(0, 0) > 9.0f);
    }

    /// A 129 grid over a 128 by 128 world with a Y range of zero to a hundred, so the grid centre
    /// is (64, 64) and world units and grid cells are one to one.
    internal static Heightfield MakeFlat(ushort sample = 0)
    {
        Heightfield field = new Heightfield(129, new Float2(128.0f, 128.0f), 0.0f, 100.0f);
        Fill(field, sample);
        return field;
    }

    /// Every sample set to one value.
    ///
    /// The Beef wrote `for (var stored in ref field.Samples) stored = sample`, which is its
    /// by-reference iteration over a span. C# cannot bind a `foreach` variable by reference, so
    /// this indexes the span instead; it writes the same memory either way.
    private static void Fill(Heightfield field, ushort sample)
    {
        Span<ushort> samples = field.Samples;
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] = sample;
        }
    }
}
