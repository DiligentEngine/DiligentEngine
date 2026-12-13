using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Terrain;

/// A terrain: the heightfield and splat weights it uses, the BASE layer, the paint palette, and
/// how it all tiles.
///
/// Everything is referenced by IDENTITY, and an asset's identity equals its cooked product's,
/// so the same reference works on both sides. Terrain has no source file of its own, which is
/// why the file name a plain asset carries goes unused.
[Category("Terrain")]
[DisplayName("Terrain")]
[Serialized]
public sealed partial class TerrainAsset : Asset
{
    /// Shared with physics and navigation, which read the same grid.
    public Guid HeightfieldId = Guid.Empty;

    /// The top weights. Empty means a pure base terrain.
    public Guid WeightsId = Guid.Empty;

    /// The base layer's maps. Each empty one falls back to a neutral default rather than
    /// failing: a terrain with only an albedo is a perfectly ordinary terrain.
    public Guid BaseAlbedoId = Guid.Empty;
    public Guid BaseNormalId = Guid.Empty;
    public Guid BaseOrmId = Guid.Empty;
    public Guid BaseHeightId = Guid.Empty;
    public float BaseTileScale = 1.0f;

    /// The paint layers, unbounded, and parallel to one another and to the tile scales.
    public List<Guid> PaletteAlbedoIds = [];
    public List<Guid> PaletteNormalIds = [];
    public List<Guid> PaletteOrmIds = [];
    public List<Guid> PaletteHeightIds = [];
    public List<Guid> PaletteMaskIds = [];
    public List<float> PaletteTileScales = [];

    /// The common slice size every palette layer is resized onto.
    public int PaletteTextureSize = 1024;

    /// How soft the skirt is where two layers compete by height.
    public float HeightBlendContrast = 0.25f;

    [DisplayName("Cast Shadows")]
    public bool CastShadows = true;
}
