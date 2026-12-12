using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.Textures.Pipeline;
using Diligent.VFS;

namespace Diligent.Editor.Texture;

/// A texture's thumbnail: the source image, or the embedded pixels, box filtered into the tile,
/// letterboxed transparent, alpha shown over a checker.
///
/// The payload is either the encoded source image as stored, or, for embedded pixels, "RAW8" then
/// the width and height as little endian u32s then the RGBA8 texels.
public sealed class TextureThumbnailGenerator : IThumbnailGenerator
{
    private const int RawHeader = 12;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("TextureAsset");
    }

    /// The raw payload header for `width` by `height` RGBA8 texels.
    public static void WriteRawHeader(List<byte> outPayload, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(outPayload);

        outPayload.Add((byte)'R');
        outPayload.Add((byte)'A');
        outPayload.Add((byte)'W');
        outPayload.Add((byte)'8');
        AppendU32(outPayload, width);
        AppendU32(outPayload, height);
    }

    /// The source fit into the tile, centred; the letterbox stays transparent and any translucent
    /// texel composites over a checker so alpha reads at a glance.
    public static Result DownscaleIntoTile(Imaging.Image source, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outImage);

        if (source.Format != PixelFormat.RGBA8)
        {
            // The loaders yield RGBA8.
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        uint tile = ThumbnailService.ThumbnailSize;
        uint sourceW = source.Width;
        uint sourceH = source.Height;
        if ((sourceW == 0) || (sourceH == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        float scale = System.Math.Min((float)tile / sourceW, (float)tile / sourceH);
        uint fitW = System.Math.Max(1u, (uint)(sourceW * scale));
        uint fitH = System.Math.Max(1u, (uint)(sourceH * scale));
        uint offsetX = (tile - fitW) / 2;
        uint offsetY = (tile - fitH) / 2;

        // Zero: a transparent letterbox.
        byte[] destination = new byte[(int)tile * (int)tile * 4];
        ReadOnlySpan<byte> src = source.PixelData;
        for (uint y = 0; y < fitH; y++)
        {
            uint y0 = y * sourceH / fitH;
            uint y1 = System.Math.Max(y0 + 1, (y + 1) * sourceH / fitH);
            for (uint x = 0; x < fitW; x++)
            {
                uint x0 = x * sourceW / fitW;
                uint x1 = System.Math.Max(x0 + 1, (x + 1) * sourceW / fitW);
                uint r = 0;
                uint g = 0;
                uint b = 0;
                uint a = 0;
                uint n = 0;
                for (uint sy = y0; sy < y1; sy++)
                {
                    for (uint sx = x0; sx < x1; sx++)
                    {
                        int p = (int)(((sy * sourceW) + sx) * 4);
                        r += src[p];
                        g += src[p + 1];
                        b += src[p + 2];
                        a += src[p + 3];
                        n++;
                    }
                }

                r /= n;
                g /= n;
                b /= n;
                a /= n;
                if (a < 255)
                {
                    uint check = ((((x / 8) + (y / 8)) % 2) == 0) ? 200u : 128u;
                    r = ((r * a) + (check * (255 - a))) / 255;
                    g = ((g * a) + (check * (255 - a))) / 255;
                    b = ((b * a) + (check * (255 - a))) / 255;
                    a = 255;
                }

                int q = (int)((((y + offsetY) * tile) + x + offsetX) * 4);
                destination[q] = (byte)r;
                destination[q + 1] = (byte)g;
                destination[q + 2] = (byte)b;
                destination[q + 3] = (byte)a;
            }
        }

        outImage.ReplaceData(tile, tile, PixelFormat.RGBA8, destination);
        return Result.Ok;
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry; see open question 6.")]
    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(outPrepared);

        if (instance.ReadObject() is not TextureAsset asset)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (!asset.FileName.IsEmpty)
        {
            IStream? stream = sources.Open(asset.FileName.Value, FileMode.Read);
            if ((stream != null) && stream.IsValid)
            {
                // Handed over UNREAD: the encoded file is drained on the worker.
                outPrepared.TakeStream(stream);
                return Result.Ok;
            }

            (stream as IDisposable)?.Dispose();
        }

        if ((asset.EmbeddedWidth > 0) && (asset.EmbeddedHeight > 0))
        {
            IStream? stream = instance.ReadData("pixels");
            if (stream == null)
            {
                return Result.Fail(ErrorCode.NotFound);
            }

            // The header says how to read the raw texels; the texels themselves follow from the
            // stream, on the worker.
            WriteRawHeader(outPrepared.Header, asset.EmbeddedWidth, asset.EmbeddedHeight);
            outPrepared.TakeStream(stream);
            return Result.Ok;
        }

        return Result.Fail(ErrorCode.NotFound);
    }

    public Result Generate(ReadOnlySpan<byte> payload, Imaging.Image outImage)
    {
        Imaging.Image source = new Imaging.Image();
        if ((payload.Length > RawHeader) && (payload[0] == (byte)'R')
            && (payload[1] == (byte)'A') && (payload[2] == (byte)'W')
            && (payload[3] == (byte)'8'))
        {
            uint width = ReadU32(payload, 4);
            uint height = ReadU32(payload, 8);
            int expected = (int)width * (int)height * 4;
            if ((width == 0) || (height == 0) || (payload.Length - RawHeader < expected))
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            source.ReplaceData(width, height, PixelFormat.RGBA8,
                payload.Slice(RawHeader, expected));
        }
        else
        {
            Result read = ImageIO.LoadImageFromMemory(payload, source);
            if (read.IsError)
            {
                return read;
            }
        }

        return DownscaleIntoTile(source, outImage);
    }

    private static void AppendU32(List<byte> payload, uint value)
    {
        for (int shift = 0; shift < 32; shift += 8)
        {
            payload.Add((byte)((value >> shift) & 0xff));
        }
    }

    private static uint ReadU32(ReadOnlySpan<byte> payload, int at) =>
        payload[at] | ((uint)payload[at + 1] << 8) | ((uint)payload[at + 2] << 16)
            | ((uint)payload[at + 3] << 24);
}
