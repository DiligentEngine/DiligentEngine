using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Heightfield;

/// A square grid of quantised heights, and the sampling maths over it.
///
/// The SHARED SOURCE OF TRUTH for the terrain renderer, the physics collider and the navigation
/// bake: none of them reads heights through the renderer. Nothing here touches a device, and
/// nothing here knows what terrain is.
///
/// A grid is SQUARE with side S = 64k + 1 (65, 129, 257, ...). That one rule tiles into 64 quad
/// chunks that share their edges AND satisfies the square heightfield shape the physics backend
/// wants. The ushort samples map linearly onto a world Y range over an XZ footprint CENTRED ON THE
/// LOCAL ORIGIN, +Y up; the entity's transform puts it somewhere in the world.
public sealed class Heightfield
{
    /// A sample is zero at MinY and 65535 at MaxY.
    public const ushort MaxSample = 65535;

    private static long s_nextUid;

    private readonly List<ushort> m_samples = [];

    /// The per sample cut plane, nought solid and 255 cut, laid out like the heights.
    private readonly List<byte> m_holes = [];

    private readonly int m_size;
    private readonly Float2 m_worldSize;
    private readonly float m_minY;
    private readonly float m_maxY;
    private ulong m_version = 1;

    /// Cut samples, which is every consumer's O(1) "nothing to do here".
    private uint m_holeCount;

    /// An empty grid, which is what a failed build produces.
    public Heightfield()
    {
    }

    /// A zeroed grid. size MUST satisfy IsValidSize; worldSize is the XZ footprint and
    /// [minY, maxY] the world Y range the samples span.
    public Heightfield(int size, Float2 worldSize, float minY, float maxY)
    {
        m_size = size;
        m_worldSize = worldSize;
        m_minY = minY;
        m_maxY = maxY;
        for (int i = 0; i < size * size; i++)
        {
            m_samples.Add(0);
            m_holes.Add(0);
        }
    }

    /// Unique per INSTANCE, and what a GPU cache keys on.
    ///
    /// Never the reference: a freed heightfield's address can be handed to a fresh grid at the
    /// same version, since every fresh grid starts at one, and the cache would then serve the dead
    /// grid's texture.
    public ulong Uid { get; } = (ulong)Interlocked.Increment(ref s_nextUid);

    public bool IsEmpty => m_size <= 0;

    public int Size => m_size;

    public Float2 WorldSize => m_worldSize;

    public float MinY => m_minY;

    public float MaxY => m_maxY;

    /// A monotonic edit generation, starting at one. Bumped after samples are rewritten, so the
    /// GPU caches downstream know to re-upload: the sculpt and regenerate path.
    public ulong Version => m_version;

    public Span<ushort> Samples => CollectionsMarshal.AsSpan(m_samples);

    public Span<byte> Holes => CollectionsMarshal.AsSpan(m_holes);

    public uint HoleCount => m_holeCount;

    public bool HasHoles => m_holeCount != 0;

    /// True when size is a legal side: 64k + 1, k at least one.
    public static bool IsValidSize(int size) => (size >= 65) && (((size - 1) % 64) == 0);

    /// The next legal size at or above size, never below 65. What an importer resamples to.
    public static int NextValidSize(int size)
    {
        if (size <= 65)
        {
            return 65;
        }

        int chunks = (size - 1 + 63) / 64;
        return (chunks * 64) + 1;
    }

    public void BumpVersion() => m_version++;

    // ---- raw samples, with grid indices clamped into the grid ----

    public ushort GetSample(int gx, int gz) => m_samples[Index(gx, gz)];

    public void SetSample(int gx, int gz, ushort height) => m_samples[Index(gx, gz)] = height;

    // ---- holes: a per SAMPLE cut ----
    //
    // The ONE rule every consumer applies is the physics backend's: a triangle with a cut vertex
    // is gone. The renderer's chunk indices, the physics no collision sample, the nav bake's
    // blocks, the vegetation's placement and the ray query all read this same plane, so a hole
    // cannot mean one thing to the eye and another to a foot.
    //
    // A byte per sample laid out like the heights, and the plane is the cooked form's holes
    // stream. The count is what keeps every consumer's "no holes here" free.

