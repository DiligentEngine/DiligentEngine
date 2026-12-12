using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Heightfield.Pipeline;
using Diligent.Image.IO;
using Diligent.Imaging;
using Diligent.VFS;

namespace Diligent.Editor.Heightfield;

/// A heightfield's thumbnail: the source image, or the embedded "heights" stream, box filtered to
/// the tile and normalised so a low relief field still fills the ramp.
///
/// The payload is either the encoded source image as stored, or, for an embedded field, "R16 "
/// then the side as a little endian u32 then the raw 16 bit samples.
public sealed class HeightfieldThumbnailGenerator : IThumbnailGenerator
{
    private const int RawHeader = 8;

    public void AssetTypeNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        outNames.Add("HeightfieldAsset");
    }

    /// The raw payload header for `side` samples a side.
    public static void WriteRawHeader(List<byte> outPayload, uint side)
    {
        ArgumentNullException.ThrowIfNull(outPayload);

        outPayload.Add((byte)'R');
        outPayload.Add((byte)'1');
        outPayload.Add((byte)'6');
        outPayload.Add((byte)' ');
        for (int shift = 0; shift < 32; shift += 8)
        {
            outPayload.Add((byte)((side >> shift) & 0xff));
        }
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reads the asset through the serializable registry; see open question 6.")]
    public Result Prepare(Instance instance, IFileSystem sources, ThumbnailPrepared outPrepared)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(outPrepared);

        if (instance.ReadObject() is not HeightfieldAsset asset)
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

        IStream? heights = instance.ReadData("heights");
        if (heights == null)
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        // The header says how wide the grid is; the samples follow from the stream, on the
        // worker.
        WriteRawHeader(outPrepared.Header, (uint)System.Math.Max(asset.Size, 1));
        outPrepared.TakeStream(heights);
        return Result.Ok;
    }

    public Result Generate(ReadOnlySpan<byte> payload, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(outImage);

        Imaging.Image decoded = new Imaging.Image();
        ReadOnlySpan<ushort> samples;
        uint width;
        uint height;
        if ((payload.Length > RawHeader) && (payload[0] == (byte)'R')
            && (payload[1] == (byte)'1') && (payload[2] == (byte)'6')
            && (payload[3] == (byte)' '))
        {
            uint side = payload[4] | ((uint)payload[5] << 8) | ((uint)payload[6] << 16)
                | ((uint)payload[7] << 24);
            int expected = (int)side * (int)side * 2;
            if ((side == 0) || (payload.Length - RawHeader < expected))
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }

            samples = MemoryMarshal.Cast<byte, ushort>(payload[RawHeader..]);
            width = side;
            height = side;
        }
        else
        {
            Result read = ImageIO.LoadImage16FromMemory(payload, decoded);
            if (read.IsError)
            {
                return read;
            }

            samples = MemoryMarshal.Cast<byte, ushort>(decoded.PixelData);
            width = decoded.Width;
            height = decoded.Height;
        }

        if ((width == 0) || (height == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        ushort minSample = 65535;
        ushort maxSample = 0;
        int count = (int)width * (int)height;
        for (int i = 0; i < count; i++)
        {
            minSample = System.Math.Min(minSample, samples[i]);
            maxSample = System.Math.Max(maxSample, samples[i]);
        }

        uint range = System.Math.Max(1u, (uint)maxSample - minSample);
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
                ulong sum = 0;
                uint n = 0;
                for (uint sy = y0; sy < y1; sy++)
                {
                    for (uint sx = x0; sx < x1; sx++)
                    {
                        sum += samples[(int)((sy * width) + sx)];
                        n++;
                    }
                }

                uint normalized = ((uint)(sum / n) - minSample) * 255u / range;
                byte g = (byte)System.Math.Min(normalized, 255u);
                int texel = (((int)y * (int)tile) + (int)x) * 4;
                destination[texel] = g;
                destination[texel + 1] = g;
                destination[texel + 2] = g;
                destination[texel + 3] = 255;
            }
        }

        outImage.ReplaceData(tile, tile, PixelFormat.RGBA8, destination);
        return Result.Ok;
    }
}
