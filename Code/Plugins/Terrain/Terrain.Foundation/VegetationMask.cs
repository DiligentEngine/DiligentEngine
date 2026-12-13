using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using static Diligent.Core.Math;

namespace Terrain;

/// The painted vegetation mask.
///
/// Density planes of one byte per texel, nought growing nothing and 255 the layer's full
/// density, over the terrain's nought to one footprint uv, plane major in one blob. A layer
/// with Mask placement names its plane and the scatter reads the density at each candidate.
///
/// The per object uid and version drive the scatter cache invalidation, exactly as the splat
/// raster's do: a cache keys by those, never by the pointer.
public sealed class VegetationMask
{
    /// The largest plane count a mask carries; a colour import yields one plane per channel.
    public const uint MaxPlanes = 16;

    private static long s_nextUid;

    private readonly List<byte> m_densities = [];

    private readonly int m_width;
    private readonly int m_height;
    private readonly uint m_planeCount = 1;
    private ulong m_version = 1;

    public VegetationMask()
    {
    }

    /// Allocates the planes all zero: nothing grows until it is painted.
    public VegetationMask(int width, int height, uint planeCount)
    {
        m_width = width;
        m_height = height;
        m_planeCount = (planeCount == 0) ? 1 : System.Math.Min(planeCount, MaxPlanes);
        if ((width > 0) && (height > 0))
        {
            int bytes = PlaneBytes * (int)m_planeCount;
            m_densities.Capacity = bytes;
            while (m_densities.Count < bytes)
            {
                m_densities.Add(0);
            }
        }
    }

    /// Unique per OBJECT, so a cache can key by it.
    public ulong Uid { get; } = (ulong)Interlocked.Increment(ref s_nextUid);

    public bool IsEmpty => (m_width <= 0) || (m_height <= 0);

    public int Width => m_width;

    public int Height => m_height;

    public uint PlaneCount => m_planeCount;

    public int PlaneBytes => m_width * m_height;

    /// Bumped by every brush operation and by a load, so the scatter cache regrows.
    public ulong Version => m_version;

    /// Every plane, plane major.
    public Span<byte> Densities => CollectionsMarshal.AsSpan(m_densities);

    public void BumpVersion() => m_version++;

    /// One plane's raster, row major; empty for a plane out of range.
    public Span<byte> Plane(uint plane)
    {
        if ((plane >= m_planeCount) || IsEmpty)
        {
            return default;
        }

        return Densities.Slice(PlaneBytes * (int)plane, PlaneBytes);
    }

    /// The density of a plane at a texel, nought outside the raster or the planes.
    public byte DensityAt(uint plane, int x, int y)
    {
        if ((plane >= m_planeCount) || IsEmpty || (x < 0) || (y < 0) || (x >= m_width)
            || (y >= m_height))
        {
            return 0;
        }

        return m_densities[(PlaneBytes * (int)plane) + (y * m_width) + x];
    }

    /// Writes one texel of a plane; a plane or a texel out of range is ignored.
    public void SetDensity(uint plane, int x, int y, byte density)
    {
        if ((plane >= m_planeCount) || IsEmpty || (x < 0) || (y < 0) || (x >= m_width)
            || (y >= m_height))
        {
            return;
        }

        m_densities[(PlaneBytes * (int)plane) + (y * m_width) + x] = density;
    }

    /// The density at a footprint uv, nought to one, as a share: nearest texel, clamped.
    public float ShareAt(uint plane, float u, float v)
    {
        if ((plane >= m_planeCount) || IsEmpty)
        {
            return 0.0f;
        }

        float cu = Clamp(u, 0.0f, 1.0f);
        float cv = Clamp(v, 0.0f, 1.0f);
        int x = (int)((cu * (m_width - 1)) + 0.5f);
        int y = (int)((cv * (m_height - 1)) + 0.5f);
        return DensityAt(plane, x, y) / 255.0f;
    }
}

/// The inclusive texel rectangle a brush operation touched: the region delta undo and the
/// chunk regrow both read it.
public struct MaskRegion
{
    public int MinX = int.MaxValue;
    public int MinY = int.MaxValue;
    public int MaxX = -1;
    public int MaxY = -1;

    public MaskRegion()
    {
    }

    public bool IsEmpty => (MaxX < MinX) || (MaxY < MinY);

    public int Width => IsEmpty ? 0 : (MaxX - MinX + 1);

    public int Height => IsEmpty ? 0 : (MaxY - MinY + 1);

    public void Add(int x, int y)
    {
        MinX = System.Math.Min(MinX, x);
        MinY = System.Math.Min(MinY, y);
        MaxX = System.Math.Max(MaxX, x);
        MaxY = System.Math.Max(MaxY, y);
    }
}

