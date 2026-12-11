using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Image.DDS;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Pipeline.Core;
using Diligent.RHI;
using Diligent.Textures.Compression;
using Diligent.Textures.Resource;
using SourceUsage = Diligent.Textures.Compression.TextureUsage;

namespace Diligent.Textures.Pipeline;

/// Decodes a texture's source and cooks it into a record plus a pixel stream.
public sealed class TextureAssetBuilder : IAssetBuilder
{
    /// The stream the pixels travel in, mip chain and all.
    public const string PixelStreamName = "data";

    /// The stream an EMBEDDED texture's authored pixels arrive in.
    public const string EmbeddedStreamName = "pixels";

    public Type AssetType => typeof(TextureAsset);

    public Type ProductType => typeof(TextureResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Seven, after a run of output changes for the same input: the payload gained a full mip chain,
    /// then block compression, then a normal map going to the large linear format with the packed
    /// mask guard beside it, then radiance cooking to BC6H on a BC target, then an alpha-tested
    /// texture's mipmaps averaging color weighted by alpha with its clear texels filled from the
    /// level above, then that chain stopping at four texels across. Each bump forces the re-cook the
    /// new output needs.
    public int Version => 7;

    /// Textures are THE platform variant producer: block compression on the desktop and ASTC on the
    /// mobile web, from one source. The cook salts this builder's recipe by target and cooks once
    /// per database.
    public BuildVariance Variance => BuildVariance.PlatformVariant;

    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        TextureAsset texture = (TextureAsset)asset;

        // An embedded texture reads its pixels sidecar, so the recipe hash has to chain those bytes:
        // the envelope hash does not cover a sidecar.
        if ((texture.FileName.Value.Length == 0) && (texture.EmbeddedWidth > 0))
        {
            outDeps.AddSourceStream(EmbeddedStreamName);
        }

        // A cube's file name is the +X face, which is the implicit dependency. The other five have to
        // chain in too, or editing one of them never re-cooks the cube.
        if ((texture.Shape == TextureShape.Cubemap) && (texture.FileName.Value.Length != 0))
        {
            List<string> faces = [];
            if (CubemapFaces.Detect(texture.FileName.Value, faces).IsOk)
            {
                foreach (string face in faces)
                {
                    if (face != texture.FileName.Value)
                    {
                        outDeps.AddFile(face);
                    }
                }
            }
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        TextureAsset texture = (TextureAsset)asset;
        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // Embedded mode: the sidecar IS the decoded image, which a model import produces.
        if ((texture.FileName.Value.Length == 0) && (texture.EmbeddedWidth > 0)
            && (texture.EmbeddedHeight > 0))
        {
            return BuildEmbedded(texture, context);
        }

        if (texture.Shape == TextureShape.Cubemap)
        {
            return BuildCubemap(texture, context);
        }

        List<byte> bytes = [];
        Result read = AssetSource.ReadBytes(context, texture.FileName.Value, bytes);
        if (!read.IsOk)
        {
            return read;
        }

        // A DDS is GPU ready already: its levels pass through when they fit, else level nought
        // decodes and cooks like any image. Sniffed by MAGIC, never by extension.
        if (Dds.IsDds(CollectionsMarshal.AsSpan(bytes)))
        {
            return BuildDds(texture, context, bytes);
        }

        Imaging.Image image = new Imaging.Image();
        Result decoded =
            ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(bytes), image);
        if (!decoded.IsOk)
        {
            return decoded;
        }

        return BuildFromImage(texture, context, image);
    }

