using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Heightfield;
using static Diligent.Core.Math;

namespace Terrain;

/// One scattered chunk: the instances in fade order, and what the scatter had to do to fit.
public sealed class ScatterResult
{
    /// Terrain local, in fade order.
    public List<Float4x4> Transforms { get; } = [];

    /// The chunk's terrain box grown by the mesh extent.
    public AABB LocalBounds = AABB.Empty();

    /// Points tried, which is density times area, or fewer where the cap filled first.
    public uint CandidateCount;

    /// The layer's density, or the cap over the area where the chunk filled.
    public float EffectiveDensity;

    /// True when the chunk holds MaxInstancesPerChunk with candidates still to come.
    public bool DensityClamped;

    public void Clear()
    {
        Transforms.Clear();
        LocalBounds = AABB.Empty();
        CandidateCount = 0;
        EffectiveDensity = 0.0f;
        DensityClamped = false;
    }
}

/// Where an instance may NOT go, asked of a candidate's terrain local position and its world
/// radius. Null means nowhere is blocked.
public delegate bool BlockedQuery(Float3 localPosition, float radius);

/// The deterministic per chunk scatter and the distance fade.
///
/// ScatterChunk is a PURE function of the seed, the chunk, the heightfield, the splat and the
/// layer: the same inputs give identical instances frame to frame and on any machine.
/// Candidates are uniform XZ points in the chunk's footprint, accepted by the placement
/// source through rejection sampling against its share, by the slope limit and by the height
/// window; each accepted point takes its Y from the heightfield, a random yaw, a uniform
/// scale, and optionally the surface normal frame.
///
/// The output ORDER is the fade order: the generator emits a uniformly random sequence, so
/// the first N entries are a uniform thinning of the whole set. A distance fade is therefore
/// a draw count PREFIX, never a re-upload, and an instance's rank never changes, so a chunk
/// thins instance by instance instead of popping as a whole.
///
/// Transforms are TERRAIN LOCAL, in the heightfield's frame with the footprint centred on the
/// origin; the terrain entity's world matrix places them.
public static class Scatter
{
    /// The candidate ceiling per chunk: a bound on the WORK of one rebuild, density times
    /// area being something a layer can ask anything of, never a bound on the picture. What a
    /// chunk holds is the layer's MaxInstancesPerChunk, counted against PLACED instances, so a
    /// candidate the mask rejects costs nothing and a painted patch grows at full density.
    public const uint MaxCandidatesPerChunk = 1 << 20;

    /// What one stamp did: the points tried, the instances placed, and why the rest were not.
    public struct StampResult
    {
        /// Points tried.
        public uint Candidates;

        /// Instances appended.
        public uint Placed;
        public uint RejectedSpacing;
        public uint RejectedBlocked;

        /// The slope limit or the height window.
        public uint RejectedRules;

        public StampResult()
        {
        }
    }

    /// The seed of one layer and chunk pair: a hash over the OWNING entity's persistent id,
    /// the layer's index and the chunk index, never a pointer and never a frame counter. The
    /// renderer keys its persistent instance buffer on the same value.
    public static ulong ChunkSeed(Guid ownerId, uint layerIndex, int chunkX, int chunkZ)
    {
        ulong h = Mix(Hashing.FnvOffsetBasis, ownerId);
        h = Mix(h, layerIndex);
        h = Mix(h, chunkX);
        h = Mix(h, chunkZ);

        // Nought is the no set key downstream.
        return (h == 0) ? 1 : h;
    }

    /// The density multiplier at a distance in metres: one inside FadeStart, a smooth fall to
    /// nought at FadeEnd, nought beyond. A degenerate window, FadeEnd at or before FadeStart,
    /// is a hard cut at FadeEnd.
    public static float DensityAtDistance(float distance, float fadeStart, float fadeEnd)
    {
        if (distance >= fadeEnd)
        {
            return 0.0f;
        }

        if ((distance <= fadeStart) || (fadeEnd <= fadeStart))
        {
            return 1.0f;
        }

        // Nought to one across the fade, then smoothstep.
        float t = (distance - fadeStart) / (fadeEnd - fadeStart);
        float s = t * t * (3.0f - (2.0f * t));
        return 1.0f - s;
    }

