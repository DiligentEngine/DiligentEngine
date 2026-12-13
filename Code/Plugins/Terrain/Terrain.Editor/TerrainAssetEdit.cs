using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;

namespace Terrain;

/// The terrain page's headless edits: the undo snapshot, the whole asset as bytes, and the
/// palette's structural verbs. The optional map lists are grown lazily to the albedo
/// list's length, so an asset authored before a map existed stays valid.
public static class TerrainAssetEdit
{
    /// The tile scale a new paint layer starts with.
    public const float NewLayerTileScale = 32.0f;

    public static void Snapshot(TerrainAsset asset, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(outBlob);

        outBlob.Clear();
        MemoryStream stream = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        ((ISerializable)asset).Serialize(ar);
        outBlob.AddRange(stream.Bytes);
    }

    /// Restores a snapshot over `asset`; false when it already matched, nothing read.
    public static bool Apply(TerrainAsset asset, ReadOnlySpan<byte> blob)
    {
        List<byte> current = [];
        Snapshot(asset, current);
        if (blob.SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(current)))
        {
            return false;
        }

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(blob);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        ((ISerializable)asset).Serialize(ar);
        return true;
    }

    /// Every layer list as long as the albedos, so a layer's maps line up whatever the asset
    /// kept (an older terrain has fewer maps): nil maps, the new layer's tiling.
    public static void Square(TerrainAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        int layers = asset.PaletteAlbedoIds.Count;
        List<Guid>[] lists =
        [
            asset.PaletteNormalIds, asset.PaletteOrmIds, asset.PaletteHeightIds,
            asset.PaletteMaskIds,
        ];

        foreach (List<Guid> ids in lists)
        {
            while (ids.Count < layers)
            {
                ids.Add(Guid.Empty);
            }
        }

        while (asset.PaletteTileScales.Count < layers)
        {
            asset.PaletteTileScales.Add(NewLayerTileScale);
        }
    }

    /// Appends an unset paint layer across every parallel list.
    public static void AddLayer(TerrainAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        asset.PaletteAlbedoIds.Add(Guid.Empty);
        asset.PaletteTileScales.Add(NewLayerTileScale);
        asset.PaletteNormalIds.Add(Guid.Empty);
        asset.PaletteOrmIds.Add(Guid.Empty);
        asset.PaletteHeightIds.Add(Guid.Empty);
        asset.PaletteMaskIds.Add(Guid.Empty);
    }

    /// Removes layer `index` from every parallel list that reaches it; false when there is
    /// no such layer.
    public static bool RemoveLayer(TerrainAsset asset, int index)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((index < 0) || (index >= asset.PaletteAlbedoIds.Count))
        {
            return false;
        }

        asset.PaletteAlbedoIds.RemoveAt(index);
        if (index < asset.PaletteTileScales.Count)
        {
            asset.PaletteTileScales.RemoveAt(index);
        }

        if (index < asset.PaletteNormalIds.Count)
        {
            asset.PaletteNormalIds.RemoveAt(index);
        }

        if (index < asset.PaletteOrmIds.Count)
        {
            asset.PaletteOrmIds.RemoveAt(index);
        }

        if (index < asset.PaletteHeightIds.Count)
        {
            asset.PaletteHeightIds.RemoveAt(index);
        }

        if (index < asset.PaletteMaskIds.Count)
        {
            asset.PaletteMaskIds.RemoveAt(index);
        }

        return true;
    }

    /// The list a map kind lives in.
    public static List<Guid> MapIds(TerrainAsset asset, PaletteMap map)
    {
        ArgumentNullException.ThrowIfNull(asset);

        return map switch
        {
            PaletteMap.Normal => asset.PaletteNormalIds,
            PaletteMap.Orm => asset.PaletteOrmIds,
            PaletteMap.Height => asset.PaletteHeightIds,
            _ => asset.PaletteMaskIds,
        };
    }

    /// The map id of layer `index`, Empty when that list never reached it.
    public static Guid MapId(TerrainAsset asset, PaletteMap map, int index)
    {
        List<Guid> ids = MapIds(asset, map);
        return ((index >= 0) && (index < ids.Count)) ? ids[index] : Guid.Empty;
    }

    /// Sets a per layer map, growing the list to the albedo count first; false when there
    /// is no such layer.
    public static bool SetPaletteMap(TerrainAsset asset, PaletteMap map, int index, Guid id)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if ((index < 0) || (index >= asset.PaletteAlbedoIds.Count))
        {
            return false;
        }

        List<Guid> ids = MapIds(asset, map);
        while (ids.Count < asset.PaletteAlbedoIds.Count)
        {
            ids.Add(Guid.Empty);
        }

        ids[index] = id;
        return true;
    }
}
