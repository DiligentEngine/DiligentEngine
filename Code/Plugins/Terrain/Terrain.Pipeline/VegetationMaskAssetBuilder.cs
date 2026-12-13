using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;

namespace Terrain;

/// Cooks a vegetation mask into its metadata object plus one density stream.
public sealed class VegetationMaskAssetBuilder : IAssetBuilder
{
    /// The smallest raster anything here is allowed to have.
    private const int MinSide = 1;

    public Type AssetType => typeof(VegetationMaskAsset);

    /// The SERIALIZED cooked form rather than the runtime product, the cook stamping this onto
    /// the instance and the runtime reconstructing by that name.
    public Type ProductType => typeof(VegetationMaskSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public int Version => 1;

    /// An EMBEDDED mask, meaning one with no file name, reads its authored densities sidecar,
    /// so the recipe hash has to chain those bytes: the envelope hash does not cover a
    /// sidecar, and a paint save has to re-cook. An IMPORTED one chains the image file
    /// instead, which the implicit file name already covers.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        VegetationMaskAsset mask = (VegetationMaskAsset)asset;
        if (mask.FileName.Value.Length == 0)
        {
            outDeps.AddSourceStream(VegetationMaskSource.DensityStream);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        VegetationMaskAsset authored = (VegetationMaskAsset)asset;
        return (authored.FileName.Value.Length != 0)
            ? BuildFromImage(authored, context)
            : BuildEmbedded(authored, context);
    }

    /// An IMPORTED mask: the image's own size is the raster's, and each channel becomes one
    /// density plane, so a four channel image authors four layers at once.
    private static Result BuildFromImage(VegetationMaskAsset authored, AssetBuildContext context)
    {
        List<byte> bytes = [];
        Result read = AssetSource.ReadBytes(context, authored.FileName.Value, bytes);
        if (read.IsError)
        {
            return read;
        }

        Image image = new Image();
        Result decoded = ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(bytes), image);
        if (decoded.IsError)
        {
            return decoded;
        }

        int width = (int)image.Width;
        int height = (int)image.Height;
        if ((width < MinSide) || (height < MinSide))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The loader hands back four channels; the asset says how many of them to keep.
        const uint Channels = 4;
        uint planes = System.Math.Clamp((authored.PlaneCount == 0) ? 1 : authored.PlaneCount, 1,
            Channels);

        VegetationMask mask = new VegetationMask(width, height, planes);
        ReadOnlySpan<byte> pixels = image.PixelData;
        int texels = width * height;
        if (pixels.Length < texels * (int)Channels)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        for (uint plane = 0; plane < planes; plane++)
        {
            Span<byte> destination = mask.Plane(plane);
            for (int i = 0; i < texels; i++)
            {
                destination[i] = pixels[(i * (int)Channels) + (int)plane];
            }
        }

        return Write(mask, context);
    }

    /// An EMBEDDED mask: the authored sidecar is the truth, an empty file name being what
    /// marks it authoritative. A missing or mismatched blob leaves the planes empty, which is
    /// a mask created on a page and never painted.
    private static Result BuildEmbedded(VegetationMaskAsset authored, AssetBuildContext context)
    {
        int width = System.Math.Max(authored.Width, MinSide);
        int height = System.Math.Max(authored.Height, MinSide);
        uint planes = System.Math.Clamp((authored.PlaneCount == 0) ? 1 : authored.PlaneCount, 1,
            VegetationMask.MaxPlanes);

        VegetationMask mask = new VegetationMask(width, height, planes);
        if (context.Source != null)
        {
            IStream? stream = context.Source.ReadData(VegetationMaskSource.DensityStream);
            if (stream != null)
            {
                try
                {
                    long streamSize = stream.Size();
                    long planeBytes = (long)width * height;
                    long expected = planeBytes * planes;

                    // A blob that is a whole number of planes but not this many is an author
                    // who changed the plane COUNT after painting: keep the planes that still
                    // exist, a fresh one starting empty and a dropped one simply gone.
                    // Anything else is a dimension change, and there is no sensible way to
                    // carry a painting across that, so the planes stay empty.
                    long readable = (streamSize == expected)
                        ? streamSize
                        : (((planeBytes > 0) && ((streamSize % planeBytes) == 0))
                            ? System.Math.Min(streamSize, expected)
                            : 0);
                    if (readable > 0)
                    {
                        Span<byte> densities = mask.Densities;
                        if (stream.Read(densities[..(int)readable]) != (int)readable)
                        {
                            // A partial read: an empty mask beats half a painting.
                            densities.Clear();
                        }
                    }
                }
                finally
                {
                    (stream as IDisposable)?.Dispose();
                }
            }
        }

        return Write(mask, context);
    }

    private static Result Write(VegetationMask mask, AssetBuildContext context)
    {
        VegetationMaskSource cooked = new VegetationMaskSource();
        VegetationMaskSource.FromMask(mask, cooked);
        Result written = context.Output!.WriteObject(cooked);
        return written.IsError
            ? written
            : context.Output.WriteData(VegetationMaskSource.DensityStream,
                VegetationMaskSource.DensityBlob(mask));
    }
}
