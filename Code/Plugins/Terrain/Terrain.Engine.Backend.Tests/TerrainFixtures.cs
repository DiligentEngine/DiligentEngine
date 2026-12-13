using Diligent.Core;
using Diligent.Heightfield;

namespace Terrain.Tests;

/// The grids the probes render.
internal static class TerrainFixtures
{
    /// A radial dome: highest at the centre, falling to nothing at the rim, so the normals
    /// vary and the shading has something to vary with.
    public static Diligent.Heightfield.Heightfield MakeDome()
    {
        const int Side = 129;
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(Side,
            new Float2(130.0f, 130.0f), 0.0f, 30.0f);

        float centre = (Side - 1) * 0.5f;
        for (int z = 0; z < Side; z++)
        {
            for (int x = 0; x < Side; x++)
            {
                float dx = (x - centre) / centre;
                float dz = (z - centre) / centre;
                float r = System.MathF.Min(
                    System.MathF.Sqrt((dx * dx) + (dz * dz)), 1.0f);

                // One at the centre, nought at the rim.
                float height = (System.MathF.Cos(r * 3.14159265f) * 0.5f) + 0.5f;
                grid.SetSample(x, z, (ushort)(height * 65535.0f));
            }
        }

        return grid;
    }

    /// A wall a few cells wide spanning Z, on otherwise low ground: something to cast a
    /// shadow across flat terrain.
    public static Diligent.Heightfield.Heightfield MakeRidge()
    {
        const int Side = 257;
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(Side,
            new Float2(256.0f, 256.0f), 0.0f, 60.0f);

        int centre = (Side - 1) / 2;
        for (int z = 0; z < Side; z++)
        {
            for (int x = 0; x < Side; x++)
            {
                bool wall = (x >= (centre - 3)) && (x <= (centre + 3));
                grid.SetSample(x, z, (ushort)((wall ? 0.92f : 0.05f) * 65535.0f));
            }
        }

        return grid;
    }

    /// Flat ground at a constant mid height: a clean canvas for the colour checks, where any
    /// variation in the result came from the material rather than the shape.
    public static Diligent.Heightfield.Heightfield MakeFlat()
    {
        const int Side = 129;
        Diligent.Heightfield.Heightfield grid = new Diligent.Heightfield.Heightfield(Side,
            new Float2(130.0f, 130.0f), 0.0f, 30.0f);

        for (int z = 0; z < Side; z++)
        {
            for (int x = 0; x < Side; x++)
            {
                grid.SetSample(x, z, (ushort)(0.3f * 65535.0f));
            }
        }

        return grid;
    }
}
