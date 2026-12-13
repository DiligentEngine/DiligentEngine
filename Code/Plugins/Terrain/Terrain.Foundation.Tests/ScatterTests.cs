using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Heightfield;
using Xunit;
using static Diligent.Core.Math;

namespace Terrain.Tests;

/// The scatter's contract: determinism per seed, density to count, the splat, slope and
/// height rules, normal alignment, the fade math, the chunk touch mapping and the cap.
public class ScatterTests
{
    /// One chunk of 64 quads.
    private const int Grid = 65;

    /// A metre per quad, so the chunk is 64 by 64 metres, which is 4096 square metres.
    private const float World = 64.0f;

    [Fact]
    public void ASeedGivesIdenticalInstancesAnotherChunkOrLayerDiffers()
    {
        Heightfield grid = MakeFlat(5.0f);
        TerrainChunk chunk = ChunkOf(grid);
        ScatterLayer layer = Uniform(0.25f);
        Guid ownerId = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        ulong seed = Scatter.ChunkSeed(ownerId, 0, 0, 0);

        ScatterResult a = new ScatterResult();
        ScatterResult b = new ScatterResult();
        Scatter.ScatterChunk(seed, chunk, grid, null, null, layer, AABB.Empty(), a);
        Scatter.ScatterChunk(seed, chunk, grid, null, null, layer, AABB.Empty(), b);
        Assert.NotEmpty(a.Transforms);
        Assert.True(SameTransforms(a.Transforms, b.Transforms));

        // Every instance sits ON the surface, inside the chunk footprint.
        foreach (Float4x4 m in a.Transforms)
        {
            Assert.Equal(5.0f, m[3, 1], 0.05f);
            Assert.True(m[3, 0] >= chunk.Bounds.Min.X);
            Assert.True(m[3, 0] <= chunk.Bounds.Max.X);
            Assert.True(m[3, 2] >= chunk.Bounds.Min.Z);
            Assert.True(m[3, 2] <= chunk.Bounds.Max.Z);
        }

        // The seed IS the identity: a neighbouring chunk, another slot on the same entity, or
        // another entity all scatter differently.
        Assert.NotEqual(seed, Scatter.ChunkSeed(ownerId, 0, 1, 0));
        Assert.NotEqual(seed, Scatter.ChunkSeed(ownerId, 0, 0, 1));
        Assert.NotEqual(seed, Scatter.ChunkSeed(ownerId, 1, 0, 0));
        Assert.NotEqual(seed,
            Scatter.ChunkSeed(new Guid(9, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), 0, 0, 0));

        ScatterResult c = new ScatterResult();
        Scatter.ScatterChunk(Scatter.ChunkSeed(ownerId, 0, 1, 0), chunk, grid, null, null, layer,
            AABB.Empty(), c);
        Assert.False(SameTransforms(a.Transforms, c.Transforms));
    }

