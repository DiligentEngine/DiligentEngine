using System;
using HeightfieldGrid = Diligent.Heightfield.Heightfield;

namespace Diligent.Samples.TerrainPlayground;

/// Filling a grid with one of the playground's shapes.
public static class HeightfieldShapes
{
    /// Rewrites every sample and BUMPS THE VERSION, which is what makes the height texture and
    /// the chunk models re-upload: the grid changing in memory is not a thing the GPU notices.
    public static void Generate(HeightfieldGrid grid, TerrainType type, float amplitude,
        float frequency)
    {
        ArgumentNullException.ThrowIfNull(grid);

        int size = grid.Size;
        float centre = (size - 1) * 0.5f;

        for (int z = 0; z < size; ++z)
        {
            for (int x = 0; x < size; ++x)
            {
                float fx = x;
                float fz = z;

                // Minus one to one, from the centre out.
                float dx = (fx - centre) / centre;
                float dz = (fz - centre) / centre;
                float radius = MathF.Min(MathF.Sqrt((dx * dx) + (dz * dz)), 1.0f);

                float height = type switch
                {
                    // Layered sines, which give a landscape that rolls rather than repeats.
                    TerrainType.Hills => 0.5f
                        + (0.25f * MathF.Sin(fx * frequency) * MathF.Cos(fz * frequency))
                        + (0.15f * MathF.Sin((fx * frequency * 2.3f) + 1.7f))
                        + (0.10f * MathF.Cos(fz * frequency * 3.1f)),

                    // One at the centre, nought at the rim.
                    TerrainType.Dome => MathF.Cos(radius * 1.5707963f),

                    TerrainType.Ripple => 0.5f
                        + (0.5f * MathF.Sin(radius * 20.0f * frequency) * (1.0f - radius)),

                    // A flat top and a sloped skirt.
                    TerrainType.Plateau =>
                        System.Math.Clamp(1.5f - (radius * 2.2f), 0.0f, 1.0f),

                    _ => 0.0f,
                };

                height = System.Math.Clamp(height * amplitude, 0.0f, 1.0f);
                grid.SetSample(x, z, (ushort)(height * 65535.0f));
            }
        }

        grid.BumpVersion();
    }
}
