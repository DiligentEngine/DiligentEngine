using Diligent.Core;
using Diligent.Render;
using Diligent.RHI;

namespace Terrain.Tests;

/// One probe's scene: the grid, the camera, and whichever parts of the splat material the
/// case under test actually binds. Everything left null is absent, which the renderer fills
/// with its stand ins.
internal sealed class TerrainProbeConfig
{
    public Diligent.Heightfield.Heightfield? Terrain;

    public Float3 Eye = new Float3(0, 120, 0.001f);
    public Float3 Target = new Float3(0, 0, 0);
    public Float3 Up = new Float3(0, 0, 1);
    public float Fov = 1.0f;
    public ClearColor Clear = ClearColor.Black;
    public bool Skirts = true;

    /// Binds the R8 hole mask a cut grid carries. False leaves the geometry rule alone, which
    /// is what the rim the pixel shader discards is measured against.
    public bool HoleMask = true;

    /// Stands a cascaded shadow system up for the frame, so the terrain both casts into the
    /// cascade and samples it.
    public bool Shadows;

    /// The direction TO the light. Null leaves the renderer's fallback sun.
    public Float3? ToLight;

    /// Overrides the level thresholds. Empty keeps the default set.
    public float[]? Thresholds { get; set; }

    // ---- the top layer splat material; all absent means the height lit fallback ----

    public TextureViewHandle WeightView = TextureViewHandle.Invalid;
    public TextureViewHandle IndexView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseAlbedoView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseNormalView = TextureViewHandle.Invalid;
    public TextureViewHandle BaseOrmView = TextureViewHandle.Invalid;
    public float BaseTileScale = 1.0f;

    public TextureViewHandle PaletteArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle NormalArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle OrmArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle HeightArrayView = TextureViewHandle.Invalid;
    public TextureViewHandle MaskArrayView = TextureViewHandle.Invalid;

    /// Only sent when a height map is actually bound.
    public float HeightBlendContrast = 0.25f;

    /// The tangent frame follows THIS.
    public Float4x4 ChunkToWorld = Float4x4.Identity();
    public BufferHandle TileScaleBuffer = BufferHandle.Invalid;
    public ulong TileScaleGeneration;
    public uint PaletteCount;
}