    public bool IsHole(int gx, int gz) => m_holes[Index(gx, gz)] != 0;

    public void SetHole(int gx, int gz, bool hole)
    {
        int at = Index(gx, gz);
        if ((m_holes[at] != 0) == hole)
        {
            return;
        }

        m_holes[at] = hole ? (byte)255 : (byte)0;
        if (hole)
        {
            m_holeCount++;
        }
        else
        {
            m_holeCount--;
        }
    }

    /// Replaces the WHOLE plane, which is what loading the cooked holes stream does. A blob of any
    /// other size is refused and the plane is left as it was.
    public bool SetHoles(ReadOnlySpan<byte> plane)
    {
        if (plane.Length != m_holes.Count)
        {
            return false;
        }

        m_holeCount = 0;
        for (int i = 0; i < plane.Length; i++)
        {
            m_holes[i] = (plane[i] != 0) ? (byte)255 : (byte)0;
            if (plane[i] != 0)
            {
                m_holeCount++;
            }
        }

        return true;
    }

    /// Whether the CELL at cx, cz, which is the quad between the samples cx and cx plus one and cz
    /// and cz plus one, has a cut corner: both of its triangles are then gone.
    ///
    /// The indices clamp the way every other accessor's do.
    public bool CellHasHole(int cx, int cz)
    {
        if (m_holeCount == 0)
        {
            return false;
        }

        return IsHole(cx, cz) || IsHole(cx + 1, cz) || IsHole(cx, cz + 1)
            || IsHole(cx + 1, cz + 1);
    }

