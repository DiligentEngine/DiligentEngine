using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.VFS;

namespace Terrain;

/// A splatmap's thumbnail: each texel's four slot weights blended between four fixed slot
/// colours, box filtered to the tile, so a painted region reads as a distinct hue per
/// dominant slot.
///
/// The payload is either the encoded source image as stored, or, for an embedded raster,
/// "SPLT" then the width and height as little endian u32 then the raw four byte texels of
/// the weight stream.
public sealed class SplatmapThumbnailGenerator : IThumbnailGenerator
{
    private const int RawHeader = 12;

    private static readonly byte[][] SlotColor =
    [
        [96, 128, 72],   // moss
        [168, 138, 92],  // sand
        [110, 116, 128], // rock
        [196, 186, 74],  // gold
    ];

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("SplatmapAsset");
    }

    /// The raw payload header for a `width` by `height` raster.
    public static void WriteRawHeader(List<byte> outPayload, uint width, uint height)
    {
        ArgumentNullException.ThrowIfNull(outPayload);

        outPayload.Add((byte)'S');
        outPayload.Add((byte)'P');
        outPayload.Add((byte)'L');
        outPayload.Add((byte)'T');
        AppendU32(outPayload, width);
        AppendU32(outPayload, height);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry; see open question 6.")]
    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(outPrepared);

        if (instance.ReadObject() is not SplatmapAsset asset)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (!asset.FileName.IsEmpty)
        {
            IStream? stream = sources.Open(asset.FileName.Value, FileMode.Read);
            if ((stream != null) && stream.IsValid)
            {
                // Handed over UNREAD: the encoded image is drained on the worker, no header.
                outPrepared.TakeStream(stream);
                return Result.Ok;
            }

            (stream as IDisposable)?.Dispose();
        }

        IStream? weights = instance.ReadData("pixels");
        if (weights == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The header says how large the raster is; the weights follow from the stream, on the
        // worker.
        WriteRawHeader(outPrepared.Header, (uint)System.Math.Max(asset.Width, 1),
            (uint)System.Math.Max(asset.Height, 1));
        outPrepared.TakeStream(weights);
        return Result.Ok;
    }

    public Result Generate(ReadOnlySpan<byte> payload, Image outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);

        Image decoded = new Image();
        ReadOnlySpan<byte> weights;
        uint width;
        uint height;
        if ((payload.Length > RawHeader) && (payload[0] == (byte)'S')
            && (payload[1] == (byte)'P') && (payload[2] == (byte)'L')
            && (payload[3] == (byte)'T'))
        {
            width = ReadU32(payload, 4);
            height = ReadU32(payload, 8);
            int expected = (int)width * (int)height * 4;
            if ((width == 0) || (height == 0) || ((payload.Length - RawHeader) < expected))
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            weights = payload[RawHeader..];
        }
        else
        {
            Result read = ImageIO.LoadImageFromMemory(payload, decoded);
            if (read.IsError)
            {
                return read;
            }

            if (decoded.Format != PixelFormat.RGBA8)
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            weights = decoded.PixelData;
            width = decoded.Width;
            height = decoded.Height;
        }

        if ((width == 0) || (height == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        uint tile = ThumbnailService.ThumbnailSize;
        byte[] destination = new byte[(int)tile * (int)tile * 4];
        for (uint y = 0; y < tile; y++)
        {
            uint y0 = y * height / tile;
            uint y1 = System.Math.Max(y0 + 1, (y + 1) * height / tile);
            for (uint x = 0; x < tile; x++)
            {
                uint x0 = x * width / tile;
                uint x1 = System.Math.Max(x0 + 1, (x + 1) * width / tile);
                uint[] slot = [0, 0, 0, 0];
                uint n = 0;
                for (uint sy = y0; sy < y1; sy++)
                {
                    for (uint sx = x0; sx < x1; sx++)
                    {
                        int p = (((int)sy * (int)width) + (int)sx) * 4;
                        for (int k = 0; k < 4; k++)
                        {
                            slot[k] += weights[p + k];
                        }

                        n++;
                    }
                }

                uint total = 0;
                uint[] color = [0, 0, 0];
                for (int k = 0; k < 4; k++)
                {
                    uint w = slot[k] / n;
                    total += w;
                    for (int c = 0; c < 3; c++)
                    {
                        color[c] += (uint)SlotColor[k][c] * w;
                    }
                }

                int texel = (((int)y * (int)tile) + (int)x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    destination[texel + c] = (byte)((total > 0)
                        ? System.Math.Min(color[c] / total, 255u)
                        : 30u);
                }

                destination[texel + 3] = 255;
            }
        }

        outImage.ReplaceData(tile, tile, PixelFormat.RGBA8, destination);
        return Result.Ok;
    }

    private static void AppendU32(List<byte> outPayload, uint value)
    {
        for (int shift = 0; shift < 32; shift += 8)
        {
            outPayload.Add((byte)((value >> shift) & 0xff));
        }
    }

    private static uint ReadU32(ReadOnlySpan<byte> payload, int at) =>
        payload[at] | ((uint)payload[at + 1] << 8) | ((uint)payload[at + 2] << 16)
            | ((uint)payload[at + 3] << 24);
}