    /// The image path: a decoded two dimensional image, mips by the asset's flag, and the format the
    /// policy picks.
    private static Result BuildFromImage(TextureAsset texture, AssetBuildContext context,
        Imaging.Image image)
    {
        TextureResource record = new TextureResource
        {
            Width = image.Width,
            Height = image.Height,
            DepthOrArrayLayers = 1,
            MipLevels = 1,
            Format = TextureFormatUtils.Convert(image.Format, texture.ColorSpace),
        };

        List<byte> pixels = [];
        pixels.AddRange(image.PixelData);

        // The cook's own profile per texture, so a slow phase NAMES itself rather than being guessed
        // at from a total.
        Stopwatch clock = Stopwatch.StartNew();
        long mipsMs = 0;
        long compressMs = 0;

        bool srgb = texture.ColorSpace == ImageColorSpace.Srgb;
        if (image.Format == PixelFormat.RGBA8)
        {
            if (texture.GenerateMipmaps && (texture.Shape == TextureShape.Texture2D))
            {
                record.MipLevels = TextureMipChain.Append(pixels, image.Width, image.Height, srgb,
                    texture.CoverageReference);
            }

            mipsMs = clock.ElapsedMilliseconds;

            if (texture.Shape == TextureShape.Texture2D)
            {
                TextureFormat format = record.Format;
                TextureCompress.MaybeCompress(pixels, image.Width, image.Height, record.MipLevels,
                    srgb, texture.Usage, texture.Compression, TextureCompress.ProfileFor(context),
                    ref format, context.Jobs);
                record.Format = format;
            }

            compressMs = clock.ElapsedMilliseconds - mipsMs;
        }
        else if ((texture.Shape == TextureShape.Texture2D)
            && (image.Format == PixelFormat.RGBA32F))
        {
            // Radiance, one level: a sky carries no mip chain.
            TextureFormat format = record.Format;
            TextureCompress.MaybeCompressHdr(pixels, image.Width, image.Height, texture.Usage,
                texture.Compression, TextureCompress.ProfileFor(context), ref format);
            record.Format = format;
        }

        FillSampler(texture, record);
        Result written = context.Output!.WriteObject(record);
        if (!written.IsOk)
        {
            return written;
        }

        long beforeWrite = clock.ElapsedMilliseconds;
        Result pixelsWritten = context.Output.WriteData(PixelStreamName,
            CollectionsMarshal.AsSpan(pixels));
        uint width = image.Width;
        uint height = image.Height;
        uint levels = record.MipLevels;
        long writeMs = clock.ElapsedMilliseconds - beforeWrite;
        GlobalLogger.Log(LogLevel.Information,
            $"Cook: texture {width}x{height}, {levels} level(s): mips {mipsMs} ms, compress {compressMs} ms, write {writeMs} ms");
        return pixelsWritten;
    }

    // ==================== DDS sources ====================
    //
    // A DDS carries GPU ready levels, BC blocks and a mip chain. They pass through UNTOUCHED,
    // lossless against the package and with no encode, when the authored compression is not None,
    // the target reads BC, the block format fits the asset's usage by the policy table's own rules,
    // and the file carries the mip chain the asset asks for. Otherwise level nought decodes and
    // cooks as a plain image, mips generated and format by policy, which is also the route for an
    // ASTC or uncompressed target.

    private static TextureFormat DdsFormatToRhi(DdsFormat format, bool srgb) =>
        DdsFormats.WithSrgb(format, srgb) switch
        {
            DdsFormat.BC1 => TextureFormat.BC1RGBAUnorm,
            DdsFormat.BC1Srgb => TextureFormat.BC1RGBAUnormSrgb,
            DdsFormat.BC2 => TextureFormat.BC2RGBAUnorm,
            DdsFormat.BC2Srgb => TextureFormat.BC2RGBAUnormSrgb,
            DdsFormat.BC3 => TextureFormat.BC3RGBAUnorm,
            DdsFormat.BC3Srgb => TextureFormat.BC3RGBAUnormSrgb,
            DdsFormat.BC4 => TextureFormat.BC4RUnorm,
            DdsFormat.BC4Snorm => TextureFormat.BC4RSnorm,
            DdsFormat.BC5 => TextureFormat.BC5RGUnorm,
            DdsFormat.BC5Snorm => TextureFormat.BC5RGSnorm,
            DdsFormat.BC6HUf => TextureFormat.BC6HRGBUfloat,
            DdsFormat.BC6HSf => TextureFormat.BC6HRGBFloat,
            DdsFormat.BC7 => TextureFormat.BC7RGBAUnorm,
            DdsFormat.BC7Srgb => TextureFormat.BC7RGBAUnormSrgb,

            // An uncompressed format never passes through.
            _ => TextureFormat.RGBA8Unorm,
        };