    /// The draw count prefix of a set of `count` instances at a density multiplier.
    public static uint FadePrefix(uint count, float density)
    {
        if (density <= 0.0f)
        {
            return 0;
        }

        if (density >= 1.0f)
        {
            return count;
        }

        float n = count * density;
        uint prefix = (uint)(n + 0.5f);
        return (prefix > count) ? count : prefix;
    }

    /// The placement source's share, nought to one, at a terrain local XZ point: one for
    /// Uniform and for Mask until the mask lands, the splat layer's painted weight for Splat
    /// and nought with no splat.
    public static float PlacementShareAt(ScatterLayer layer, Diligent.Heightfield.Heightfield heightfield,
        SplatWeights? splat, VegetationMask? mask, float localX, float localZ)
    {
        ArgumentNullException.ThrowIfNull(heightfield);

        // A CUT cell has no surface, so nothing grows there whatever the placement says.
        if (heightfield.HasHoles)
        {
            heightfield.CellOfLocal(localX, localZ, out int cx, out int cz);
            if (heightfield.CellHasHole(cx, cz))
            {
                return 0.0f;
            }
        }

        return layer.Placement switch
        {
            VegetationPlacement.Uniform => 1.0f,
            VegetationPlacement.Splat => (splat != null)
                ? SplatShare(splat, heightfield, layer.SplatLayer, localX, localZ)
                : 0.0f,
            VegetationPlacement.Mask => (mask != null)
                ? MaskShare(mask, heightfield, layer.MaskPlane, localX, localZ)
                : 0.0f,
            _ => ((splat != null) && (mask != null))
                ? SplatShare(splat, heightfield, layer.SplatLayer, localX, localZ)
                    * MaskShare(mask, heightfield, layer.MaskPlane, localX, localZ)
                : 0.0f,
        };
    }

    /// Scatters one chunk. `meshLocalBounds` is the instanced mesh's own box, whose extent
    /// grows the chunk's bounds by the maximum scale; an empty box leaves the terrain bounds
    /// as they are.
    public static void ScatterChunk(ulong seed, TerrainChunk chunk,
        Diligent.Heightfield.Heightfield heightfield, SplatWeights? splat, VegetationMask? mask,
        ScatterLayer layer, AABB meshLocalBounds, ScatterResult outResult)
    {
        ArgumentNullException.ThrowIfNull(heightfield);
        ArgumentNullException.ThrowIfNull(outResult);

        outResult.Clear();
        outResult.LocalBounds = chunk.Bounds;
        if (heightfield.IsEmpty || (layer.Density <= 0.0f) || (layer.MaxInstancesPerChunk == 0))
        {
            return;
        }

        float minX = chunk.Bounds.Min.X;
        float minZ = chunk.Bounds.Min.Z;
        float sizeX = chunk.Bounds.Max.X - minX;
        float sizeZ = chunk.Bounds.Max.Z - minZ;
        float area = sizeX * sizeZ;
        if (area <= 0.0f)
        {
            return;
        }

        // Candidates are the layer's OWN density times the chunk area, under a ceiling that
        // bounds the work rather than the picture. The cap bounds what the chunk HOLDS: the
        // loop stops once it is full, so a mask patch covering a slice of the chunk still
        // grows at the layer's density, a candidate outside the patch costing no cap at all,
        // and only a chunk that fills up is clamped.
        float wanted = Min(layer.Density * area, MaxCandidatesPerChunk);
        uint candidates = (uint)(wanted + 0.5f);
        uint cap = layer.MaxInstancesPerChunk;
        outResult.CandidateCount = candidates;
        outResult.EffectiveDensity = layer.Density;
        if (candidates == 0)
        {
            return;
        }

        float scaleMin = Min(layer.ScaleRange.X, layer.ScaleRange.Y);
        float scaleMax = Max(layer.ScaleRange.X, layer.ScaleRange.Y);
        float minNormalY = Cos(Clamp(layer.MaxSlopeDegrees, 0.0f, 90.0f) * (Pi / 180.0f));
        float heightMin = Min(layer.HeightRange.X, layer.HeightRange.Y);
        float heightMax = Max(layer.HeightRange.X, layer.HeightRange.Y);

        Diligent.Core.Random rng = new Diligent.Core.Random(seed);
        outResult.Transforms.Capacity = (int)System.Math.Min(candidates, cap);
        for (uint i = 0; i < candidates; i++)
        {
            // Full: what holds is the cap, not the density.
            if ((uint)outResult.Transforms.Count >= cap)
            {
                outResult.DensityClamped = true;
                outResult.EffectiveDensity = cap / area;
                outResult.CandidateCount = i;
                break;
            }

            // Draw every random number a candidate CAN consume up front, so a rejection never
            // shifts the stream of the ones after it: the accepted set stays a stable prefix
            // thinning of the candidate set as the parameters move.
            float x = minX + (rng.NextFloat() * sizeX);
            float z = minZ + (rng.NextFloat() * sizeZ);
            float keep = rng.NextFloat();
            float yaw = rng.NextFloat() * (Pi * 2.0f);
            float scale = scaleMin + (rng.NextFloat() * (scaleMax - scaleMin));

            float share = PlacementShareAt(layer, heightfield, splat, mask, x, z);

            // The threshold gates only the SPLAT modes: a mask's density IS the share.
            bool thresholded = (layer.Placement == VegetationPlacement.Splat)
                || (layer.Placement == VegetationPlacement.SplatTimesMask);
            if ((share <= 0.0f) || (thresholded && (share < layer.SplatThreshold))
                || (keep >= share))
            {
                continue;
            }

            Float3 normal = heightfield.GetNormalAt(x, z);
            if (normal.Y < minNormalY)
            {
                continue;
            }

            float y = heightfield.GetHeightAt(x, z);
            if ((y < heightMin) || (y > heightMax))
            {
                continue;
            }

            Float4x4 rotation = layer.AlignToNormal
                ? FrameFromUp(normal, yaw)
                : Float4x4.RotationY(yaw);
            outResult.Transforms.Add(Float4x4.Scale(new Float3(scale, scale, scale)) * rotation
                * Float4x4.Translation(new Float3(x, y, z)));
        }

        // The bounds are the chunk's terrain box grown by the mesh's extent at the largest
        // scale, a blade's tip or a rock's overhang, so the set's cull sphere covers every
        // instance.
        if ((outResult.Transforms.Count != 0)
            && (meshLocalBounds.Max.X >= meshLocalBounds.Min.X))
        {
            float reach = Length(meshLocalBounds.Extents()) + Length(meshLocalBounds.Center());
            float grow = reach * scaleMax;
            AABB bounds = outResult.LocalBounds;
            bounds.Min -= new Float3(grow, grow, grow);
            bounds.Max += new Float3(grow, grow, grow);
            outResult.LocalBounds = bounds;
        }
    }