/// The brush operations over a mask plane, on the splat brush's elliptical kernel.
public static class MaskBrush
{
    /// Paints a plane over a world space brush disc: each texel rises toward 255 by the
    /// stamp's strength, so repeated full strength painting converges there. Bumps the
    /// version when anything changed and answers the touched rect, empty for a no op.
    public static MaskRegion Paint(VegetationMask mask, uint plane, float uvX, float uvY,
        float uvRadiusX, float uvRadiusY, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(mask);

        MaskRegion region = new MaskRegion();
        if (!Usable(mask, plane, uvRadiusX, uvRadiusY, amount))
        {
            return region;
        }

        Span<byte> px = mask.Plane(plane);
        int w = mask.Width;
        bool changed = false;
        BrushKernel kernel = new BrushKernel(mask.Width, mask.Height, uvX, uvY, uvRadiusX,
            uvRadiusY, amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                int at = (y * w) + x;
                byte d = px[at];
                float raised = d + (t * (255.0f - d));
                byte q = (byte)System.Math.Min(255.0f, raised + 0.5f);
                if (q != d)
                {
                    px[at] = q;
                    changed = true;
                    region.Add(x, y);
                }
            }
        }

        if (changed)
        {
            mask.BumpVersion();
        }

        return region;
    }

    /// Erases a plane over the disc: each texel fades toward nought, so repeated full
    /// strength erasing reaches it.
    public static MaskRegion Erase(VegetationMask mask, uint plane, float uvX, float uvY,
        float uvRadiusX, float uvRadiusY, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(mask);

        MaskRegion region = new MaskRegion();
        if (!Usable(mask, plane, uvRadiusX, uvRadiusY, amount))
        {
            return region;
        }

        Span<byte> px = mask.Plane(plane);
        int w = mask.Width;
        bool changed = false;
        BrushKernel kernel = new BrushKernel(mask.Width, mask.Height, uvX, uvY, uvRadiusX,
            uvRadiusY, amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                int at = (y * w) + x;
                byte d = px[at];
                float faded = d * (1.0f - t);

                // A full strength erase lands on exactly nought: rounding to nearest would
                // otherwise leave a one behind at a tiny remainder.
                byte q = (byte)(faded + 0.5f);
                if (q != d)
                {
                    px[at] = q;
                    changed = true;
                    region.Add(x, y);
                }
            }
        }

        if (changed)
        {
            mask.BumpVersion();
        }

        return region;
    }

    /// Smooths a plane over the disc: each texel moves toward its neighbourhood mean by the
    /// stamp's strength, computed from a SNAPSHOT of the disc so the blur never feeds on
    /// itself within one stamp.
    public static MaskRegion Smooth(VegetationMask mask, uint plane, float uvX, float uvY,
        float uvRadiusX, float uvRadiusY, float amount, float coreFraction = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(mask);

        MaskRegion region = new MaskRegion();
        if (!Usable(mask, plane, uvRadiusX, uvRadiusY, amount))
        {
            return region;
        }

        int w = mask.Width;
        int h = mask.Height;
        Span<byte> px = mask.Plane(plane);

        // The snapshot the means are read from.
        byte[] before = px.ToArray();

        bool changed = false;
        BrushKernel kernel = new BrushKernel(mask.Width, mask.Height, uvX, uvY, uvRadiusX,
            uvRadiusY, amount, coreFraction);
        for (int y = kernel.Y0; y <= kernel.Y1; y++)
        {
            for (int x = kernel.X0; x <= kernel.X1; x++)
            {
                float t = kernel.Strength(x, y);
                if (t <= 0.0f)
                {
                    continue;
                }

                int sum = 0;
                int count = 0;
                for (int ny = System.Math.Max(0, y - 1);
                    ny <= System.Math.Min(h - 1, y + 1);
                    ny++)
                {
                    for (int nx = System.Math.Max(0, x - 1);
                        nx <= System.Math.Min(w - 1, x + 1);
                        nx++)
                    {
                        sum += before[(ny * w) + nx];
                        count++;
                    }
                }

                if (count == 0)
                {
                    continue;
                }

                int at = (y * w) + x;
                float mean = (float)sum / count;
                float d = before[at];
                byte q = (byte)Clamp(d + ((mean - d) * t) + 0.5f, 0.0f, 255.0f);
                if (q != px[at])
                {
                    px[at] = q;
                    changed = true;
                    region.Add(x, y);
                }
            }
        }

        if (changed)
        {
            mask.BumpVersion();
        }

        return region;
    }

    private static bool Usable(VegetationMask mask, uint plane, float uvRadiusX, float uvRadiusY,
        float amount) =>
        !mask.IsEmpty && (plane < mask.PlaneCount) && (uvRadiusX > 0.0f) && (uvRadiusY > 0.0f)
        && (amount > 0.0f);
}