    /// Whether a block format is one this usage may carry.
    ///
    /// Normal is BC7 ALONE rather than BC5, until the shaders reconstruct Z: a BC5 normal map has no
    /// blue channel, and the forward pass reads one.
    ///
    /// The usage is the compression module's TextureUsage, what a texture is FOR, not the RHI's bind
    /// flag set of the same name.
    private static bool DdsFitsUsage(DdsFormat format, SourceUsage usage)
    {
        // The sRGB twin is the asset's call, not the file's.
        DdsFormat f = DdsFormats.WithSrgb(format, false);
        return usage switch
        {
            SourceUsage.Color => (f == DdsFormat.BC1) || (f == DdsFormat.BC2)
                || (f == DdsFormat.BC3) || (f == DdsFormat.BC7),
            SourceUsage.Normal => f == DdsFormat.BC7,
            SourceUsage.Mask => (f == DdsFormat.BC4) || (f == DdsFormat.BC7),
            SourceUsage.HDR => (f == DdsFormat.BC6HUf) || (f == DdsFormat.BC6HSf),
            _ => false,
        };
    }

    private static bool DdsPassesThrough(TextureAsset texture, DdsImage dds,
        TargetProfile profile)
    {
        if ((texture.Compression == CompressionChoice.None) || !profile.Bc)
        {
            return false;
        }

        if (!DdsFormats.IsBlockCompressed(dds.Format) || !DdsFitsUsage(dds.Format, texture.Usage))
        {
            return false;
        }

        // Mips wanted but not in the file: decode and generate them.
        bool hasSize = (dds.Width > 1) || (dds.Height > 1);
        return !(texture.GenerateMipmaps && (dds.MipLevels < 2) && hasSize);
    }

    private static Result BuildDds(TextureAsset texture, AssetBuildContext context,
        List<byte> raw)
    {
        DdsImage dds = new DdsImage();
        Result loaded = Dds.LoadDds(CollectionsMarshal.AsSpan(raw), dds);
        if (!loaded.IsOk)
        {
            string file = texture.FileName.Value;
            string why = (loaded.Error == ErrorCode.NotSupported)
                ? "a volume or a format outside the engine's set"
                : "truncated or malformed";
            GlobalLogger.Log(LogLevel.Error,
                $"Texture: {file} is not a readable DDS, being {why}");
            return loaded;
        }

        if (dds.Cubemap || (dds.ArrayLayers != 1) || (texture.Shape != TextureShape.Texture2D))
        {
            string file = texture.FileName.Value;
            GlobalLogger.Log(LogLevel.Error,
                $"Texture: {file} is a cubemap or array DDS, and only two dimensional DDS sources cook");
            return Result.Fail(ErrorCode.NotSupported);
        }

        if (!DdsPassesThrough(texture, dds, TextureCompress.ProfileFor(context)))
        {
            Imaging.Image image = new Imaging.Image();
            Result decoded = DdsDecode.DecodeLevel(dds, 0, 0, image);
            if (!decoded.IsOk)
            {
                return decoded;
            }

            return BuildFromImage(texture, context, image);
        }

        // No mips asked for means level nought alone.
        uint levels = texture.GenerateMipmaps ? dds.MipLevels : 1;
        int payload = 0;
        for (uint level = 0; level < levels; level++)
        {
            payload += dds.LevelSize(level);
        }

        TextureResource record = new TextureResource
        {
            Width = dds.Width,
            Height = dds.Height,
            DepthOrArrayLayers = 1,
            MipLevels = levels,
            Format = DdsFormatToRhi(dds.Format, texture.ColorSpace == ImageColorSpace.Srgb),
        };
        FillSampler(texture, record);

        Result written = context.Output!.WriteObject(record);
        if (!written.IsOk)
        {
            return written;
        }

        return context.Output.WriteData(PixelStreamName,
            CollectionsMarshal.AsSpan(dds.Data)[..payload]);
    }

    private static void FillSampler(TextureAsset texture, TextureResource record)
    {
        record.Shape = texture.Shape;
        record.MinFilter = texture.MinFilter;
        record.MagFilter = texture.MagFilter;
        record.WrapU = texture.WrapU;
        record.WrapV = texture.WrapV;
        record.WrapW = texture.WrapW;
        record.GenerateMipmaps = texture.GenerateMipmaps;
        record.Anisotropy = texture.Anisotropy;
    }