    // ==================== The prop scatter brush ====================

    /// One brush stamp of authored instances into a PROP layer.
    ///
    /// `density` per square metre over the disc of `radius` at the terrain local centre,
    /// scaled by `amount` from nought to one. Each candidate takes a uniform point in the
    /// disc and the layer's own rules, the slope limit, the height window, the scale range
    /// and the alignment, exactly as the procedural scatter does, and then two rejections:
    /// the SPACING rule, no instance within `spacing` times the mesh's radius times its
    /// scale of one already there, and the `blocked` query, which the editor wires to the
    /// physics world so nothing lands inside an existing body.
    ///
    /// DETERMINISTIC for a seed: a scripted stroke places the same instances every run.
    /// `existing` are the layer's current instances and `outInstances` receives the new ones,
    /// appended, with the spacing test seeing both.
    public static StampResult ScatterStamp(ulong seed, Diligent.Heightfield.Heightfield heightfield,
        ScatterLayer layer, AABB meshLocalBounds, float centreX, float centreZ, float radius,
        float density, float amount, float spacing, ReadOnlySpan<Float4x4> existing,
        BlockedQuery? blocked, List<Float4x4> outInstances)
    {
        ArgumentNullException.ThrowIfNull(heightfield);
        ArgumentNullException.ThrowIfNull(outInstances);

        StampResult result = new StampResult();
        if (heightfield.IsEmpty || (radius <= 0.0f) || (density <= 0.0f) || (amount <= 0.0f))
        {
            return result;
        }

        float area = Pi * radius * radius;
        uint candidates = (uint)((density * area * Clamp(amount, 0.0f, 1.0f)) + 0.5f);
        result.Candidates = candidates;
        if (candidates == 0)
        {
            return result;
        }

        float scaleMin = Min(layer.ScaleRange.X, layer.ScaleRange.Y);
        float scaleMax = Max(layer.ScaleRange.X, layer.ScaleRange.Y);
        float minNormalY = Cos(Clamp(layer.MaxSlopeDegrees, 0.0f, 90.0f) * (Pi / 180.0f));
        float heightMin = Min(layer.HeightRange.X, layer.HeightRange.Y);
        float heightMax = Max(layer.HeightRange.X, layer.HeightRange.Y);
        bool hasBounds = meshLocalBounds.Max.X >= meshLocalBounds.Min.X;
        float meshRadius = hasBounds ? Length(meshLocalBounds.Extents()) : 0.5f;
        int firstNew = outInstances.Count;

        Diligent.Core.Random rng = new Diligent.Core.Random(seed);
        for (uint i = 0; i < candidates; i++)
        {
            // Every random number a candidate CAN consume is drawn up front, so a rejection
            // never shifts the stream of the ones after it.
            float angle = rng.NextFloat() * (Pi * 2.0f);

            // The square root is what makes the point uniform over the disc rather than
            // crowded at its centre.
            float r = radius * Sqrt(rng.NextFloat());
            float yaw = rng.NextFloat() * (Pi * 2.0f);
            float scale = scaleMin + (rng.NextFloat() * (scaleMax - scaleMin));
            float x = centreX + (Cos(angle) * r);
            float z = centreZ + (Sin(angle) * r);

            // No prop stands over a cut cell.
            if (heightfield.HasHoles)
            {
                heightfield.CellOfLocal(x, z, out int cx, out int cz);
                if (heightfield.CellHasHole(cx, cz))
                {
                    result.RejectedRules++;
                    continue;
                }
            }

            Float3 normal = heightfield.GetNormalAt(x, z);
            float y = heightfield.GetHeightAt(x, z);
            if ((normal.Y < minNormalY) || (y < heightMin) || (y > heightMax))
            {
                result.RejectedRules++;
                continue;
            }

            float reach = Max(spacing, 0.0f) * meshRadius * scale;
            if ((reach > 0.0f) && TooClose(existing, outInstances, firstNew, x, z, reach))
            {
                result.RejectedSpacing++;
                continue;
            }

            if ((blocked != null) && blocked(new Float3(x, y, z), meshRadius * scale))
            {
                result.RejectedBlocked++;
                continue;
            }

            Float4x4 rotation = layer.AlignToNormal
                ? FrameFromUp(normal, yaw)
                : Float4x4.RotationY(yaw);
            outInstances.Add(Float4x4.Scale(new Float3(scale, scale, scale)) * rotation
                * Float4x4.Translation(new Float3(x, y, z)));
            result.Placed++;
        }

        return result;
    }

