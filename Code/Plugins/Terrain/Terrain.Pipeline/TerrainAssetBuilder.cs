using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Pipeline.Core;

namespace Terrain;

/// Cooks a terrain: its references pass straight through, and its paint palette becomes the
/// texture arrays the renderer samples.
public sealed class TerrainAssetBuilder : IAssetBuilder
{
    /// The largest slice the authored size is allowed to snap up to.
    private const uint MaxSliceSize = 4096;
    private const uint MinSliceSize = 64;

    public Type AssetType => typeof(TerrainAsset);

    /// The SERIALIZED cooked form rather than the runtime resource, because the cook stamps
    /// this onto the instance and the runtime reconstructs by that name. The factory's product
    /// type is the runtime one a bind matches, as it is for textures and heightfields.
    public Type ProductType => typeof(TerrainSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Nine, after a long run of output changes: the top weights model, decoding palette
    /// albedos through the SOURCE database rather than cooking every slice white, the normal
    /// and occlusion arrays, averaging the albedo's mips in linear space, the height array and
    /// its blend contrast, the coverage masks, and finally DELETING a sidecar whose map was
    /// removed instead of leaving a stale one loading forever. Ten: the normal, occlusion,
    /// height and mask arrays are the streams paletteNormal, paletteOrm, paletteHeight and
    /// paletteMask, since a stream name has no dot.
    public int Version => 10;

    /// The palette pack READS every layer's maps, so editing one re-cooks the arrays. The
    /// base, heightfield and weights are runtime references only: they are separate products
    /// the terrain points at rather than content it bakes in.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        TerrainAsset terrain = (TerrainAsset)asset;
        Chain(terrain.PaletteAlbedoIds, outDeps);
        Chain(terrain.PaletteNormalIds, outDeps);
        Chain(terrain.PaletteOrmIds, outDeps);
        Chain(terrain.PaletteHeightIds, outDeps);
        Chain(terrain.PaletteMaskIds, outDeps);
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        TerrainAsset terrain = (TerrainAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        TerrainSource cooked = new TerrainSource
        {
            HeightfieldId = terrain.HeightfieldId,
            WeightsId = terrain.WeightsId,
            BaseAlbedoId = terrain.BaseAlbedoId,
            BaseNormalId = terrain.BaseNormalId,
            BaseOrmId = terrain.BaseOrmId,
            BaseHeightId = terrain.BaseHeightId,
            BaseTileScale = terrain.BaseTileScale,
            HeightBlendContrast = terrain.HeightBlendContrast,
            CastShadows = terrain.CastShadows,
        };

        cooked.PaletteAlbedoIds.AddRange(terrain.PaletteAlbedoIds);
        cooked.PaletteNormalIds.AddRange(terrain.PaletteNormalIds);
        cooked.PaletteOrmIds.AddRange(terrain.PaletteOrmIds);
        cooked.PaletteHeightIds.AddRange(terrain.PaletteHeightIds);
        cooked.PaletteMaskIds.AddRange(terrain.PaletteMaskIds);
        cooked.PaletteTileScales.AddRange(terrain.PaletteTileScales);

        Result written = context.Output.WriteObject(cooked);
        return written.IsOk ? CookPalette(terrain, context) : written;
    }

    private static void Chain(List<Guid> ids, AssetDependencies outDeps)
    {
        foreach (Guid id in ids)
        {
            if (id != Guid.Empty)
            {
                outDeps.Reads.Add(id);
            }
        }
    }

    private static Result CookPalette(TerrainAsset terrain, AssetBuildContext context)
    {
        string[] streams =
        [
            TerrainPaletteData.AlbedoStream,
            TerrainPaletteData.NormalStream,
            TerrainPaletteData.OrmStream,
            TerrainPaletteData.HeightStream,
            TerrainPaletteData.MaskStream,
        ];

        if (terrain.PaletteAlbedoIds.Count == 0)
        {
            // A pure base terrain: EVERY palette sidecar goes, so a terrain whose layers were
            // all removed does not keep loading the arrays it used to have.
            foreach (string stream in streams)
            {
                Result deleted = context.Output!.DeleteData(stream);
                if (deleted.IsError)
                {
                    return deleted;
                }
            }

            return Result.Ok;
        }

        // The authored size snaps up to a power of two, since the mip chain needs clean
        // halving all the way down.
        uint sliceSize = MinSliceSize;
        uint authored = (uint)System.Math.Max(terrain.PaletteTextureSize, (int)MinSliceSize);
        while ((sliceSize < authored) && (sliceSize < MaxSliceSize))
        {
            sliceSize *= 2;
        }

        uint mipCount = 1;
        for (uint d = sliceSize; d > 1; d /= 2)
        {
            mipCount++;
        }

        int sliceBytes = TerrainPaletteData.SliceBytes(sliceSize, mipCount);
        uint sliceCount = (uint)terrain.PaletteAlbedoIds.Count;

        Result WriteArray(string stream, List<Guid> ids, ReadOnlySpan<byte> defaultTexel,
            bool srgb)
        {
            List<byte> blob = [];
            TerrainPaletteCook.CookArray(context, ids, sliceCount, sliceSize, mipCount,
                sliceBytes, defaultTexel, srgb, blob);
            return context.Output!.WriteData(stream, CollectionsMarshal.AsSpan(blob));
        }

        // An optional array is written when ANY layer supplies it, and its sidecar DELETED
        // otherwise: a re-cook that drops a map must not leave the stale one behind, or the
        // factory goes on loading it and the terrain still claims to have it.
        Result WriteOrClear(string stream, List<Guid> ids, ReadOnlySpan<byte> defaultTexel,
            bool srgb) =>
            TerrainPaletteCook.AnySet(ids)
                ? WriteArray(stream, ids, defaultTexel, srgb)
                : context.Output!.DeleteData(stream);

        // The albedo is always there when the palette is not empty, and is the only sRGB one.
        Result albedo = WriteArray(TerrainPaletteData.AlbedoStream, terrain.PaletteAlbedoIds,
            TerrainPaletteCook.White, true);
        if (albedo.IsError)
        {
            return albedo;
        }

        Result normal = WriteOrClear(TerrainPaletteData.NormalStream, terrain.PaletteNormalIds,
            TerrainPaletteCook.FlatNormal, false);
        if (normal.IsError)
        {
            return normal;
        }

        Result orm = WriteOrClear(TerrainPaletteData.OrmStream, terrain.PaletteOrmIds,
            TerrainPaletteCook.DefaultOrm, false);
        if (orm.IsError)
        {
            return orm;
        }

        Result height = WriteOrClear(TerrainPaletteData.HeightStream, terrain.PaletteHeightIds,
            TerrainPaletteCook.MidHeight, false);
        if (height.IsError)
        {
            return height;
        }

        return WriteOrClear(TerrainPaletteData.MaskStream, terrain.PaletteMaskIds,
            TerrainPaletteCook.OpaqueMask, false);
    }
}
