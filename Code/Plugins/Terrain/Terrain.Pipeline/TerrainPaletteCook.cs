using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.Textures.Pipeline;

namespace Terrain;

/// Packing the paint palette's layers into the slice major arrays the renderer samples.
public static class TerrainPaletteCook
{
    /// The neutral slice each map falls back to when a layer supplies none.
    public static readonly byte[] White = [255, 255, 255, 255];

    /// Tangent space straight up.
    public static readonly byte[] FlatNormal = [128, 128, 255, 255];

    /// Full occlusion, full roughness, no metal.
    public static readonly byte[] DefaultOrm = [255, 255, 0, 255];

    /// A half height, which is neutral in the competition between layers.
    public static readonly byte[] MidHeight = [128, 128, 128, 255];

    /// Fully covering.
    public static readonly byte[] OpaqueMask = [255, 255, 255, 255];

    /// Decodes one layer texture's SOURCE pixels as RGBA8, leaving the list EMPTY when there is
    /// nothing to decode.
    ///
    /// Through the SOURCE database. At cook time the other one holds cooked texture PRODUCTS,
    /// which may be block compressed and are not authoring assets at all, so resolving there
    /// decodes nothing. That mistake cooked every slice white once.
    public static void DecodeTextureRgba8(AssetBuildContext context, Guid id,
        List<byte> outPixels, out uint outWidth, out uint outHeight)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(outPixels);

        outPixels.Clear();
        outWidth = 1;
        outHeight = 1;

        // A single database tool sets only the one, so either answers.
        IContentDatabase? database = context.SourceDatabase ?? context.Database;
        if ((database == null) || (id == Guid.Empty))
        {
            return;
        }

        Instance? instance = database.GetInstance(id);
        if (instance?.ReadObject() is not TextureAsset texture)
        {
            return;
        }

        if (texture.FileName.Value.Length != 0)
        {
            List<byte> bytes = [];
            if (!AssetSource.ReadBytes(context, texture.FileName.Value, bytes).IsOk)
            {
                return;
            }

            Image image = new Image();
            if (!ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(bytes), image).IsOk)
            {
                return;
            }

            if (image.Format != PixelFormat.RGBA8)
            {
                return;
            }

            outWidth = image.Width;
            outHeight = image.Height;
            outPixels.AddRange(image.PixelData);
            return;
        }

        if ((texture.EmbeddedWidth > 0) && (texture.EmbeddedHeight > 0))
        {
            IStream? stream = instance.ReadData(TextureAssetBuilder.EmbeddedStreamName);
            if (stream == null)
            {
                return;
            }

            try
            {
                int expected = (int)texture.EmbeddedWidth * (int)texture.EmbeddedHeight * 4;
                if ((int)stream.Size() != expected)
                {
                    return;
                }

                byte[] blob = new byte[expected];
                if (stream.Read(blob) != expected)
                {
                    return;
                }

                outPixels.AddRange(blob);
                outWidth = texture.EmbeddedWidth;
                outHeight = texture.EmbeddedHeight;
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }
    }

    /// Whether any layer supplies this map at all. A map array is built ON DEMAND, so a terrain
    /// whose layers all lack normals carries no normal array.
    public static bool AnySet(List<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        foreach (Guid id in ids)
        {
            if (id != Guid.Empty)
            {
                return true;
            }
        }

        return false;
    }

    /// Builds one slice major, mip chained array: a small header, then every slice's whole
    /// chain. A layer with no texture, or one that will not decode, gets a slice of the
    /// default.
    public static void CookArray(AssetBuildContext context, List<Guid> ids, uint sliceCount,
        uint sliceSize, uint mipCount, int sliceBytes, ReadOnlySpan<byte> defaultTexel, bool srgb,
        List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(outBlob);

        uint[] header = [sliceSize, mipCount, sliceCount];
        const int HeaderBytes = sizeof(uint) * 3;

        outBlob.Clear();
        byte[] blob = new byte[HeaderBytes + (sliceBytes * (int)sliceCount)];
        MemoryMarshal.AsBytes<uint>(header).CopyTo(blob);

        List<byte> decoded = [];
        byte[] level = new byte[(int)sliceSize * (int)sliceSize * 4];
        byte[] next = new byte[level.Length];

        for (uint slice = 0; slice < sliceCount; slice++)
        {
            Guid id = (slice < (uint)ids.Count) ? ids[(int)slice] : Guid.Empty;
            DecodeTextureRgba8(context, id, decoded, out uint width, out uint height);
            if (decoded.Count == 0)
            {
                width = 1;
                height = 1;
                decoded.AddRange(defaultTexel[..4]);
            }

            Array.Clear(level);
            TerrainImageOps.ResizeRgba8Bilinear(CollectionsMarshal.AsSpan(decoded), width, height,
                level, sliceSize, sliceSize);

            int destination = HeaderBytes + (sliceBytes * (int)slice);
            uint dimension = sliceSize;
            int written = 0;
            for (uint m = 0; m < mipCount; m++)
            {
                int bytes = (int)dimension * (int)dimension * 4;
                level.AsSpan(0, bytes).CopyTo(blob.AsSpan(destination + written, bytes));
                written += bytes;

                if ((m + 1) < mipCount)
                {
                    uint half = (dimension > 1) ? (dimension / 2) : 1;
                    int halfBytes = (int)half * (int)half * 4;
                    if (srgb)
                    {
                        _ = TerrainImageOps.BoxHalveRgba8SrgbAware(level.AsSpan(0, bytes),
                            dimension, next.AsSpan(0, halfBytes));
                    }
                    else
                    {
                        _ = TerrainImageOps.BoxHalveRgba8(level.AsSpan(0, bytes), dimension,
                            next.AsSpan(0, halfBytes));
                    }

                    next.AsSpan(0, halfBytes).CopyTo(level);
                    dimension = half;
                }
            }
        }

        outBlob.AddRange(blob);
    }
}