    /// Removes every instance whose terrain local XZ lies inside the disc, and answers how
    /// many went.
    public static uint EraseInstancesInDisc(List<Float4x4> instances, float centreX,
        float centreZ, float radius)
    {
        ArgumentNullException.ThrowIfNull(instances);

        float radiusSquared = radius * radius;
        uint removed = 0;
        int write = 0;
        for (int i = 0; i < instances.Count; i++)
        {
            float dx = instances[i][3, 0] - centreX;
            float dz = instances[i][3, 2] - centreZ;
            if (((dx * dx) + (dz * dz)) <= radiusSquared)
            {
                removed++;
                continue;
            }

            if (write != i)
            {
                instances[write] = instances[i];
            }

            write++;
        }

        instances.RemoveRange(write, instances.Count - write);
        return removed;
    }

    /// The chunk indices, row major as cz times the side plus cx, whose growth a sculpt or a
    /// paint over the region in sample grid coordinates can change. Chunks share edge samples,
    /// so a region on a boundary sample touches both neighbours. Appends unique indices,
    /// ascending.
    public static void ChunksTouchedBy(HeightfieldRegion region, int chunksPerSide,
        List<uint> outChunkIndices)
    {
        ArgumentNullException.ThrowIfNull(outChunkIndices);

        if (region.IsEmpty || (chunksPerSide <= 0))
        {
            return;
        }

        int last = chunksPerSide - 1;

        // A boundary sample, gx at a multiple of the quad count, belongs to the previous
        // chunk's far edge AND to this chunk's near edge.
        int cx0 = Clamp((region.MinX - 1) / TerrainMesh.ChunkQuads, 0, last);
        int cx1 = Clamp(region.MaxX / TerrainMesh.ChunkQuads, 0, last);
        int cz0 = Clamp((region.MinZ - 1) / TerrainMesh.ChunkQuads, 0, last);
        int cz1 = Clamp(region.MaxZ / TerrainMesh.ChunkQuads, 0, last);
        for (int cz = cz0; cz <= cz1; cz++)
        {
            for (int cx = cx0; cx <= cx1; cx++)
            {
                uint index = (uint)((cz * chunksPerSide) + cx);
                if (!outChunkIndices.Contains(index))
                {
                    outChunkIndices.Add(index);
                }
            }
        }
    }

