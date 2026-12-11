using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Image.IO;
using Diligent.Imaging.Resource;
using Diligent.Pipeline.Core;

namespace Diligent.Imaging.Pipeline;

/// Decodes the source file into a header and a pixel stream.
public sealed class ImageAssetBuilder : IAssetBuilder
{
    /// The stream the decoded pixels travel in, beside the envelope.
    public const string PixelStreamName = "pixels";

    public Type AssetType => typeof(ImageAsset);

    public Type ProductType => typeof(ImageResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        ImageAsset authored = (ImageAsset)asset;

        List<byte> bytes = [];
        Result read = AssetSource.ReadBytes(context, authored.FileName.Value, bytes);
        if (!read.IsOk)
        {
            return read;
        }

        Image image = new Image();
        Result decoded =
            ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(bytes), image);
        if (!decoded.IsOk)
        {
            return decoded;
        }

        ImageResource resource = new ImageResource
        {
            Width = image.Width,
            Height = image.Height,
            Format = image.Format,
            ColorSpace = authored.ColorSpace,
        };

        Result written = context.Output.WriteObject(resource);
        if (!written.IsOk)
        {
            return written;
        }

        // The PIXELS go in a stream of their own rather than into the envelope, which may be text:
        // a decoded image is bulk by definition.
        return context.Output.WriteData(PixelStreamName, image.PixelData);
    }
}