    /// Six faces, derived from the +X one's naming, loaded through the mount, validated square and
    /// matching, and concatenated in cube order.
    private static Result BuildCubemap(TextureAsset texture, AssetBuildContext context)
    {
        List<string> facePaths = [];
        if (!CubemapFaces.Detect(texture.FileName.Value, facePaths).IsOk
            || (facePaths.Count != 6))
        {
            // The file name matches no face convention.
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<Imaging.Image> faces = [];
        uint faceSize = 0;
        int faceBytes = 0;

        for (int i = 0; i < 6; i++)
        {
            List<byte> bytes = [];
            Result read = AssetSource.ReadBytes(context, facePaths[i], bytes);
            if (!read.IsOk)
            {
                return read;
            }

            Imaging.Image face = new Imaging.Image();
            faces.Add(face);
            Result decoded =
                ImageIO.LoadImageFromMemory(CollectionsMarshal.AsSpan(bytes), face);
            if (!decoded.IsOk)
            {
                return decoded;
            }

            if (face.Width != face.Height)
            {
                // A cube face is square.
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            if (i == 0)
            {
                faceSize = face.Width;
                faceBytes = face.PixelData.Length;
            }
            else if ((face.Width != faceSize) || (face.PixelData.Length != faceBytes)
                || (face.Format != faces[0].Format))
            {
                // Every face has to match.
                return Result.Fail(ErrorCode.InvalidArgument);
            }
        }

        if ((faceSize == 0) || (faceBytes == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        TextureResource record = new TextureResource
        {
            Width = faceSize,
            Height = faceSize,
            DepthOrArrayLayers = 6,
            MipLevels = 1,
            Format = TextureFormatUtils.Convert(faces[0].Format, texture.ColorSpace),
        };
        FillSampler(texture, record);

        Result written = context.Output!.WriteObject(record);
        if (!written.IsOk)
        {
            return written;
        }

        List<byte> pixels = [];
        foreach (Imaging.Image face in faces)
        {
            pixels.AddRange(face.PixelData);
        }

        return context.Output.WriteData(PixelStreamName, CollectionsMarshal.AsSpan(pixels));
    }

    private static Result BuildEmbedded(TextureAsset texture, AssetBuildContext context)
    {
        if (context.Source == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        IStream? stream = context.Source.ReadData(EmbeddedStreamName);
        if (stream == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        List<byte> pixels = [];
        try
        {
            long size = stream.Size();
            long expected = (long)texture.EmbeddedWidth * texture.EmbeddedHeight * 4;
            if (size != expected)
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            CollectionsMarshal.SetCount(pixels, (int)size);
            if (stream.Read(CollectionsMarshal.AsSpan(pixels)) != (int)size)
            {
                return Result.Fail(ErrorCode.Unknown);
            }
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }

        bool srgb = texture.ColorSpace == ImageColorSpace.Srgb;
        TextureResource record = new TextureResource
        {
            Width = texture.EmbeddedWidth,
            Height = texture.EmbeddedHeight,
            DepthOrArrayLayers = 1,
            MipLevels = 1,
            Format = srgb ? TextureFormat.RGBA8UnormSrgb : TextureFormat.RGBA8Unorm,
        };

        if (texture.GenerateMipmaps && (texture.Shape == TextureShape.Texture2D))
        {
            record.MipLevels = TextureMipChain.Append(pixels, texture.EmbeddedWidth,
                texture.EmbeddedHeight, srgb, texture.CoverageReference);
        }

        if (texture.Shape == TextureShape.Texture2D)
        {
            TextureFormat format = record.Format;
            TextureCompress.MaybeCompress(pixels, texture.EmbeddedWidth, texture.EmbeddedHeight,
                record.MipLevels, srgb, texture.Usage, texture.Compression,
                TextureCompress.ProfileFor(context), ref format, context.Jobs);
            record.Format = format;
        }

        FillSampler(texture, record);
        Result written = context.Output!.WriteObject(record);
        if (!written.IsOk)
        {
            return written;
        }

        return context.Output.WriteData(PixelStreamName, CollectionsMarshal.AsSpan(pixels));
    }
}