    /// The splat texel, nearest, under a terrain local XZ point: the splat raster spans the
    /// whole footprint, like the terrain shader's splat uv running nought to one across the
    /// grid.
    private static float SplatShare(SplatWeights splat, Diligent.Heightfield.Heightfield heightfield,
        uint paletteIndex, float localX, float localZ)
    {
        if (splat.IsEmpty)
        {
            return 0.0f;
        }

        Float2 size = heightfield.WorldSize;
        float u = Clamp((localX / Max(size.X, 1e-6f)) + 0.5f, 0.0f, 1.0f);
        float v = Clamp((localZ / Max(size.Y, 1e-6f)) + 0.5f, 0.0f, 1.0f);
        int sx = Clamp((int)((u * (splat.Width - 1)) + 0.5f), 0, splat.Width - 1);
        int sy = Clamp((int)((v * (splat.Height - 1)) + 0.5f), 0, splat.Height - 1);
        byte w = (paletteIndex == ScatterLayer.SplatBaseLayer)
            ? splat.BaseWeight(sx, sy)
            : splat.WeightOfLayer(sx, sy, paletteIndex);
        return w / 255.0f;
    }

    /// The mask plane's density, nought to one, under a terrain local XZ point: the nearest
    /// texel, on the same footprint mapping as the splat.
    private static float MaskShare(VegetationMask mask, Diligent.Heightfield.Heightfield heightfield,
        uint plane, float localX, float localZ)
    {
        Float2 size = heightfield.WorldSize;
        float u = (localX / Max(size.X, 1e-6f)) + 0.5f;
        float v = (localZ / Max(size.Y, 1e-6f)) + 0.5f;
        return mask.ShareAt(plane, u, v);
    }

    /// A right handed frame whose Y axis is `up`, in the row vector convention where the rows
    /// are the axes.
    private static Float4x4 FrameFromUp(Float3 up, float yaw)
    {
        // Yaw first, about the terrain local Y, then tilt the whole frame onto the normal.
        float c = Cos(yaw);
        float s = Sin(yaw);
        Float3 flatX = new Float3(c, 0.0f, -s);
        Float3 flatZ = new Float3(s, 0.0f, c);
        Float3 n = Normalized(up);

        // Rotate the flat frame's X onto the plane perpendicular to n; Z completes it.
        Float3 x = flatX - (n * Dot(flatX, n));
        if (LengthSquared(x) < 1e-8f)
        {
            x = flatZ - (n * Dot(flatZ, n));
        }

        x = Normalized(x);
        Float3 z = Cross(x, n);
        return new Float4x4(
            x.X, x.Y, x.Z, 0.0f,
            n.X, n.Y, n.Z, 0.0f,
            z.X, z.Y, z.Z, 0.0f,
            0.0f, 0.0f, 0.0f, 1.0f);
    }

    /// Whether a candidate at x, z sits within `reach` of an instance already there: the
    /// layer's existing ones, and the ones this stamp has placed so far.
    private static bool TooClose(ReadOnlySpan<Float4x4> existing, List<Float4x4> placed,
        int firstNew, float x, float z, float reach)
    {
        float reachSquared = reach * reach;
        foreach (Float4x4 m in existing)
        {
            float dx = m[3, 0] - x;
            float dz = m[3, 2] - z;
            if (((dx * dx) + (dz * dz)) < reachSquared)
            {
                return true;
            }
        }

        for (int i = firstNew; i < placed.Count; i++)
        {
            Float4x4 m = placed[i];
            float dx = m[3, 0] - x;
            float dz = m[3, 2] - z;
            if (((dx * dx) + (dz * dz)) < reachSquared)
            {
                return true;
            }
        }

        return false;
    }

    private static ulong Mix<T>(ulong h, T value)
        where T : unmanaged
    {
        ReadOnlySpan<T> one = new ReadOnlySpan<T>(in value);
        return Hashing.HashBytes(MemoryMarshal.AsBytes(one), h);
    }
}
