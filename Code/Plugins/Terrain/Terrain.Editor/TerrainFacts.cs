using System;
using System.Collections.Generic;
using System.Globalization;

namespace Terrain;

/// What a cooked terrain is, as the page's read-only rows say it: a name and its value.
public sealed class TerrainFact
{
    public TerrainFact(string name, string value)
    {
        Name = name;
        Value = value;
    }

    public string Name { get; }

    public string Value { get; }

    /// The facts of `product` (its grid, world size, chunks, layers, shadows), appended. Pure,
    /// so tested without a host.
    public static void Of(TerrainResource product, List<TerrainFact> outFacts)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(outFacts);

        Diligent.Heightfield.Heightfield? grid = product.Heightfield.Get;
        if (grid != null)
        {
            int size = grid.Size;
            int chunks = TerrainChunks.ChunksPerSide(size);
            Diligent.Core.Float2 world = grid.WorldSize;
            outFacts.Add(new TerrainFact("Grid", $"{size} x {size}"));
            outFacts.Add(new TerrainFact("World",
                $"{(long)world.X} x {(long)world.Y} m"));
            outFacts.Add(new TerrainFact("Chunks",
                $"{chunks} x {chunks} ({chunks * chunks})"));
        }
        else
        {
            outFacts.Add(new TerrainFact("Grid", "No heightfield"));
        }

        outFacts.Add(new TerrainFact("Paint layers",
            product.PaletteCount.ToString(CultureInfo.InvariantCulture)));
        outFacts.Add(new TerrainFact("Casts shadows", product.CastShadows ? "Yes" : "No"));
    }
}