    [Fact]
    public void DensityScalesTheCandidateCountAndTheCapStopsPlacingWhenFull()
    {
        Heightfield grid = MakeFlat(1.0f);
        TerrainChunk chunk = ChunkOf(grid);

        ScatterResult one = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, null, Uniform(0.25f), AABB.Empty(), one);
        ScatterResult two = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, null, Uniform(0.5f), AABB.Empty(), two);

        // A quarter per square metre over 4096, and Uniform on a flat field keeps every one.
        Assert.Equal(1024u, one.CandidateCount);
        Assert.Equal(2048u, two.CandidateCount);
        Assert.Equal(1024, one.Transforms.Count);
        Assert.Equal(2048, two.Transforms.Count);
        Assert.False(one.DensityClamped);
        Assert.Equal(0.25f, one.EffectiveDensity, 0.0001f);

        // Over budget: the loop stops once the chunk holds the cap, and the reported density
        // is what the chunk actually carries.
        ScatterLayer dense = Uniform(10.0f);
        dense.MaxInstancesPerChunk = 4096;
        ScatterResult capped = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, null, dense, AABB.Empty(), capped);
        Assert.Equal(4096u, capped.CandidateCount);
        Assert.True(capped.DensityClamped);
        Assert.Equal(1.0f, capped.EffectiveDensity, 0.0001f);
        Assert.Equal(4096, capped.Transforms.Count);

        // And what it kept is a PREFIX of the uncapped set: the candidate stream is stable, so
        // raising the cap only ever appends.
        ScatterLayer roomy = Uniform(10.0f);
        roomy.MaxInstancesPerChunk = 1 << 20;
        ScatterResult full = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, null, roomy, AABB.Empty(), full);
        Assert.True(full.Transforms.Count > 4096);
        for (int i = 0; i < 4096; i++)
        {
            Assert.Equal(capped.Transforms[i], full.Transforms[i]);
        }

        // Nothing to do: no density at all.
        ScatterResult none = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, null, Uniform(0.0f), AABB.Empty(), none);
        Assert.Empty(none.Transforms);

        // A layer whose cap is nought holds nothing however dense it is.
        ScatterLayer noRoom = Uniform(1.0f);
        noRoom.MaxInstancesPerChunk = 0;
        Scatter.ScatterChunk(7, chunk, grid, null, null, noRoom, AABB.Empty(), none);
        Assert.Empty(none.Transforms);
    }

    /// The cap counts PLACED instances rather than candidates, so a painted patch covering a
    /// slice of the chunk grows at the layer's own density.
    ///
    /// The cap used to scale the density over the WHOLE chunk area before the mask was even
    /// consulted, so a small patch could never reach the density the layer asked for.
    [Fact]
    public void ACappedLayerStillGrowsAPaintedPatchAtItsFullDensity()
    {
        Heightfield grid = MakeFlat(1.0f);
        TerrainChunk chunk = ChunkOf(grid);

        // A quarter of the footprint painted, which is 1024 of the chunk's 4096 square metres.
        VegetationMask quarter = new VegetationMask(32, 32, 1);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                quarter.SetDensity(0, x, y, 255);
            }
        }

        ScatterLayer patch = new ScatterLayer
        {
            Placement = VegetationPlacement.Mask,
            MaskPlane = 0,
            Density = 2.0f,
            MaxSlopeDegrees = 90.0f,
            MaxInstancesPerChunk = 4096,
        };

        ScatterResult grown = new ScatterResult();
        Scatter.ScatterChunk(7, chunk, grid, null, quarter, patch, AABB.Empty(), grown);
        Assert.Equal(8192u, grown.CandidateCount);
        Assert.False(grown.DensityClamped, "the patch never filled the cap");
        Assert.Equal(2.0f, grown.EffectiveDensity, 0.0001f);

        // Two per square metre over the painted 1024, not the one per metre the old scaling
        // would have left.
        Assert.True(grown.Transforms.Count > 1800);
        Assert.True(grown.Transforms.Count < 2300);

        // A cap below that fills the patch to exactly the cap, and every one is inside it.
        patch.MaxInstancesPerChunk = 512;
        Scatter.ScatterChunk(7, chunk, grid, null, quarter, patch, AABB.Empty(), grown);
        Assert.Equal(512, grown.Transforms.Count);
        Assert.True(grown.DensityClamped);
        Assert.True(grown.CandidateCount < 8192, "it stopped before the stream ran out");
        foreach (Float4x4 m in grown.Transforms)
        {
            Assert.True(m[3, 0] < 0.0f);
            Assert.True(m[3, 2] < 0.0f);
        }
    }

    [Fact]
    public void TheSplatRuleGrowsOnlyWhereTheShareClearsTheThreshold()
    {
        Heightfield grid = MakeFlat(2.0f);
        TerrainChunk chunk = ChunkOf(grid);
        SplatWeights splat = MakeHalfSplat();

        ScatterLayer grass = new ScatterLayer
        {
            Placement = VegetationPlacement.Splat,
            SplatLayer = 0,
            SplatThreshold = 0.25f,
            Density = 0.5f,
            MaxSlopeDegrees = 90.0f,
        };

        ScatterResult painted = new ScatterResult();
        Scatter.ScatterChunk(3, chunk, grid, splat, null, grass, AABB.Empty(), painted);
        Assert.NotEmpty(painted.Transforms);

        // Roughly half the candidates: the painted half at share one keeps every one of them.
        Assert.True(painted.Transforms.Count > (int)painted.CandidateCount / 3);
        Assert.True(painted.Transforms.Count < (int)painted.CandidateCount * 2 / 3);
        foreach (Float4x4 m in painted.Transforms)
        {
            Assert.True(m[3, 0] < 0.0f, "only on the painted half");
        }

        // The base layer is the complement.
        ScatterLayer baseLayer = grass;
        baseLayer.SplatLayer = ScatterLayer.SplatBaseLayer;
        ScatterResult unpainted = new ScatterResult();
        Scatter.ScatterChunk(3, chunk, grid, splat, null, baseLayer, AABB.Empty(), unpainted);
        Assert.NotEmpty(unpainted.Transforms);
        foreach (Float4x4 m in unpainted.Transforms)
        {
            Assert.True(m[3, 0] > 0.0f);
        }

        // A layer nobody painted, a threshold above every share, or no splat at all: nothing.
        ScatterLayer rocks = grass;
        rocks.SplatLayer = 3;
        ScatterResult none = new ScatterResult();
        Scatter.ScatterChunk(3, chunk, grid, splat, null, rocks, AABB.Empty(), none);
        Assert.Empty(none.Transforms);

        ScatterLayer strict = grass;
        strict.SplatThreshold = 1.5f;
        Scatter.ScatterChunk(3, chunk, grid, splat, null, strict, AABB.Empty(), none);
        Assert.Empty(none.Transforms);
        Scatter.ScatterChunk(3, chunk, grid, null, null, grass, AABB.Empty(), none);
        Assert.Empty(none.Transforms);

        // The share IS the sampled weight.
        Assert.Equal(1.0f, Scatter.PlacementShareAt(grass, grid, splat, null, -16.0f, 0.0f),
            0.001f);
        Assert.Equal(0.0f, Scatter.PlacementShareAt(grass, grid, splat, null, 16.0f, 0.0f),
            0.001f);
        Assert.Equal(1.0f, Scatter.PlacementShareAt(baseLayer, grid, splat, null, 16.0f, 0.0f),
            0.001f);
    }

    [Fact]
    public void TheSlopeLimitAndTheHeightWindowReject()
    {
        // A ramp rising 32 metres over 64: a slope of about 26.6 degrees everywhere.
        Heightfield ramp = MakeRamp(32.0f);
        TerrainChunk chunk = ChunkOf(ramp);

        ScatterLayer gentle = Uniform(0.25f);

        // The limit sits under the ramp's slope everywhere: the central difference halves at
        // the clamped x edges, about 13.3 degrees there, so ten keeps rejecting at the rim too.
        gentle.MaxSlopeDegrees = 10.0f;
        ScatterResult none = new ScatterResult();
        Scatter.ScatterChunk(11, chunk, ramp, null, null, gentle, AABB.Empty(), none);
        Assert.Empty(none.Transforms);

        ScatterLayer steep = Uniform(0.25f);
        steep.MaxSlopeDegrees = 35.0f;
        ScatterResult all = new ScatterResult();
        Scatter.ScatterChunk(11, chunk, ramp, null, null, steep, AABB.Empty(), all);
        Assert.Equal((int)all.CandidateCount, all.Transforms.Count);

        // The height window: only the band eight to sixteen metres up the ramp.
        ScatterLayer band = steep;
        band.HeightRange = new Float2(8.0f, 16.0f);
        ScatterResult banded = new ScatterResult();
        Scatter.ScatterChunk(11, chunk, ramp, null, null, band, AABB.Empty(), banded);
        Assert.NotEmpty(banded.Transforms);
        Assert.True(banded.Transforms.Count < all.Transforms.Count);
        foreach (Float4x4 m in banded.Transforms)
        {
            Assert.True(m[3, 1] >= 8.0f - 0.05f);
            Assert.True(m[3, 1] <= 16.0f + 0.05f);
        }
    }

    [Fact]
    public void AlignToNormalTiltsEachInstanceAndTheScaleIsUniform()
    {
        Heightfield ramp = MakeRamp(32.0f);
        TerrainChunk chunk = ChunkOf(ramp);

        // The ramp's normal.
        Float3 expected = Normalized(new Float3(-0.5f, 1.0f, 0.0f));

        ScatterLayer flat = Uniform(0.05f);
        flat.ScaleRange = new Float2(2.0f, 2.0f);
        ScatterResult upright = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, ramp, null, null, flat, AABB.Empty(), upright);
        Assert.NotEmpty(upright.Transforms);
        foreach (Float4x4 m in upright.Transforms)
        {
            Float3 up = Row(m, 1);

            // The uniform scale.
            Assert.Equal(2.0f, Length(up), 0.005f);
            Assert.Equal(1.0f, Normalized(up).Y, 0.005f);
        }

        ScatterLayer aligned = flat;
        aligned.AlignToNormal = true;
        ScatterResult tilted = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, ramp, null, null, aligned, AABB.Empty(), tilted);

        // The same candidates and the same keeps.
        Assert.Equal(upright.Transforms.Count, tilted.Transforms.Count);
        foreach (Float4x4 m in tilted.Transforms)
        {
            Float3 up = Normalized(Row(m, 1));

            // Inside the rim the central difference is the true slope.
            if (System.Math.Abs(m[3, 0]) < 31.0f)
            {
                Assert.Equal(1.0f, Dot(up, expected), 0.02f);
            }

            // Still a right handed orthonormal frame at scale two.
            Float3 x = Row(m, 0);
            Float3 z = Row(m, 2);
            Assert.Equal(2.0f, Length(x), 0.005f);
            Assert.Equal(0.0f, Dot(Normalized(x), up), 0.02f);
            Assert.Equal(0.0f, Dot(Normalized(z), up), 0.02f);
            Assert.Equal(1.0f, Dot(Cross(Normalized(x), up), Normalized(z)), 0.02f);
        }
    }

    [Fact]
    public void TheMeshExtentGrowsTheChunkBoundsByTheLargestScale()
    {
        Heightfield grid = MakeFlat(3.0f);
        TerrainChunk chunk = ChunkOf(grid);
        ScatterLayer layer = Uniform(0.1f);
        layer.ScaleRange = new Float2(1.0f, 3.0f);
        AABB blade = AABB.FromCenterExtents(new Float3(0.0f, 0.5f, 0.0f),
            new Float3(0.1f, 0.5f, 0.1f));

        ScatterResult r = new ScatterResult();
        Scatter.ScatterChunk(9, chunk, grid, null, null, layer, blade, r);
        Assert.NotEmpty(r.Transforms);

        // The reach is the extent length plus the centre length, times the largest scale.
        float grow = (Length(new Float3(0.1f, 0.5f, 0.1f)) + 0.5f) * 3.0f;
        Assert.Equal(chunk.Bounds.Min.X - grow, r.LocalBounds.Min.X, 0.01f);
        Assert.Equal(chunk.Bounds.Max.Y + grow, r.LocalBounds.Max.Y, 0.01f);

        ScatterResult bare = new ScatterResult();
        Scatter.ScatterChunk(9, chunk, grid, null, null, layer, AABB.Empty(), bare);
        Assert.Equal(chunk.Bounds.Min.X, bare.LocalBounds.Min.X, 0.01f);
    }

    [Fact]
    public void TheFadeIsFullInsideZeroBeyondAndThePrefixIsACount()
    {
        Assert.Equal(1.0f, Scatter.DensityAtDistance(0.0f, 40.0f, 80.0f));
        Assert.Equal(1.0f, Scatter.DensityAtDistance(40.0f, 40.0f, 80.0f));
        Assert.Equal(0.0f, Scatter.DensityAtDistance(80.0f, 40.0f, 80.0f));
        Assert.Equal(0.0f, Scatter.DensityAtDistance(500.0f, 40.0f, 80.0f));
        Assert.Equal(0.5f, Scatter.DensityAtDistance(60.0f, 40.0f, 80.0f), 0.001f);

        float previous = 1.0f;
        for (float d = 40.0f; d <= 80.0f; d += 1.0f)
        {
            float now = Scatter.DensityAtDistance(d, 40.0f, 80.0f);
            Assert.True(now <= previous);
            previous = now;
        }

        // A degenerate window is a hard cut at the end.
        Assert.Equal(1.0f, Scatter.DensityAtDistance(79.0f, 80.0f, 80.0f));
        Assert.Equal(0.0f, Scatter.DensityAtDistance(80.0f, 80.0f, 80.0f));

        Assert.Equal(1000u, Scatter.FadePrefix(1000, 1.0f));
        Assert.Equal(0u, Scatter.FadePrefix(1000, 0.0f));
        Assert.Equal(500u, Scatter.FadePrefix(1000, 0.5f));
        Assert.Equal(1000u, Scatter.FadePrefix(1000, 2.0f));
        Assert.Equal(2u, Scatter.FadePrefix(3, 0.5f));
        Assert.Equal(0u, Scatter.FadePrefix(0, 0.5f));
    }

    [Fact]
    public void ChunksTouchedByMapsAGridRegionToTheChunksSharingItsSamples()
    {
        List<uint> touched = [];

        // A 257 sample grid: four by four chunks.
        HeightfieldRegion inside = new HeightfieldRegion
        {
            MinX = 10,
            MaxX = 20,
            MinZ = 70,
            MaxZ = 80,
        };

        Scatter.ChunksTouchedBy(inside, 4, touched);
        Assert.Single(touched);

        // Chunk (0, 1).
        Assert.Equal(4u, touched[0]);

        // A region ending ON the shared boundary sample touches both chunks.
        touched.Clear();
        HeightfieldRegion edge = new HeightfieldRegion
        {
            MinX = 60,
            MaxX = 64,
            MinZ = 5,
            MaxZ = 6,
        };

        Scatter.ChunksTouchedBy(edge, 4, touched);
        Assert.Equal(2, touched.Count);
        Assert.Equal(0u, touched[0]);
        Assert.Equal(1u, touched[1]);

        // A region starting on a boundary sample touches the chunk before it too.
        touched.Clear();
        HeightfieldRegion corner = new HeightfieldRegion
        {
            MinX = 64,
            MaxX = 64,
            MinZ = 64,
            MaxZ = 64,
        };

        Scatter.ChunksTouchedBy(corner, 4, touched);
        Assert.Equal(4, touched.Count);

        // It APPENDS uniquely: the same region again adds nothing, nor does an empty one.
        Scatter.ChunksTouchedBy(corner, 4, touched);
        Assert.Equal(4, touched.Count);
        Scatter.ChunksTouchedBy(new HeightfieldRegion(), 4, touched);
        Assert.Equal(4, touched.Count);

        // Clamped to the grid.
        touched.Clear();
        HeightfieldRegion beyond = new HeightfieldRegion
        {
            MinX = 250,
            MaxX = 400,
            MinZ = 0,
            MaxZ = 0,
        };

        Scatter.ChunksTouchedBy(beyond, 4, touched);
        Assert.Single(touched);
        Assert.Equal(3u, touched[0]);
    }

    [Fact]
    public void TheScatterHashCoversTheScatterParametersNotTheDrawState()
    {
        ScatterLayer a = new ScatterLayer();
        ScatterLayer b = a;
        Assert.Equal(VegetationLayers.LayerScatterHash(a), VegetationLayers.LayerScatterHash(b));
        b.Density = 3.0f;
        Assert.NotEqual(VegetationLayers.LayerScatterHash(a),
            VegetationLayers.LayerScatterHash(b));

        // The fade and the shadow flag are draw time, so they never regrow.
        b = a;
        b.FadeEnd = 200.0f;
        b.CastShadows = true;
        Assert.Equal(VegetationLayers.LayerScatterHash(a), VegetationLayers.LayerScatterHash(b));

        foreach (VegetationPlacement p in new[]
            { VegetationPlacement.Uniform, VegetationPlacement.Mask })
        {
            b = a;
            b.Placement = p;
            Assert.NotEqual(VegetationLayers.LayerScatterHash(a),
                VegetationLayers.LayerScatterHash(b));
        }
    }

    /// A painted mask grows where it has density, and carves a splat layer when the two
    /// multiply. The splat threshold gates only the splat modes: a mask's density IS its
    /// share, so a faint paint thins rather than disappearing.
    [Fact]
    public void TheMaskPlacementGrowsWhereThePlaneHasDensity()
    {
        Heightfield grid = MakeFlat(1.0f);
        TerrainChunk chunk = ChunkOf(grid);

        // Full density over the left half of the footprint, on plane one.
        VegetationMask mask = new VegetationMask(32, 32, 2);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                mask.SetDensity(1, x, y, 255);
            }
        }

        ScatterLayer layer = Uniform(0.25f);
        layer.Placement = VegetationPlacement.Mask;
        layer.MaskPlane = 1;

        ScatterResult painted = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, grid, null, mask, layer, AABB.Empty(), painted);
        Assert.NotEmpty(painted.Transforms);
        foreach (Float4x4 m in painted.Transforms)
        {
            Assert.True(m[3, 0] < 0.0f, "only where the plane is painted");
        }

        // An unpainted plane grows nothing, and neither does a missing mask.
        ScatterLayer other = layer;
        other.MaskPlane = 0;
        ScatterResult none = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, grid, null, mask, other, AABB.Empty(), none);
        Assert.Empty(none.Transforms);
        Scatter.ScatterChunk(5, chunk, grid, null, null, layer, AABB.Empty(), none);
        Assert.Empty(none.Transforms);

        // A HALF density plane thins rather than disappearing: the threshold is a splat rule.
        VegetationMask faint = new VegetationMask(32, 32, 1);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                faint.SetDensity(0, x, y, 128);
            }
        }

        ScatterLayer half = Uniform(0.25f);
        half.Placement = VegetationPlacement.Mask;
        half.MaskPlane = 0;

        // Ignored for a mask.
        half.SplatThreshold = 0.9f;
        ScatterResult thinned = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, grid, null, faint, half, AABB.Empty(), thinned);
        Assert.NotEmpty(thinned.Transforms);
        Assert.True(thinned.Transforms.Count < (int)thinned.CandidateCount * 3 / 4);
        Assert.True(thinned.Transforms.Count > (int)thinned.CandidateCount / 4);

        // SplatTimesMask is the PRODUCT: the painted splat half carved by the mask half.
        SplatWeights splat = MakeHalfSplat();
        ScatterLayer carved = Uniform(0.5f);
        carved.Placement = VegetationPlacement.SplatTimesMask;
        carved.SplatLayer = 0;
        carved.SplatThreshold = 0.25f;
        carved.MaskPlane = 0;

        // The mask covers the upper half of the footprint.
        VegetationMask band = new VegetationMask(32, 32, 1);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 32; x++)
            {
                band.SetDensity(0, x, y, 255);
            }
        }

        ScatterResult product = new ScatterResult();
        Scatter.ScatterChunk(5, chunk, grid, splat, band, carved, AABB.Empty(), product);
        Assert.NotEmpty(product.Transforms);
        foreach (Float4x4 m in product.Transforms)
        {
            Assert.True(m[3, 0] < 0.0f, "inside the painted splat half");
            Assert.True(m[3, 2] < 0.0f, "and inside the masked band");
        }

        // Either side missing makes the product nothing.
        Scatter.ScatterChunk(5, chunk, grid, null, band, carved, AABB.Empty(), none);
        Assert.Empty(none.Transforms);
        Scatter.ScatterChunk(5, chunk, grid, splat, null, carved, AABB.Empty(), none);
        Assert.Empty(none.Transforms);
    }

    /// The brush stamp: a deterministic count inside the disc, and each rejection rule.
    [Fact]
    public void ASeededStampPlacesInsideTheDiscAndTheRulesReject()
    {
        Heightfield grid = MakeFlat(2.0f);

        ScatterLayer rocks = Uniform(0.0f);
        rocks.ScaleRange = new Float2(1.0f, 1.0f);
        rocks.MaxSlopeDegrees = 90.0f;
        AABB rock = AABB.FromCenterExtents(new Float3(0, 0.5f, 0), new Float3(0.5f, 0.5f, 0.5f));

        List<Float4x4> a = [];
        Scatter.StampResult placed = Scatter.ScatterStamp(99, grid, rocks, rock, 4.0f, -3.0f,
            6.0f, 0.5f, 1.0f, 0.0f, default, null, a);

        // Half a rock per square metre over a disc of six metres, and flat, unspaced and
        // unblocked, so every candidate lands.
        Assert.Equal(57u, placed.Candidates);
        Assert.Equal(57u, placed.Placed);
        Assert.Equal(57, a.Count);
        foreach (Float4x4 m in a)
        {
            float dx = m[3, 0] - 4.0f;
            float dz = m[3, 2] + 3.0f;
            Assert.True(((dx * dx) + (dz * dz)) <= (36.0f + 0.001f), "inside the disc");
            Assert.Equal(2.0f, m[3, 1], 0.01f);
        }

        // The same seed places the same instances and another seed does not; the amount scales
        // the count.
        List<Float4x4> b = [];
        _ = Scatter.ScatterStamp(99, grid, rocks, rock, 4.0f, -3.0f, 6.0f, 0.5f, 1.0f, 0.0f,
            default, null, b);
        Assert.True(SameTransforms(a, b));

        List<Float4x4> c = [];
        _ = Scatter.ScatterStamp(100, grid, rocks, rock, 4.0f, -3.0f, 6.0f, 0.5f, 1.0f, 0.0f,
            default, null, c);
        Assert.False(SameTransforms(a, c));

        List<Float4x4> half = [];
        Assert.Equal(28u, Scatter.ScatterStamp(99, grid, rocks, rock, 4.0f, -3.0f, 6.0f, 0.5f,
            0.5f, 0.0f, default, null, half).Candidates);

        // Spacing: a rock of about 0.87 metres of radius at a spacing of two keeps the props
        // some 1.7 metres apart, so far fewer land and none of them is within reach of one
        // that was already there.
        List<Float4x4> spaced = [];
        Scatter.StampResult spacedResult = Scatter.ScatterStamp(99, grid, rocks, rock, 4.0f,
            -3.0f, 6.0f, 2.0f, 1.0f, 2.0f, a.ToArray(), null, spaced);
        Assert.True(spacedResult.RejectedSpacing > 0);
        Assert.Equal(spacedResult.Candidates, spacedResult.Placed + spacedResult.RejectedSpacing);

        float reach = 2.0f * Length(rock.Extents());
        foreach (Float4x4 m in spaced)
        {
            foreach (Float4x4 e in a)
            {
                float dx = m[3, 0] - e[3, 0];
                float dz = m[3, 2] - e[3, 2];
                Assert.True(((dx * dx) + (dz * dz)) >= ((reach * reach) - 0.001f), "kept apart");
            }
        }

        // The blocked query, which the editor wires to the physics world's overlap.
        List<Float4x4> blocked = [];
        Scatter.StampResult blockedResult = Scatter.ScatterStamp(99, grid, rocks, rock, 4.0f,
            -3.0f, 6.0f, 0.5f, 1.0f, 0.0f, default, (position, radius) => position.X > 4.0f,
            blocked);
        Assert.True(blockedResult.RejectedBlocked > 0);
        Assert.Equal(blockedResult.Candidates,
            blockedResult.Placed + blockedResult.RejectedBlocked);
        foreach (Float4x4 m in blocked)
        {
            Assert.True(m[3, 0] <= 4.0f, "nothing lands where the query says no");
        }

        // The slope rule: a steep ramp under a tight limit places nothing.
        Heightfield ramp = MakeRamp(32.0f);
        ScatterLayer gentle = rocks;
        gentle.MaxSlopeDegrees = 10.0f;
        List<Float4x4> none = [];
        Scatter.StampResult noneResult = Scatter.ScatterStamp(5, ramp, gentle, rock, 0.0f, 0.0f,
            6.0f, 0.5f, 1.0f, 0.0f, default, null, none);
        Assert.Empty(none);
        Assert.Equal(noneResult.Candidates, noneResult.RejectedRules);

        // The eraser takes what is inside the disc and leaves the rest in order.
        List<Float4x4> field = [.. a];
        uint removed = Scatter.EraseInstancesInDisc(field, 4.0f, -3.0f, 3.0f);
        Assert.True(removed > 0);
        Assert.Equal(a.Count, field.Count + (int)removed);
        foreach (Float4x4 m in field)
        {
            float dx = m[3, 0] - 4.0f;
            float dz = m[3, 2] + 3.0f;
            Assert.True(((dx * dx) + (dz * dz)) > 9.0f, "what is left is outside the disc");
        }

        Assert.Equal(0u, Scatter.EraseInstancesInDisc(field, 100.0f, 100.0f, 1.0f));

        // Degenerate inputs place nothing.
        Assert.Equal(0u, Scatter.ScatterStamp(1, grid, rocks, rock, 0, 0, 0.0f, 1.0f, 1.0f, 0.0f,
            default, null, none).Candidates);
        Assert.Equal(0u, Scatter.ScatterStamp(1, grid, rocks, rock, 0, 0, 5.0f, 0.0f, 1.0f, 0.0f,
            default, null, none).Candidates);
    }

    /// A CUT cell has no surface, so nothing grows over it and no prop stands on it: the same
    /// rule the renderer's indices and the physics body follow.
    [Fact]
    public void NothingGrowsOverACutCell()
    {
        Heightfield grid = MakeFlat(2.0f);
        TerrainChunk chunk = ChunkOf(grid);

        ScatterLayer grass = Uniform(2.0f);
        grass.MaxSlopeDegrees = 90.0f;

        ScatterResult before = new ScatterResult();
        Scatter.ScatterChunk(9, chunk, grid, null, null, grass, AABB.Empty(), before);
        Assert.NotEmpty(before.Transforms);

        // Cut the whole grid: the placement share is nought everywhere, so nothing is placed.
        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                grid.SetHole(x, z, true);
            }
        }

        ScatterResult after = new ScatterResult();
        Scatter.ScatterChunk(9, chunk, grid, null, null, grass, AABB.Empty(), after);
        Assert.Empty(after.Transforms);
        Assert.Equal(0.0f, Scatter.PlacementShareAt(grass, grid, null, null, 0.0f, 0.0f));

        // And the prop stamp rejects every candidate for the same reason, counting them as a
        // rules rejection rather than silently placing none.
        ScatterLayer rocks = grass;
        rocks.ScaleRange = new Float2(1.0f, 1.0f);
        List<Float4x4> props = [];
        Scatter.StampResult stamp = Scatter.ScatterStamp(3, grid, rocks, AABB.Empty(), 0.0f, 0.0f,
            6.0f, 0.5f, 1.0f, 0.0f, default, null, props);
        Assert.Empty(props);
        Assert.True(stamp.Candidates > 0);
        Assert.Equal(stamp.Candidates, stamp.RejectedRules);
    }

    /// A flat field at a height, the world Y range being nought to forty.
    private static Heightfield MakeFlat(float height)
    {
        Heightfield grid = new Heightfield(Grid, new Float2(World, World), 0.0f, 40.0f);
        ushort sample = grid.WorldYToSample(height);
        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                grid.SetSample(x, z, sample);
            }
        }

        return grid;
    }

    /// A plane rising with x: nought at the low edge, `rise` at the high one, a constant
    /// slope.
    private static Heightfield MakeRamp(float rise)
    {
        Heightfield grid = new Heightfield(Grid, new Float2(World, World), 0.0f, 40.0f);
        for (int z = 0; z < Grid; z++)
        {
            for (int x = 0; x < Grid; x++)
            {
                float t = (float)x / (Grid - 1);
                grid.SetSample(x, z, grid.WorldYToSample(t * rise));
            }
        }

        return grid;
    }

    /// The single chunk of a 65 sample grid.
    private static TerrainChunk ChunkOf(Heightfield grid)
    {
        List<TerrainChunk> chunks = [];
        TerrainChunks.BuildChunks(grid, chunks);
        Assert.Single(chunks);
        return chunks[0];
    }

    /// A splat raster with palette layer nought one hot on the left half, base on the right.
    private static SplatWeights MakeHalfSplat()
    {
        const int N = 32;
        SplatWeights sw = new SplatWeights(N, N);
        Span<byte> idx = sw.Indices;
        Span<byte> wts = sw.Weights;
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N / 2; x++)
            {
                int at = sw.TexelOffset(x, y);
                idx[at + 0] = 0;
                wts[at + 0] = 255;
            }
        }

        sw.BumpVersion();
        return sw;
    }

    private static ScatterLayer Uniform(float density) => new ScatterLayer
    {
        Placement = VegetationPlacement.Uniform,
        Density = density,
        MaxSlopeDegrees = 90.0f,
    };

    private static bool SameTransforms(List<Float4x4> a, List<Float4x4> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private static Float3 Row(Float4x4 m, int r) => new Float3(m[r, 0], m[r, 1], m[r, 2]);
}
