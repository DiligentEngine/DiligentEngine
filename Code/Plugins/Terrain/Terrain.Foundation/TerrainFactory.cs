using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Resource;
using Diligent.Textures.Resource;

namespace Terrain;

/// Resolves a cooked terrain into the runtime one, binding each referenced resource through
/// the manager so the dependency edges are recorded and a reload of a heightfield or a
/// texture cascades.
///
/// A sub resource that is MISSING, meaning not cooked, or with no factory for it in a
/// headless tool, leaves that reference unbound rather than failing the terrain: a terrain
/// with no albedo still has its shape, and the renderer has stand ins for the rest.
public sealed class TerrainFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<TerrainResource>();

    public Type CookedType => typeof(TerrainSource);

    /// The bind of each sub resource goes through the manager, which is the main thread's.
    public bool SupportsAsync => false;

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(instance);

        // Something else stored under this type name is not a terrain.
        if (instance.ReadObject() is not TerrainSource source)
        {
            return null;
        }

        TerrainResource terrain = new TerrainResource
        {
            CastShadows = source.CastShadows,
            HeightBlendContrast = source.HeightBlendContrast,
        };

        // Each reference is STAMPED with its identity as well as bound. A factory built
        // product has to round trip its sub reference identities, or serializing it writes
        // nothing back, and the editor resolves the heightfield asset from this identity.
        if (source.HeightfieldId != Guid.Empty)
        {
            terrain.Heightfield.SetId(source.HeightfieldId);
            terrain.Heightfield.Bind(manager);
        }

        if (source.WeightsId != Guid.Empty)
        {
            terrain.Weights.SetId(source.WeightsId);
            terrain.Weights.Bind(manager);
        }

        TerrainLayer baseLayer = terrain.Base;
        baseLayer.TileScale = source.BaseTileScale;
        BindTexture(manager, ref baseLayer.Albedo, source.BaseAlbedoId);
        BindTexture(manager, ref baseLayer.Normal, source.BaseNormalId);
        BindTexture(manager, ref baseLayer.Orm, source.BaseOrmId);
        BindTexture(manager, ref baseLayer.Height, source.BaseHeightId);
        terrain.Base = baseLayer;

        for (int i = 0; i < source.PaletteAlbedoIds.Count; i++)
        {
            TerrainLayer layer = new TerrainLayer
            {
                TileScale = (i < source.PaletteTileScales.Count)
                    ? source.PaletteTileScales[i]
                    : 1.0f,
            };

            BindTexture(manager, ref layer.Albedo, source.PaletteAlbedoIds[i]);
            if (i < source.PaletteNormalIds.Count)
            {
                BindTexture(manager, ref layer.Normal, source.PaletteNormalIds[i]);
            }

            if (i < source.PaletteOrmIds.Count)
            {
                BindTexture(manager, ref layer.Orm, source.PaletteOrmIds[i]);
            }

            if (i < source.PaletteHeightIds.Count)
            {
                BindTexture(manager, ref layer.Height, source.PaletteHeightIds[i]);
            }

            if (i < source.PaletteMaskIds.Count)
            {
                BindTexture(manager, ref layer.Mask, source.PaletteMaskIds[i]);
            }

            terrain.Palette.Add(layer);
        }

        terrain.PaletteData = ReadPalette(instance);
        return terrain;
    }

    public object? DecodeStage(Instance instance) => null;

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// Binds and stamps a texture reference. An unset identity leaves it unbound, which is
    /// the renderer's stand in.
    private static void BindTexture(ResourceManager manager, ref Ref<Texture> reference, Guid id)
    {
        if (id == Guid.Empty)
        {
            return;
        }

        reference.SetId(id);
        reference.Bind(manager);
    }

    /// The cook built palette arrays: the albedo, plus whichever of the other maps were built.
    ///
    /// A secondary array is taken ONLY when its geometry matches the albedo's exactly. One
    /// that does not is a stale or truncated cook, and binding it beside the albedo would
    /// sample a different slice for the same layer.
    ///
    /// Null means there is no palette.
    private static TerrainPaletteData? ReadPalette(Instance instance)
    {
        List<byte> texels = [];
        if (!ReadArrayStream(instance, TerrainPaletteData.AlbedoStream, out uint sliceSize,
            out uint mipCount, out uint sliceCount, texels))
        {
            return null;
        }

        TerrainPaletteData palette = new TerrainPaletteData
        {
            SliceSize = sliceSize,
            MipCount = mipCount,
            SliceCount = sliceCount,
        };

        palette.Texels.AddRange(texels);
        if (!palette.IsValid)
        {
            return palette;
        }

        ReadMatchingStream(instance, TerrainPaletteData.NormalStream, palette,
            palette.NormalTexels);
        ReadMatchingStream(instance, TerrainPaletteData.OrmStream, palette, palette.OrmTexels);
        ReadMatchingStream(instance, TerrainPaletteData.HeightStream, palette,
            palette.HeightTexels);
        ReadMatchingStream(instance, TerrainPaletteData.MaskStream, palette, palette.MaskTexels);
        return palette;
    }

    private static void ReadMatchingStream(Instance instance, string stream,
        TerrainPaletteData palette, List<byte> outTexels)
    {
        List<byte> texels = [];
        if (!ReadArrayStream(instance, stream, out uint sliceSize, out uint mipCount,
            out uint sliceCount, texels))
        {
            return;
        }

        if ((sliceSize != palette.SliceSize) || (mipCount != palette.MipCount)
            || (sliceCount != palette.SliceCount) || (texels.Count != palette.ArrayBytes))
        {
            return;
        }

        outTexels.AddRange(texels);
    }

    /// One palette stream: a slice size, mip count and slice count, then the texels. False
    /// when the stream is absent or truncated.
    private static bool ReadArrayStream(Instance instance, string name, out uint outSliceSize,
        out uint outMipCount, out uint outSliceCount, List<byte> outTexels)
    {
        outSliceSize = 0;
        outMipCount = 0;
        outSliceCount = 0;

        IStream? stream = instance.ReadData(name);
        if (stream == null)
        {
            return false;
        }

        try
        {
            const int HeaderBytes = sizeof(uint) * 3;
            long size = stream.Size();
            if (size <= HeaderBytes)
            {
                return false;
            }

            uint[] header = new uint[3];
            if (stream.Read(MemoryMarshal.AsBytes<uint>(header)) != HeaderBytes)
            {
                return false;
            }

            outSliceSize = header[0];
            outMipCount = header[1];
            outSliceCount = header[2];

            int texelBytes = (int)size - HeaderBytes;
            byte[] blob = new byte[texelBytes];
            if (stream.Read(blob) != texelBytes)
            {
                return false;
            }

            outTexels.AddRange(blob);
            return true;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
