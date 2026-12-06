using System;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Heightfield;

/// The sculpt brushes: pure sample maths, which an editor tool wraps.
///
/// Each brush edits the samples under a WORLD SPACE DISC with a cosine falloff, one at the centre
/// and zero at the rim, clamps into the sample range, bumps the version if anything changed, and
/// reports the grid rectangle it touched. Nothing here needs a device or an editor, so all of it
/// is testable headless.
public static class HeightfieldSculpt
{
    /// Raises by up to strengthWorldY world units at the centre, or lowers with a negative
    /// strength, falling off to the rim.
    public static HeightfieldRegion Raise(Heightfield field, float worldX, float worldZ,
        float radius, float strengthWorldY)
    {
        ArgumentNullException.ThrowIfNull(field);

        float range = field.MaxY - field.MinY;
        float perUnit = (range > 1.0e-6f) ? (65535.0f / range) : 0.0f;

        HeightfieldRegion region = VisitBrush(field, worldX, worldZ, radius, (gx, gz, weight) =>
        {
            float sample = field.GetSample(gx, gz) + (strengthWorldY * weight * perUnit);
            field.SetSample(gx, gz, ClampSample(sample));
        });

        if (!region.IsEmpty)
        {
            field.BumpVersion();
        }

        return region;
    }

    /// Pulls toward targetWorldY by an amount in zero to one, scaled by the falloff.
    public static HeightfieldRegion Flatten(Heightfield field, float worldX, float worldZ,
        float radius, float amount, float targetWorldY)
    {
        ArgumentNullException.ThrowIfNull(field);

        float target = field.WorldYToSample(targetWorldY);

        HeightfieldRegion region = VisitBrush(field, worldX, worldZ, radius, (gx, gz, weight) =>
        {
            float sample = field.GetSample(gx, gz);
            field.SetSample(gx, gz,
                ClampSample(sample + ((target - sample) * (weight * amount))));
        });

        if (!region.IsEmpty)
        {
            field.BumpVersion();
        }

        return region;
    }

    /// Pulls each sample toward its three by three neighbourhood average by an amount in zero to
    /// one.
    public static HeightfieldRegion Smooth(Heightfield field, float worldX, float worldZ,
        float radius, float amount)
    {
        ArgumentNullException.ThrowIfNull(field);

        int size = field.Size;

        HeightfieldRegion region = VisitBrush(field, worldX, worldZ, radius, (gx, gz, weight) =>
        {
            float sum = 0.0f;
            int count = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = gx + dx;
                    int nz = gz + dz;
                    if ((nx < 0) || (nx >= size) || (nz < 0) || (nz >= size))
                    {
                        continue;
                    }

                    sum += field.GetSample(nx, nz);
                    count++;
                }
            }

            float average = (count > 0) ? (sum / count) : 0.0f;
            float sample = field.GetSample(gx, gz);
            field.SetSample(gx, gz,
                ClampSample(sample + ((average - sample) * (weight * amount))));
        });

        if (!region.IsEmpty)
        {
            field.BumpVersion();
        }

        return region;
    }

    /// Visits every grid point inside a world disc with its falloff weight, and reports the
    /// rectangle they span.
    ///
    /// The rectangle covers what was ACTUALLY touched rather than the whole clamped scan box,
    /// because the disc's corners are outside it and re-uploading them would be waste.
    public static HeightfieldRegion VisitBrush(Heightfield field, float worldX, float worldZ,
        float radius, Action<int, int, float> apply)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(apply);

        HeightfieldRegion region = new HeightfieldRegion();
        if (field.IsEmpty || (radius <= 0.0f))
        {
            return region;
        }

        int size = field.Size;
        Float2 worldSize = field.WorldSize;
        float spanX = worldSize.X / (size - 1);
        float spanZ = worldSize.Y / (size - 1);
        Float2 center = field.WorldToGrid(worldX, worldZ);
        float gridRadiusX = radius / ((spanX > 1.0e-6f) ? spanX : 1.0f);
        float gridRadiusZ = radius / ((spanZ > 1.0e-6f) ? spanZ : 1.0f);

        int x0 = Max(0, (int)Floor(center.X - gridRadiusX));
        int x1 = Min(size - 1, (int)Ceil(center.X + gridRadiusX));
        int z0 = Max(0, (int)Floor(center.Y - gridRadiusZ));
        int z1 = Min(size - 1, (int)Ceil(center.Y + gridRadiusZ));
        float inverseRadius = 1.0f / radius;

        for (int gz = z0; gz <= z1; gz++)
        {
            for (int gx = x0; gx <= x1; gx++)
            {
                Float2 point = field.GridToWorld(gx, gz);
                float dx = point.X - worldX;
                float dz = point.Y - worldZ;
                float distance = Sqrt((dx * dx) + (dz * dz));
                if (distance >= radius)
                {
                    continue;
                }

                // One at the centre, zero at the rim.
                float weight = 0.5f + (0.5f * Cos(Pi * distance * inverseRadius));
                apply(gx, gz, weight);
                region.Add(gx, gz);
            }
        }

        return region;
    }

    /// Rounds into the sample range, so a brush cannot push a sample past the floor or the ceiling
    /// the grid's Y range defines.
    private static ushort ClampSample(float value) =>
        (ushort)(Clamp(value, 0.0f, 65535.0f) + 0.5f);
}
