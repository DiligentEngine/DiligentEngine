using System;
using Xunit;

namespace Terrain.Tests;

/// The top four splat model and the brushes over it.
public class SplatWeightsTests
{
    /// An ALL ZERO raster is a valid pure base surface, so a fresh one needs no seeding.
    [Fact]
    public void AFreshRasterIsPureBase()
    {
        SplatWeights weights = new SplatWeights(8, 8);

        Assert.False(weights.IsEmpty);
        Assert.Equal(1u, weights.Version);
        Assert.Equal(255, weights.BaseWeight(4, 4));
        Assert.Equal(0, SlotSum(weights, 4, 4));
    }

    [Fact]
    public void AnEmptyRasterIsInert()
    {
        SplatWeights weights = new SplatWeights();

        Assert.True(weights.IsEmpty);
        Assert.True(SplatBrush.Paint(weights, 0.5f, 0.5f, 0.5f, 0.5f, 1, 1.0f).IsEmpty);
        Assert.True(SplatBrush.Erase(weights, 0.5f, 0.5f, 0.5f, 0.5f, 1.0f).IsEmpty);
        Assert.True(SplatBrush.Smooth(weights, 0.5f, 0.5f, 0.5f, 0.5f, 1.0f).IsEmpty);
        Assert.False(SplatBrush.RemapOnPaletteRemove(weights, 0));
        Assert.Equal(1u, weights.Version);
    }

    /// Every raster has its OWN identity, which is what the GPU cache keys on beside the
    /// version.
    [Fact]
    public void EveryRasterHasItsOwnIdentity()
    {
        SplatWeights first = new SplatWeights(4, 4);
        SplatWeights second = new SplatWeights(4, 4);
        Assert.NotEqual(first.Uid, second.Uid);
    }

    [Fact]
    public void PaintingRaisesTheLayerAndStaysConvex()
    {
        SplatWeights weights = new SplatWeights(32, 32);
        ulong version = weights.Version;

        SplatRegion region = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.25f, 0.25f, 7, 0.6f);

        Assert.False(region.IsEmpty);
        Assert.True(weights.Version > version);
        Assert.True(weights.WeightOfLayer(16, 16, 7) > 100);

