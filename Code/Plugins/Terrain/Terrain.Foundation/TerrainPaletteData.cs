using System.Collections.Generic;

namespace Terrain;

/// The cook built paint palette texels: every palette albedo resized to ONE common slice size
/// and mip chained, concatenated slice major.
///
/// CPU side, the way the heightfield and the weights are: the renderer derives and caches the
/// GPU texture array from it, keyed by identity. It rides the terrain's own cooked instance
/// as a sidecar rather than being a resource of its own.
public sealed class TerrainPaletteData
{
    /// The sidecar streams. The normal, occlusion, height and mask streams are ABSENT when no
    /// palette layer uses that map. A stream name has no dot (Sidecars.IsStreamName).
    public const string AlbedoStream = "palette";
    public const string NormalStream = "paletteNormal";
    public const string OrmStream = "paletteOrm";
    public const string HeightStream = "paletteHeight";
    public const string MaskStream = "paletteMask";

    /// The square slice's side, which is a power of two.
    public uint SliceSize;

    /// Mips per slice, down to one by one.
    public uint MipCount;

    /// The palette's layer count at cook time.
    public uint SliceCount;

    /// Shares the splat weights' identity domain, and is a cache key rather than a reference.
    public ulong Uid { get; } = SplatWeights.NextUid();

    /// The ALBEDO array: each slice its own full mip chain, one after another.
    public List<byte> Texels { get; } = [];

    /// The other arrays are built ON DEMAND, and empty means absent: no palette layer used
    /// that map, so the renderer binds a one by one stand in instead. A present array shares
    /// the albedo's geometry.
    public List<byte> NormalTexels { get; } = [];
    public List<byte> OrmTexels { get; } = [];
    public List<byte> HeightTexels { get; } = [];
    public List<byte> MaskTexels { get; } = [];

    /// What one array must weigh at this geometry.
    public int ArrayBytes => SliceBytes(SliceSize, MipCount) * (int)SliceCount;

    public bool IsValid =>
        (SliceSize > 0) && (MipCount > 0) && (SliceCount > 0) && (Texels.Count == ArrayBytes);

    public bool HasNormal => IsValid && (NormalTexels.Count == ArrayBytes);

    public bool HasOrm => IsValid && (OrmTexels.Count == ArrayBytes);

    public bool HasHeight => IsValid && (HeightTexels.Count == ArrayBytes);

    public bool HasMask => IsValid && (MaskTexels.Count == ArrayBytes);

    /// The bytes of one slice's full mip chain at a geometry.
    public static int SliceBytes(uint sliceSize, uint mipCount)
    {
        int total = 0;
        uint dimension = sliceSize;
        for (uint m = 0; m < mipCount; m++)
        {
            total += (int)dimension * (int)dimension * 4;
            dimension = (dimension > 1) ? (dimension / 2) : 1;
        }

        return total;
    }
}
