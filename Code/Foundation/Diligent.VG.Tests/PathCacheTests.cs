using System.Collections.Generic;
using Diligent.Core;
using Xunit;

namespace Diligent.VG.Tests;

/// Reusing tessellated geometry across frames.
public class PathCacheTests
{
    /// Every path gets its own identity, so a cache keyed on it cannot confuse two.
    [Fact]
    public void EveryPathHasItsOwnIdentity()
    {
        Path first = Rect(0, 0, 10, 10);
        Path second = Rect(0, 0, 10, 10);

        Assert.NotEqual(0u, first.InstanceId);
        Assert.NotEqual(first.InstanceId, second.InstanceId);
    }

    [Fact]
    public void TheSameRequestTwiceProducesTheSameGeometry()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> first = [];
        List<uint> firstIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, first, firstIndices);

        List<VGVertex> second = [];
        List<uint> secondIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, second,
            secondIndices);

        Assert.Equal(first.Count, second.Count);
        Assert.Equal(firstIndices.Count, secondIndices.Count);
        for (int i = 0; i < first.Count; i++)
        {
            Assert.Equal(first[i].Position, second[i].Position);
        }

        Assert.Equal(1, cache.Count); // one entry, hit twice
    }

    /// Appending REBASES the cached indices: they start at zero, and the output already holds
    /// other geometry.
    [Fact]
    public void AppendedIndicesAreOffsetByWhatIsAlreadyThere()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];

        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);
        int firstCount = vertices.Count;
        int firstIndexCount = indices.Count;

        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);

        Assert.Equal(firstCount * 2, vertices.Count);
        Assert.Equal(firstIndexCount * 2, indices.Count);

        // The second copy's indices point at the second copy's vertices.
        for (int i = firstIndexCount; i < indices.Count; i++)
        {
            Assert.True(indices[i] >= (uint)firstCount);
        }

        foreach (uint index in indices)
        {
            Assert.True(index < (uint)vertices.Count);
        }
    }

    /// A different style retessellates. The geometry COUNT is the same for a colour change, which
    /// is what makes this worth checking: only the colour moved.
    [Fact]
    public void ADifferentStyleRetessellates()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> red = [];
        List<uint> redIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, red, redIndices);

        List<VGVertex> blue = [];
        List<uint> blueIndices = [];
        cache.GetOrTessellateFill(path, Color.Blue, FillRule.NonZero, false, blue, blueIndices);

        Assert.Equal(red.Count, blue.Count); // the same shape
        Assert.Equal(Color.Blue, blue[0].Color); // in the colour asked for
        Assert.Equal(1, cache.Count); // still one entry, overwritten
    }

    /// Antialiasing is part of the match, because it changes the geometry rather than just the
    /// colour.
    [Fact]
    public void AntiAliasingIsPartOfTheMatch()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> plain = [];
        List<uint> plainIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, plain, plainIndices);

        List<VGVertex> aa = [];
        List<uint> aaIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, true, aa, aaIndices);

        Assert.True(aa.Count > plain.Count);
    }

    /// The fill and the stroke are cached separately, so a shape that is both does not evict
    /// itself every frame.
    [Fact]
    public void FillsAndStrokesDoNotEvictEachOther()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];

        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);
        cache.GetOrTessellateStroke(path, Color.Blue, new StrokeStyle(2.0f), default, false,
            vertices, indices);

        int afterBoth = vertices.Count;
        vertices.Clear();
        indices.Clear();

        // Both still hit.
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);
        cache.GetOrTessellateStroke(path, Color.Blue, new StrokeStyle(2.0f), default, false,
            vertices, indices);

        Assert.Equal(afterBoth, vertices.Count);
        Assert.Equal(1, cache.Count); // one entry holding both meshes
    }

    /// A stroke walks each subpath on its own, so a shape of several contours gets caps and joins
    /// per contour rather than one run joining them.
    [Fact]
    public void EachSubPathIsStrokedSeparately()
    {
        PathCache cache = new PathCache();

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.MoveTo(0, 10);
        builder.LineTo(10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        cache.GetOrTessellateStroke(builder.ToPath(), Color.Red, new StrokeStyle(2.0f), default,
            false, vertices, indices);

        Assert.Equal(8, vertices.Count); // four per open segment, twice
    }

    [Fact]
    public void InvalidatingForcesARetessellation()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);

        cache.Invalidate(path);

        vertices.Clear();
        indices.Clear();
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices, indices);

        Assert.Equal(4, vertices.Count); // tessellated again, same result
        Assert.Equal(1, cache.Count); // the entry stayed, only its geometry went stale
    }

    /// Invalidating something that was never cached is harmless.
    [Fact]
    public void InvalidatingAnUncachedPathIsHarmless()
    {
        PathCache cache = new PathCache();
        cache.Invalidate(Rect(0, 0, 10, 10));
        Assert.Equal(0, cache.Count);
    }

    [Fact]
    public void ClearingEmptiesTheCache()
    {
        PathCache cache = new PathCache();
        Path first = Rect(0, 0, 10, 10);
        Path second = Rect(20, 20, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        cache.GetOrTessellateFill(first, Color.Red, FillRule.NonZero, false, vertices, indices);
        cache.GetOrTessellateFill(second, Color.Red, FillRule.NonZero, false, vertices, indices);
        Assert.Equal(2, cache.Count);

        cache.Clear();
        Assert.Equal(0, cache.Count);
    }

    /// The cache never grows past its capacity.
    ///
    /// Eviction runs BEFORE the insert, trimming to one below the capacity and then filling the
    /// slot, so a full cache settles at exactly the capacity rather than one over it.
    [Fact]
    public void TheCacheNeverGrowsPastItsCapacity()
    {
        PathCache cache = new PathCache(3);

        List<Path> paths = [];
        for (int i = 0; i < 6; i++)
        {
            paths.Add(Rect(i * 20, 0, 10, 10));
        }

        List<VGVertex> vertices = [];
        List<uint> indices = [];

        foreach (Path path in paths)
        {
            cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, vertices,
                indices);
            Assert.True(cache.Count <= 3, "never past the capacity");
        }
    }

    /// A path drawn every frame survives eviction; one drawn once does not.
    [Fact]
    public void AFrequentlyUsedPathSurvives()
    {
        PathCache cache = new PathCache(3);

        Path hot = Rect(0, 0, 10, 10);

        List<VGVertex> vertices = [];
        List<uint> indices = [];
        cache.GetOrTessellateFill(hot, Color.Red, FillRule.NonZero, false, vertices, indices);

        for (int i = 0; i < 8; i++)
        {
            Path cold = Rect((i * 20) + 100, 0, 10, 10);
            cache.GetOrTessellateFill(cold, Color.Red, FillRule.NonZero, false, vertices,
                indices);

            // Touched every round, so it is never the oldest.
            cache.GetOrTessellateFill(hot, Color.Red, FillRule.NonZero, false, vertices, indices);
        }

        // Still a hit: the geometry comes back without retessellating.
        vertices.Clear();
        indices.Clear();
        cache.GetOrTessellateFill(hot, Color.Red, FillRule.NonZero, false, vertices, indices);
        Assert.Equal(4, vertices.Count);
    }

    /// Lowering the capacity evicts immediately rather than waiting for the next insert.
    [Fact]
    public void LoweringTheCapacityEvictsAtOnce()
    {
        PathCache cache = new PathCache(16);

        List<VGVertex> vertices = [];
        List<uint> indices = [];

        for (int i = 0; i < 8; i++)
        {
            cache.GetOrTessellateFill(Rect(i * 20, 0, 10, 10), Color.Red, FillRule.NonZero, false,
                vertices, indices);
        }

        Assert.Equal(8, cache.Count);

        // Trimmed to one BELOW the new capacity, because the same eviction runs and it leaves room
        // for the insert that normally follows.
        cache.SetCapacity(3);
        Assert.Equal(2, cache.Count);
    }

    /// Every input of the stroke tessellation belongs to the match. Matching on the width, cap and
    /// join alone served the previous dashing to a caller that changed only the pattern, so a dash
    /// animated by its offset would sit frozen.
    [Fact]
    public void EveryStrokeInputIsPartOfTheMatch()
    {
        PathCache cache = new PathCache();
        Path path = Rect(0, 0, 10, 10);

        float[] dash = [2.0f, 2.0f];

        List<VGVertex> solid = [];
        List<uint> solidIndices = [];
        cache.GetOrTessellateStroke(path, Color.White, new StrokeStyle(1.0f), default, false,
            solid, solidIndices);

        List<VGVertex> dashed = [];
        List<uint> dashedIndices = [];
        cache.GetOrTessellateStroke(path, Color.White, new StrokeStyle(1.0f), dash, false, dashed,
            dashedIndices);
        Assert.NotEqual(solid.Count, dashed.Count); // a pattern is not the solid stroke

        // The first dash still starts at the path's first point, so the shift shows up somewhere
        // along the run rather than at the very front.
        StrokeStyle shifted = new StrokeStyle(1.0f)
        {
            DashOffset = 1.0f,
        };

        List<VGVertex> offset = [];
        List<uint> offsetIndices = [];
        cache.GetOrTessellateStroke(path, Color.White, shifted, dash, false, offset,
            offsetIndices);
        Assert.NotEmpty(offset);

        bool differs = offset.Count != dashed.Count;
        for (int i = 0; !differs && (i < offset.Count); i++)
        {
            differs = (offset[i].Position.X != dashed[i].Position.X)
                || (offset[i].Position.Y != dashed[i].Position.Y);
        }

        Assert.True(differs, "the offset moved the dashes");
    }

    /// The tolerance is an input too, on both halves: it decides how finely a curve is flattened
    /// before anything is tessellated.
    [Fact]
    public void TheToleranceIsPartOfTheMatch()
    {
        PathCache cache = new PathCache();

        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.CubicTo(0, 20, 20, 20, 20, 0);
        Path path = builder.ToPath();

        List<VGVertex> coarse = [];
        List<uint> coarseIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, coarse,
            coarseIndices, 2.0f);

        List<VGVertex> fine = [];
        List<uint> fineIndices = [];
        cache.GetOrTessellateFill(path, Color.Red, FillRule.NonZero, false, fine, fineIndices,
            0.05f);

        Assert.True(fine.Count > coarse.Count, "the finer tolerance retessellated");
    }

    private static Path Rect(float x, float y, float w, float h)
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(x, y);
        builder.LineTo(x + w, y);
        builder.LineTo(x + w, y + h);
        builder.LineTo(x, y + h);
        builder.Close();
        return builder.ToPath();
    }
}