    /// Any cut sample in the INCLUSIVE block, which the coarse level quad and the nav bake's
    /// stride block both ask: a hole never shrinks with distance.
    public bool BlockHasHole(int gx0, int gz0, int gx1, int gz1)
    {
        if (m_holeCount == 0)
        {
            return false;
        }

        int x0 = Clamp(gx0, 0, m_size - 1);
        int x1 = Clamp(gx1, 0, m_size - 1);
        int z0 = Clamp(gz0, 0, m_size - 1);
        int z1 = Clamp(gz1, 0, m_size - 1);
        for (int gz = z0; gz <= z1; gz++)
        {
            for (int gx = x0; gx <= x1; gx++)
            {
                if (m_holes[Index(gx, gz)] != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// The cell a local XZ position lies in, clamped to the grid's cells.
    public void CellOfLocal(float localX, float localZ, out int outCx, out int outCz)
    {
        Float2 g = WorldToGrid(localX, localZ);
        outCx = Clamp((int)Floor(g.X), 0, m_size - 2);
        outCz = Clamp((int)Floor(g.Y), 0, m_size - 2);
    }

    // ---- quantisation ----

    public float SampleToWorldY(float sample) => m_minY + (sample / 65535.0f * (m_maxY - m_minY));

    public ushort WorldYToSample(float worldY)
    {
        float range = m_maxY - m_minY;
        float t = (range > 0.0f) ? ((worldY - m_minY) / range) : 0.0f;
        return (ushort)Round(Clamp(t, 0.0f, 1.0f) * 65535.0f);
    }

    // ---- world XZ against grid coordinates, the footprint being centred on the origin ----

    public Float2 WorldToGrid(float worldX, float worldZ)
    {
        float span = m_size - 1;
        return new Float2(((worldX / m_worldSize.X) + 0.5f) * span,
            ((worldZ / m_worldSize.Y) + 0.5f) * span);
    }

    public Float2 GridToWorld(float gridX, float gridZ)
    {
        float span = m_size - 1;
        return new Float2(((gridX / span) - 0.5f) * m_worldSize.X,
            ((gridZ / span) - 0.5f) * m_worldSize.Y);
    }

    // ---- height queries, in world Y ----

    /// The height AT a grid point, which is exact rather than interpolated.
    public float GetHeightAtGrid(int gx, int gz) => SampleToWorldY(GetSample(gx, gz));

    /// Bilinear height at a world XZ point. Outside the footprint CLAMPS to the edge rather than
    /// falling away, so a query off the side of the terrain still answers.
    public float GetHeightAt(float worldX, float worldZ)
    {
        if (IsEmpty)
        {
            return 0.0f;
        }

        Float2 grid = WorldToGrid(worldX, worldZ);
        float span = m_size - 1;
        float cgx = Clamp(grid.X, 0.0f, span);
        float cgz = Clamp(grid.Y, 0.0f, span);
        int last = Max(0, m_size - 2);
        int x0 = Clamp((int)Floor(cgx), 0, last);
        int z0 = Clamp((int)Floor(cgz), 0, last);
        float fx = cgx - x0;
        float fz = cgz - z0;

        float h00 = GetSample(x0, z0);
        float h10 = GetSample(x0 + 1, z0);
        float h01 = GetSample(x0, z0 + 1);
        float h11 = GetSample(x0 + 1, z0 + 1);
        float top = h00 + ((h10 - h00) * fx);
        float bottom = h01 + ((h11 - h01) * fx);
        return SampleToWorldY(top + ((bottom - top) * fz));
    }

    /// The unit surface normal in world space, from central differences one cell wide.
    public Float3 GetNormalAt(float worldX, float worldZ)
    {
        if (IsEmpty)
        {
            return new Float3(0.0f, 1.0f, 0.0f);
        }

        float ex = m_worldSize.X / (m_size - 1);
        float ez = m_worldSize.Y / (m_size - 1);
        float dhdx = (GetHeightAt(worldX + ex, worldZ) - GetHeightAt(worldX - ex, worldZ))
            / (2.0f * ex);
        float dhdz = (GetHeightAt(worldX, worldZ + ez) - GetHeightAt(worldX, worldZ - ez))
            / (2.0f * ez);
        return Normalized(new Float3(-dhdx, 1.0f, -dhdz));
    }

    /// The world Y range over an INCLUSIVE grid block, which is what a chunk's bounds are.
    public void CellBounds(int gx0, int gz0, int gx1, int gz1, out float outMinY,
        out float outMaxY)
    {
        ushort lo = MaxSample;
        ushort hi = 0;
        for (int z = gz0; z <= gz1; z++)
        {
            for (int x = gx0; x <= gx1; x++)
            {
                ushort sample = GetSample(x, z);
                lo = (sample < lo) ? sample : lo;
                hi = (sample > hi) ? sample : hi;
            }
        }

        outMinY = SampleToWorldY(lo);
        outMaxY = SampleToWorldY(hi);
    }

    /// A LOCAL SPACE ray against the surface, answering the nearest hit distance.
    ///
    /// A height field march: clip to the grid's box, step by about half a cell, and bisect
    /// wherever the ray drops through the bilinear surface. Robust enough for editor picking,
    /// which is what it is for.
    ///
    /// A crossing inside a CUT cell is no surface: the ray passes through to whatever sits below,
    /// which is the rule a gameplay trace wants.
    public bool QueryRay(Float3 origin, Float3 direction, out float outT) =>
        MarchRay(origin, direction, out outT, true);

    /// The same march with the cut samples taken as SURFACE.
    ///
    /// What the brushes that work ON a hole pick with: Fill, and the prop brush reaching what
    /// stands over a cut. They want the plane where the terrain used to be rather than to fall
    /// through it. Never a gameplay query.
    public bool QueryRayIgnoringHoles(Float3 origin, Float3 direction, out float outT) =>
        MarchRay(origin, direction, out outT, false);

    /// Slab clip of a ray against a box, answering the overlapping range with t0 at or above zero.
    private static bool ClipToAabb(Float3 origin, Float3 dir, Float3 lo, Float3 hi, out float t0,
        out float t1)
    {
        t0 = 0.0f;
        t1 = 0.0f;

        float tMin = 0.0f;
        float tMax = float.MaxValue;
        // On the STACK, which is what the Beef's `float[3](...)` value arrays were: a `float[]`
        // here would put four heap allocations in every ray query.
        Span<float> originAxes = [origin.X, origin.Y, origin.Z];
        Span<float> dirAxes = [dir.X, dir.Y, dir.Z];
        Span<float> loAxes = [lo.X, lo.Y, lo.Z];
        Span<float> hiAxes = [hi.X, hi.Y, hi.Z];

        for (int axis = 0; axis < 3; axis++)
        {
            if (Abs(dirAxes[axis]) < 1.0e-8f)
            {
                // Parallel to this slab, so it either starts inside it or never enters.
                if ((originAxes[axis] < loAxes[axis]) || (originAxes[axis] > hiAxes[axis]))
                {
                    return false;
                }

                continue;
            }

            float inverse = 1.0f / dirAxes[axis];
            float tNear = (loAxes[axis] - originAxes[axis]) * inverse;
            float tFar = (hiAxes[axis] - originAxes[axis]) * inverse;
            if (tNear > tFar)
            {
                (tNear, tFar) = (tFar, tNear);
            }

            tMin = Max(tMin, tNear);
            tMax = Min(tMax, tFar);
            if (tMin > tMax)
            {
                return false;
            }
        }

        t0 = tMin;
        t1 = tMax;
        return true;
    }

    private bool MarchRay(Float3 origin, Float3 direction, out float outT, bool skipHoles)
    {
        outT = 0.0f;
        if (IsEmpty)
        {
            return false;
        }

        Float3 dir = Normalized(direction);
        float halfX = m_worldSize.X * 0.5f;
        float halfZ = m_worldSize.Y * 0.5f;
        if (!ClipToAabb(origin, dir, new Float3(-halfX, m_minY, -halfZ),
            new Float3(halfX, m_maxY, halfZ), out float t0, out float t1))
        {
            return false;
        }

        // Stepped so the HORIZONTAL travel is about half a cell. A near vertical ray has almost
        // none, so it falls back to stepping through the Y range instead.
        float cell = m_worldSize.X / (m_size - 1);
        float horizontalSpeed = Sqrt((dir.X * dir.X) + (dir.Z * dir.Z));
        float verticalSpeed = Abs(dir.Y);
        float speed = Max(horizontalSpeed, verticalSpeed);
        float step = (speed > 1.0e-6f) ? (0.5f * cell / speed) : (0.5f * cell);

        float tPrevious = t0;
        float gapPrevious = SignedGap(origin, dir, t0);

        // Already at or under the surface where the ray entered the box.
        if ((gapPrevious <= 0.0f) && !(skipHoles && HoleAt(origin, dir, t0)))
        {
            outT = t0;
            return true;
        }

        for (float t = t0 + step; t <= t1 + step; t += step)
        {
            float tc = Min(t, t1);
            float gap = SignedGap(origin, dir, tc);

            // Crossed the surface between the last step and this one. The previous gap has to be
            // ABOVE for this to be a crossing rather than a march that is still under the field
            // after passing through a cut.
            if ((gapPrevious > 0.0f) && (gap <= 0.0f))
            {
                // Crossed between the last step and this one, so bisect for the crossing.
                float lo = tPrevious;
                float hi = tc;
                for (int i = 0; i < 12; i++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (SignedGap(origin, dir, mid) > 0.0f)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid;
                    }
                }

                float hit = 0.5f * (lo + hi);

                // A crossing inside a CUT cell is no surface: the ray passes through to whatever
                // sits below, a cave floor or the physics world, and the march goes on, needing to
                // come back above the field before another crossing counts.
                if (!(skipHoles && HoleAt(origin, dir, hit)))
                {
                    outT = hit;
                    return true;
                }
            }

            tPrevious = tc;
            gapPrevious = gap;
            if (tc >= t1)
            {
                break;
            }
        }

        return false;
    }

    /// Whether the cell under the ray point at a distance has a cut corner, and so no surface.
    private bool HoleAt(Float3 origin, Float3 dir, float t)
    {
        if (m_holeCount == 0)
        {
            return false;
        }

        CellOfLocal(origin.X + (dir.X * t), origin.Z + (dir.Z * t), out int cx, out int cz);
        return CellHasHole(cx, cz);
    }

    private int Index(int gx, int gz)
    {
        int cx = Clamp(gx, 0, m_size - 1);
        int cz = Clamp(gz, 0, m_size - 1);
        return cx + (cz * m_size);
    }

    /// How far the ray is ABOVE the surface at a distance: positive above, negative below.
    private float SignedGap(Float3 origin, Float3 dir, float t)
    {
        float px = origin.X + (dir.X * t);
        float py = origin.Y + (dir.Y * t);
        float pz = origin.Z + (dir.Z * t);
        return py - GetHeightAt(px, pz);
    }
}
