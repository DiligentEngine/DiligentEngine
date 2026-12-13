using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;

namespace Terrain;

/// Cooks painted or imported splat weights into their record and two streams.
public sealed class SplatmapAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(SplatmapAsset);

    /// The SERIALIZED cooked form rather than the runtime one, as the terrain and heightfield
    /// builders also do.
    public Type ProductType => typeof(SplatWeightsSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Three, for the top weights model with its pair of rasters.
    public int Version => 3;

    /// An EDITABLE splatmap reads BOTH its sidecars, so the recipe hash has to chain their
    /// bytes: the envelope's hash does not cover a sidecar, and saving a paint stroke has to
    /// re-cook. An imported one chains its file, which the implicit file name already covers.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        SplatmapAsset splat = (SplatmapAsset)asset;
        if (splat.FileName.Value.Length == 0)
        {
            outDeps.AddSourceStream(SplatWeightsSource.WeightStream);
            outDeps.AddSourceStream(SplatWeightsSource.IndexStream);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        SplatmapAsset splat = (SplatmapAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SplatWeights? weights;
        if (splat.FileName.Value.Length != 0)
        {
            Result fromImage = BuildFromImage(splat, context, out weights);
            if (fromImage.IsError)
            {
                return fromImage;
            }
        }
        else
        {
            Result fromSidecars = BuildFromSidecars(splat, context, out weights);
            if (fromSidecars.IsError)
            {
                return fromSidecars;
            }
        }

        if ((weights == null) || weights.IsEmpty)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        SplatWeightsSource cooked = new SplatWeightsSource();
        SplatWeightsSource.FromWeights(weights, cooked);
        Result written = context.Output.WriteObject(cooked);
        if (written.IsError)
        {
            return written;
        }

        Result weightStream = context.Output.WriteData(SplatWeightsSource.WeightStream,
            SplatWeightsSource.WeightBlob(weights));
        return weightStream.IsError
            ? weightStream
            : context.Output.WriteData(SplatWeightsSource.IndexStream,
                SplatWeightsSource.IndexBlob(weights));
    }

    /// IMPORTED: the image is read as a fixed layer raster, red being the base's share and the
    /// rest the first three palette layers. That is the only reading of a flat image the top
    /// weights model can honestly make.
    private static Result BuildFromImage(SplatmapAsset splat, AssetBuildContext context,
        out SplatWeights? outWeights)
    {
        outWeights = null;

        List<byte> bytes = [];
        Result read = AssetSource.ReadBytes(context, splat.FileName.Value, bytes);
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

        if (image.Format != PixelFormat.RGBA8)
        {
            // Weights are eight bit per channel.
            return Result.Fail(ErrorCode.NotSupported);
        }

        outWeights = SplatBrush.FromFixedLayerRaster(image.PixelData, (int)image.Width,
            (int)image.Height);
        return Result.Ok;
    }

    /// EDITABLE: the rasters ride the source's sidecars.
    ///
    /// BOTH present is the painted pair. NEITHER is a splatmap never painted, which is all
    /// base by construction and needs no seeding. ONE without the other is a broken source and
    /// fails the cook rather than inventing the missing half.
    private static Result BuildFromSidecars(SplatmapAsset splat, AssetBuildContext context,
        out SplatWeights? outWeights)
    {
        outWeights = null;

        int width = (splat.Width > 0) ? splat.Width : 1;
        int height = (splat.Height > 0) ? splat.Height : 1;
        int expected = width * height * (int)SplatWeights.SlotCount;

        byte[] weightBlob = [];
        byte[] indexBlob = [];
        if (context.Source != null)
        {
            weightBlob = ReadStream(context.Source, SplatWeightsSource.WeightStream);
            indexBlob = ReadStream(context.Source, SplatWeightsSource.IndexStream);
        }

        if ((weightBlob.Length == expected) && (indexBlob.Length == expected))
        {
            SplatWeights painted = new SplatWeights(width, height);
            weightBlob.CopyTo(painted.Weights);
            indexBlob.CopyTo(painted.Indices);
            outWeights = painted;
            return Result.Ok;
        }

        if ((weightBlob.Length == 0) && (indexBlob.Length == 0))
        {
            // Never painted, so all base.
            outWeights = new SplatWeights(width, height);
            return Result.Ok;
        }

        // One raster without the other, or a size that disagrees.
        return Result.Fail(ErrorCode.NotSupported);
    }

    private static byte[] ReadStream(Instance instance, string name)
    {
        IStream? stream = instance.ReadData(name);
        if (stream == null)
        {
            return [];
        }

        try
        {
            int size = (int)stream.Size();
            if (size <= 0)
            {
                return [];
            }

            byte[] blob = new byte[size];
            return (stream.Read(blob) == size) ? blob : [];
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }
}
