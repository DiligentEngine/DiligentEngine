using System;
using Diligent.Core;
using Diligent.Render;
using Diligent.RHI;

namespace Terrain;

/// One terrain, as the renderer sees it. The WHOLE terrain is a single draw list item; the
/// renderer culls and picks a level for its chunks per view.
///
/// The chunk grid and the flattened tree are a SNAPSHOT copied into the frame's arena at
/// extraction, never pointers into the manager's own storage: the snapshot is read at record
/// time, after arbitrary scene mutation, and a mid frame cache rebuild would otherwise free
/// what the recording is still walking. Here each is a borrowed memory over the frame's
/// own copy, a ReadOnlyMemory being the seam the ported render data already uses for a
/// borrowed array.
public class TerrainRenderData : RenderData
{
    /// The largest level threshold table a terrain carries inline.
    public const int MaxLodThresholds = 8;

    public ReadOnlyMemory<TerrainChunk> Chunks;
    public ReadOnlyMemory<TerrainQuadtreeNode> Nodes;
    public uint ChunkCount;
    public uint NodeCount;

    /// The HOLED chunks' own index buffers, an arena copy with one record per chunk that has
    /// holes, in chunk order.
    ///
    /// The renderer draws these for a chunk whose holes flag is set and skips an entirely cut
    /// chunk outright; every other chunk draws the shared grid.
    public ReadOnlyMemory<HoledChunkMesh> HoledMeshes;
    public uint HoledMeshCount;

    /// The R8 hole MASK, null for a grid with no holes: the HOLES pixel shaders sample it
    /// bilinearly to shape a holed chunk's rim.
    public TextureViewHandle HoleView = TextureViewHandle.Invalid;

    /// The height texture, fetched exactly rather than filtered.
    public TextureViewHandle HeightView = TextureViewHandle.Invalid;

    // ---- placement, and how a sample becomes a world height ----

    public Float4x4 ChunkToWorld = Float4x4.Identity();

    /// The heightfield's side, the texture being square at this size.
    public int GridSize;
    public Float2 WorldSizeXZ = new Float2(0.0f, 0.0f);

    /// The world height at the lowest sample.
    public float MinY;

    /// And at the highest.
    public float MaxY;

    /// DESCENDING coverage thresholds. The first is one by convention, and level nought is the
    /// fallback.
    public Buffer8<float> Thresholds;
    public uint ThresholdCount = 1;

    /// Negative holds detail longer, positive drops it sooner.
    public float LodBias;

    // ---- the splat material ----

    /// The blend weights.
    public TextureViewHandle WeightView = TextureViewHandle.Invalid;

    /// The layer indices, read EXACTLY: filtering these would interpolate one layer id into
    /// another and produce a layer nobody painted.
    public TextureViewHandle IndexView = TextureViewHandle.Invalid;

    /// The BASE layer, which shows wherever the painted weights do not sum to one. A null map
    /// binds a stand in rather than branching in the shader.
    public TextureViewHandle BaseAlbedoView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseNormalView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseOrmView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseHeightView = TextureViewHandle.Invalid;
    public float BaseTileScale = 1.0f;

    /// The paint palette: one array slice per layer, cook resized to a common size, with the
    /// per layer tile scales beside it.
    public TextureViewHandle PaletteArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle NormalArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle OrmArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle HeightArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle MaskArrayView = TextureViewHandle.Invalid;
    public BufferHandle TileScaleBuffer = BufferHandle.Invalid;

    /// Part of the renderer's bind group key, so a rebuilt palette is noticed. Never an
    /// address.
    public ulong TileScaleGeneration;
    public uint PaletteCount;

    /// The soft skirt a height blend fades over. The renderer only sends it when a height map
    /// is actually present; otherwise the plain linear blend runs.
    public float HeightBlendContrast = 0.25f;

    public TerrainRenderData() => Thresholds[0] = 1.0f;
}
