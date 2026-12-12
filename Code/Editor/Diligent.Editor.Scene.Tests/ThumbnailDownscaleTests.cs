using System;
using System.Buffers.Binary;
using Diligent.Editor.Core;
using Diligent.Editor.Preview;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The thumbnail stage renders into a float target, which holds LINEAR values since the
/// tonemap encodes for display once. Its downscale averages in linear light and then encodes,
/// so a thumbnail is neither too dark (linear written as bytes) nor averaged in the wrong space.
public class ThumbnailDownscaleTests
{
    private const ushort HalfOne = 0x3C00;
    private const ushort HalfHalf = 0x3800;

    [Fact]
    public void ALinearSourceIsEncodedAndAveragedInLinearLight()
    {
        uint size = ThumbnailService.ThumbnailSize * ThumbnailStage.Supersample;
        Diligent.Imaging.Image tile = new Diligent.Imaging.Image(
            ThumbnailService.ThumbnailSize, ThumbnailService.ThumbnailSize,
            Diligent.Imaging.PixelFormat.RGBA8);

        // Linear half grey, half alpha: the colour encodes (0.5 is 188), the coverage does not.
        byte[] texels = Source(size, (x, c) => HalfHalf);
        ThumbnailStage.Downscale(texels, size * 8, tile);
        Assert.Equal(188, tile.PixelData[0]);
        Assert.Equal(188, tile.PixelData[1]);
        Assert.Equal(188, tile.PixelData[2]);
        Assert.Equal(128, tile.PixelData[3]);

        // Alternating black and white columns average to linear 0.5 before encoding: 188, where
        // averaging encoded values would give 128.
        texels = Source(size,
            (x, c) => (c == 3) ? HalfOne : (((x % 2) == 0) ? HalfOne : (ushort)0));
        ThumbnailStage.Downscale(texels, size * 8, tile);
        Assert.Equal(188, tile.PixelData[0]);
    }

    /// A source the size the stage renders at, every texel set by a function of its column, as the
    /// mapped rows of an RGBA16Float target: FOUR HALVES PER TEXEL in little endian bytes, which is
    /// what Downscale reads where the Beef took the mapping's pointer.
    private static byte[] Source(uint size, Func<uint, int, ushort> value)
    {
        byte[] bytes = new byte[size * size * 4 * sizeof(ushort)];
        int at = 0;
        for (uint y = 0; y < size; y++)
        {
            for (uint x = 0; x < size; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), value(x, c));
                    at += sizeof(ushort);
                }
            }
        }

        return bytes;
    }
}