        // The base is exactly what the slots left over.
        Assert.Equal(255 - SlotSum(weights, 16, 16), weights.BaseWeight(16, 16));
        AssertConvex(weights, region);
        Assert.Equal(0, SlotSum(weights, 0, 0));
    }

    /// Repeated full strength painting drives a texel to the ONE layer, which is what a
    /// stamp brush has to be able to reach.
    [Fact]
    public void RepeatedFullStrengthPaintingConverges()
    {
        SplatWeights weights = new SplatWeights(8, 8);
        for (int i = 0; i < 24; i++)
        {
            _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.9f, 0.9f, 3, 1.0f);
        }

        Assert.Equal(255, weights.WeightOfLayer(4, 4, 3));
        Assert.Equal(0, weights.BaseWeight(4, 4));
    }

    [Fact]
    public void PaintingASecondLayerFadesTheFirst()
    {
        SplatWeights weights = new SplatWeights(8, 8);
        for (int i = 0; i < 24; i++)
        {
            _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.9f, 0.9f, 1, 1.0f);
        }

        byte before = weights.WeightOfLayer(4, 4, 1);
        Assert.Equal(255, before);

        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.9f, 0.9f, 2, 0.5f);

        Assert.True(weights.WeightOfLayer(4, 4, 1) < before);
        Assert.True(weights.WeightOfLayer(4, 4, 2) > 0);
        Assert.True(SlotSum(weights, 4, 4) <= 255);
    }

    /// A FIFTH layer evicts the smallest slot, since the error that costs is bounded by the
    /// weight that was least visible anyway.
    [Fact]
    public void AFifthLayerEvictsTheSmallestSlot()
    {
        SplatWeights weights = new SplatWeights(4, 4);

        // Four distinct layers at descending strengths.
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 10, 0.50f);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 11, 0.40f);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 12, 0.30f);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 13, 0.20f);
        Assert.True(weights.WeightOfLayer(2, 2, 13) > 0);

        uint smallestLayer = 10;
        byte smallest = 255;
        for (uint layer = 10; layer <= 13; layer++)
        {
            byte weight = weights.WeightOfLayer(2, 2, layer);
            if (weight < smallest)
            {
                smallest = weight;
                smallestLayer = layer;
            }
        }

        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 42, 0.6f);

        Assert.True(weights.WeightOfLayer(2, 2, 42) > 0, "the new layer took a slot");
        Assert.Equal(0, weights.WeightOfLayer(2, 2, smallestLayer));
        Assert.True(SlotSum(weights, 2, 2) <= 255);
    }

    [Fact]
    public void ErasingFadesEverythingBackToBase()
    {
        SplatWeights weights = new SplatWeights(8, 8);
        for (int i = 0; i < 10; i++)
        {
            _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 0.9f, 0.9f, 5, 1.0f);
        }

        Assert.True(weights.BaseWeight(4, 4) < 40);

        for (int i = 0; i < 24; i++)
        {
            _ = SplatBrush.Erase(weights, 0.5f, 0.5f, 0.9f, 0.9f, 1.0f);
        }

        Assert.Equal(255, weights.BaseWeight(4, 4));
        Assert.Equal(0, SlotSum(weights, 4, 4));

        // A freed slot clears its index, so the top four keeps meaning the four largest.
        for (uint k = 0; k < SplatWeights.SlotCount; k++)
        {
            Assert.Equal(0, weights.SlotIndex(4, 4, k));
        }
    }

    /// A brush that changes nothing does NOT bump the version: a re-upload for an edit that
    /// never happened is wasted bandwidth.
    [Fact]
    public void ABrushThatChangesNothingLeavesTheVersion()
    {
        SplatWeights weights = new SplatWeights(8, 8);
        ulong version = weights.Version;

        Assert.True(SplatBrush.Erase(weights, 0.5f, 0.5f, 0.9f, 0.9f, 1.0f).IsEmpty,
            "erasing pure base changes nothing");
        Assert.Equal(version, weights.Version);

        Assert.True(SplatBrush.Paint(weights, 100.0f, 100.0f, 0.1f, 0.1f, 1, 1.0f).IsEmpty,
            "and a brush off the raster touches nothing");
        Assert.Equal(version, weights.Version);
    }

    /// The brush core SCALES: at a low strength the tool shrinks the flat core, so coverage
    /// grades across the radius rather than converging a flat half against a thin skirt.
    [Fact]
    public void TheBrushCoreScales()
    {
        SplatWeights hard = new SplatWeights(32, 32);
        _ = SplatBrush.Paint(hard, 0.5f, 0.5f, 0.25f, 0.25f, 1, 1.0f);

        SplatWeights soft = new SplatWeights(32, 32);
        _ = SplatBrush.Paint(soft, 0.5f, 0.5f, 0.25f, 0.25f, 1, 1.0f, 0.0f);

        Assert.Equal(255, hard.WeightOfLayer(16, 16, 1));
        Assert.True(soft.WeightOfLayer(16, 16, 1) >= 250,
            "the cosine is about one at the centre");

        // A third of the way out, inside the default core.
        byte hardMid = hard.WeightOfLayer(19, 16, 1);
        byte softMid = soft.WeightOfLayer(19, 16, 1);
        Assert.Equal(255, hardMid);
        Assert.True(softMid < 220, "and already grading without one");
        Assert.True(softMid > 60, "graded, not cut off");
    }

    /// Removing a palette layer FREES the slots naming it and shifts the rest down, so every
    /// surviving slot still names the layer it meant.
    [Fact]
    public void RemovingAPaletteLayerRemapsTheRest()
    {
        SplatWeights weights = new SplatWeights(4, 4);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 0, 0.4f);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 1, 0.4f);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 2, 0.4f);

        byte beforeTwo = weights.WeightOfLayer(2, 2, 2);
        ulong version = weights.Version;
        Assert.True(beforeTwo > 0);

        Assert.True(SplatBrush.RemapOnPaletteRemove(weights, 1));
        Assert.True(weights.Version > version);

        Assert.Equal(beforeTwo, weights.WeightOfLayer(2, 2, 1));
        Assert.True(SlotSum(weights, 2, 2) <= 255);
        Assert.Equal(255 - SlotSum(weights, 2, 2), weights.BaseWeight(2, 2));
    }

    /// Removing a layer nothing paints changes nothing.
    [Fact]
    public void RemovingAnUnusedLayerChangesNothing()
    {
        SplatWeights weights = new SplatWeights(4, 4);
        _ = SplatBrush.Paint(weights, 0.5f, 0.5f, 2.0f, 2.0f, 0, 0.5f);
        ulong version = weights.Version;

        Assert.False(SplatBrush.RemapOnPaletteRemove(weights, 9));
        Assert.Equal(version, weights.Version);
    }

    /// An imported raster whose channels drifted from a full 255 is RENORMALISED by the
    /// texel's own sum, so the shares are exact rather than dim.
    [Fact]
    public void TheImportRenormalisesByTheTexelSum()
    {
        // Sum 200, so the shares are a half to the base, three tenths and a fifth.
        byte[] raster = new byte[4 * 4 * 4];
        for (int t = 0; t < 16; t++)
        {
            raster[(t * 4) + 0] = 100;
            raster[(t * 4) + 1] = 60;
            raster[(t * 4) + 2] = 40;
            raster[(t * 4) + 3] = 0;
        }

        SplatWeights weights = SplatBrush.FromFixedLayerRaster(raster, 4, 4);

        Assert.False(weights.IsEmpty);
        Assert.Equal(77, weights.WeightOfLayer(1, 1, 0));
        Assert.Equal(51, weights.WeightOfLayer(1, 1, 1));
        Assert.Equal(0, weights.WeightOfLayer(1, 1, 2));

        byte baseShare = weights.BaseWeight(1, 1);
        Assert.True((baseShare >= 126) && (baseShare <= 128), $"half of 255, got {baseShare}");
    }

    [Fact]
    public void AnImportOfPureBaseStaysPureBase()
    {
        byte[] raster = new byte[4 * 4 * 4];
        for (int t = 0; t < 16; t++)
        {
            raster[(t * 4) + 0] = 255;
        }

        SplatWeights weights = SplatBrush.FromFixedLayerRaster(raster, 4, 4);

        Assert.Equal(255, weights.BaseWeight(2, 2));
        Assert.Equal(0, SlotSum(weights, 2, 2));
    }

    /// A raster whose bytes do not match its stated size imports as EMPTY rather than as
    /// whatever the mismatch happened to leave.
    [Fact]
    public void AMismatchedImportIsEmpty()
    {
        Assert.True(SplatBrush.FromFixedLayerRaster(new byte[10], 4, 4).IsEmpty);
        Assert.True(SplatBrush.FromFixedLayerRaster(default, 0, 0).IsEmpty);
    }

    // ---- smoothing ----

    /// Smoothing an already uniform region is a NO OP, which is what says the average really
    /// is the average and not a drift.
    [Fact]
    public void SmoothingAUniformRegionChangesNothing()
    {
        SplatWeights weights = new SplatWeights(16, 16);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                SetOneHot(weights, x, y, 3);
            }
        }

        ulong version = weights.Version;

        SplatRegion region = SplatBrush.Smooth(weights, 0.5f, 0.5f, 0.4f, 0.4f, 1.0f);

        Assert.True(region.IsEmpty);
        Assert.Equal(version, weights.Version);
        Assert.Equal(255, weights.WeightOfLayer(8, 8, 3));
    }

    [Fact]
    public void SmoothingFeathersAHardEdgeBothWays()
    {
        SplatWeights weights = new SplatWeights(16, 16);

        // The left half one layer, the right half pure base.
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                SetOneHot(weights, x, y, 2);
            }
        }

        ulong version = weights.Version;

        SplatRegion region = SplatBrush.Smooth(weights, 0.5f, 0.5f, 0.45f, 0.45f, 1.0f);

        Assert.False(region.IsEmpty);
        Assert.True(weights.Version > version);

        byte atEdge = weights.WeightOfLayer(7, 8, 2);
        byte bled = weights.WeightOfLayer(8, 8, 2);
        Assert.True((atEdge < 255) && (atEdge > 0), "the painted edge faded");
        Assert.True(bled > 0, "and the base beside it gained some");
        Assert.True(bled < atEdge);

        Assert.Equal(255, weights.WeightOfLayer(5, 8, 2));
        Assert.Equal(0, weights.WeightOfLayer(11, 8, 2));
        AssertConvex(weights, region);
    }

    /// Where a neighbourhood holds MORE than four layers, the four largest win and the tail
    /// falls to the base: the same least visible error rule the paint eviction follows.
    [Fact]
    public void SmoothingAcrossManyLayersKeepsTheTopFour()
    {
        SplatWeights weights = new SplatWeights(8, 8);

        // Nine distinct one hot layers, so every neighbourhood union exceeds four.
        byte layer = 10;
        for (int y = 3; y <= 5; y++)
        {
            for (int x = 3; x <= 5; x++)
            {
                SetOneHot(weights, x, y, layer++);
            }
        }

        SplatRegion region = SplatBrush.Smooth(weights, 0.5625f, 0.5625f, 0.3f, 0.3f, 1.0f);
        Assert.False(region.IsEmpty);

        for (int y = region.MinY; y <= region.MaxY; y++)
        {
            for (int x = region.MinX; x <= region.MaxX; x++)
            {
                Assert.True(SlotSum(weights, x, y) <= 255);
                for (uint k = 0; k < SplatWeights.SlotCount; k++)
                {
                    if (weights.SlotWeight(x, y, k) == 0)
                    {
                        Assert.Equal(0, weights.SlotIndex(x, y, k));
                    }
                }
            }
        }

        Assert.True(SlotSum(weights, 4, 4) < 255, "the dropped tail fell to the base");
        Assert.True(SlotSum(weights, 4, 4) > 0);
    }

    [Fact]
    public void SmoothingLeavesTexelsOutsideTheBrushAlone()
    {
        SplatWeights weights = new SplatWeights(32, 32);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                SetOneHot(weights, x, y, 1);
            }
        }

        SplatRegion region = SplatBrush.Smooth(weights, 0.5f, 0.5f, 0.15f, 0.15f, 1.0f);

        Assert.False(region.IsEmpty);
        Assert.True(region.MinX >= 10);
        Assert.True(region.MaxX <= 21);
        Assert.Equal(255, weights.WeightOfLayer(15, 2, 1));
        Assert.Equal(0, weights.WeightOfLayer(16, 2, 1));
    }

    /// Smoothing reads a SNAPSHOT, so the pass is order independent: smoothing an edge and
    /// then its mirror image gives mirrored results rather than a smear in the scan's
    /// direction.
    [Fact]
    public void SmoothingIsOrderIndependent()
    {
        SplatWeights leftPainted = new SplatWeights(16, 16);
        SplatWeights rightPainted = new SplatWeights(16, 16);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                SetOneHot(leftPainted, x, y, 2);
                SetOneHot(rightPainted, 15 - x, y, 2);
            }
        }

        _ = SplatBrush.Smooth(leftPainted, 0.5f, 0.5f, 0.45f, 0.45f, 1.0f);
        _ = SplatBrush.Smooth(rightPainted, 0.5f, 0.5f, 0.45f, 0.45f, 1.0f);

        for (int x = 0; x < 16; x++)
        {
            Assert.Equal(rightPainted.WeightOfLayer(15 - x, 8, 2),
                leftPainted.WeightOfLayer(x, 8, 2));
        }
    }

    /// What the slots hold at a texel, which with the base always comes to 255.
    private static int SlotSum(SplatWeights weights, int x, int y)
    {
        int sum = 0;
        for (uint k = 0; k < SplatWeights.SlotCount; k++)
        {
            sum += weights.SlotWeight(x, y, k);
        }

        return sum;
    }

    /// Authors a texel directly as one layer at full weight.
    private static void SetOneHot(SplatWeights weights, int x, int y, byte layer)
    {
        int at = weights.TexelOffset(x, y);
        weights.Indices[at] = layer;
        weights.Weights[at] = 255;
    }

    /// Convexity: nothing the brush touched can hold more than a whole texel's worth.
    private static void AssertConvex(SplatWeights weights, SplatRegion region)
    {
        for (int y = region.MinY; y <= region.MaxY; y++)
        {
            for (int x = region.MinX; x <= region.MaxX; x++)
            {
                Assert.True(SlotSum(weights, x, y) <= 255, $"texel {x},{y} exceeds one");
            }
        }
    }
}
