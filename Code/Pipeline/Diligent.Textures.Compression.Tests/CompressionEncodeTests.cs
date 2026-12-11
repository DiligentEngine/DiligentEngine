using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RHI;
using Xunit;
using static Diligent.Textures.Compression.TextureCompression;

namespace Diligent.Textures.Compression.Tests;

/// The low dynamic range encoders end to end: out through the module and back through an independent
/// decoder, measured as peak signal to noise ratio.
public sealed class CompressionEncodeTests
{
    [Fact]
    public void Bc1RoundTripsAtTheExactSize()
    {
        const uint Width = 128;
        const uint Height = 128;
        List<byte> image = CompressionFixtures.MakeImage(Width, Height, false);

        List<byte> encoded = [];
        EncodeBlockCompressed(CollectionsMarshal.AsSpan(image), Width, Height,
            TextureFormat.BC1RGBAUnorm, 200, encoded);
        Assert.Equal(BlockCompressedSize(TextureFormat.BC1RGBAUnorm, Width, Height),
            (ulong)encoded.Count);

        List<byte> decoded = CompressionFixtures.DecodeBc(encoded, Width, Height,
            TextureFormat.BC1RGBAUnorm);
        double psnr = CompressionFixtures.Psnr(image, decoded, (int)Width * (int)Height, 3);

        // BC1 on a smooth ramp reconstructs well above this floor, and a broken encoder scores far
        // below it.
        Assert.True(psnr > 30.0, "BC1 did not reconstruct the ramp");
    }

    [Fact]
    public void Bc7RoundTripsAcrossAllFourChannels()
    {
        const uint Width = 128;
        const uint Height = 128;
        List<byte> image = CompressionFixtures.MakeImage(Width, Height, true);

        List<byte> encoded = [];
        EncodeBlockCompressed(CollectionsMarshal.AsSpan(image), Width, Height,
            TextureFormat.BC7RGBAUnorm, 255, encoded);
        Assert.Equal(BlockCompressedSize(TextureFormat.BC7RGBAUnorm, Width, Height),
            (ulong)encoded.Count);

        List<byte> decoded = CompressionFixtures.DecodeBc(encoded, Width, Height,
            TextureFormat.BC7RGBAUnorm);
        double psnr = CompressionFixtures.Psnr(image, decoded, (int)Width * (int)Height, 4);

        // BC7 is near lossless on a smooth gradient, and the high floor is what guards the full four
        // channel path rather than just the colour one.
        Assert.True(psnr > 40.0, "BC7 did not reconstruct the gradient");
    }

    [Fact]
    public void Astc4x4RoundTripsAtEightBitsPerTexel()
    {
        const uint Width = 128;
        const uint Height = 128;
        List<byte> image = CompressionFixtures.MakeImage(Width, Height, true);

        List<byte> encoded = [];
        EncodeBlockCompressed(CollectionsMarshal.AsSpan(image), Width, Height,
            TextureFormat.ASTC4x4Unorm, 200, encoded);
        Assert.Equal(BlockCompressedSize(TextureFormat.ASTC4x4Unorm, Width, Height),
            (ulong)encoded.Count);

        // Sixteen bytes a 4x4 block is eight bits a texel, the same footprint as BC7.
        Assert.Equal((int)(Width / 4) * (int)(Height / 4) * 16, encoded.Count);

        List<byte> decoded = CompressionFixtures.DecodeAstc(encoded, Width, Height, false);
        Assert.Equal((int)Width * (int)Height * 4, decoded.Count);
        double psnr = CompressionFixtures.Psnr(image, decoded, (int)Width * (int)Height, 4);
        Assert.True(psnr > 40.0, "ASTC did not reconstruct the gradient");
    }

    [Fact]
    public void AnUnsupportedFormatOrNoInputEncodesNothing()
    {
        const uint Width = 8;
        const uint Height = 8;
        List<byte> image = CompressionFixtures.MakeImage(Width, Height, false);

        List<byte> encoded = [];
        EncodeBlockCompressed(CollectionsMarshal.AsSpan(image), Width, Height,
            TextureFormat.RGBA8Unorm, 128, encoded);
        Assert.Empty(encoded);

        EncodeBlockCompressed(default, Width, Height, TextureFormat.BC1RGBAUnorm, 128, encoded);
        Assert.Empty(encoded);

        // BC6H does not go through the block dispatch: it has its own entry point, and asking for it
        // here appends nothing rather than writing sixteen bytes of rubbish.
        EncodeBlockCompressed(CollectionsMarshal.AsSpan(image), Width, Height,
            TextureFormat.BC6HRGBUfloat, 128, encoded);
        Assert.Empty(encoded);
    }

    /// Fanning the block rows out changes nothing about the bytes.
    ///
    /// Each row writes its own slice and the encoders keep no state between blocks, so the parallel
    /// result must equal the serial one exactly, for every format this path writes.
    [Fact]
    public void TheRowFanOutIsByteIdenticalToTheSerialLoop()
    {
        // Not a multiple of four either way, so the edge blocks are clamp padded too.
        const uint Width = 67;
        const uint Height = 39;

        byte[] rgba = new byte[(int)Width * (int)Height * 4];
        uint seed = 0x9E3779B9;
        for (int i = 0; i < rgba.Length; i++)
        {
            unchecked
            {
                seed = (seed * 1664525) + 1013904223;
            }

            rgba[i] = (byte)(seed >> 24);
        }

        using JobSystem jobs = new JobSystem(4);

        TextureFormat[] formats =
        [
            TextureFormat.BC1RGBAUnorm, TextureFormat.BC3RGBAUnorm, TextureFormat.BC4RUnorm,
            TextureFormat.BC5RGUnorm, TextureFormat.BC7RGBAUnorm,
        ];
        foreach (TextureFormat format in formats)
        {
            List<byte> serial = [];
            List<byte> parallel = [];
            EncodeBlockCompressed(rgba, Width, Height, format, 128, serial);
            EncodeBlockCompressed(rgba, Width, Height, format, 128, parallel, jobs);

            Assert.Equal(serial.Count, parallel.Count);
            Assert.NotEmpty(serial);
            Assert.True(CollectionsMarshal.AsSpan(serial)
                .SequenceEqual(CollectionsMarshal.AsSpan(parallel)),
                $"{format}: the fan-out is byte identical");
        }
    }
}
