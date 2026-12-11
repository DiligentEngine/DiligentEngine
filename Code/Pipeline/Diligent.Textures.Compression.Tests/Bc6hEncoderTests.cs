using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.RHI;
using Xunit;
using static Diligent.Textures.Compression.TextureCompression;

namespace Diligent.Textures.Compression.Tests;

/// The engine's own BC6H encoder, measured against the vendored reference decoder.
///
/// The decoder is independent bit packing code, so a mistake in the mode 11 layout shows here rather
/// than cancelling itself out against a decoder written alongside the encoder.
public sealed class Bc6hEncoderTests
{
    [Fact]
    public void AFlatBlockRoundTripsWithinHalfPrecision()
    {
        // Sky like: one radiance across the whole block, well above one. The straddle path is what
        // lets the 4 bit weights recover the precision 10 bit endpoints drop, which is why this
        // lands near half precision rather than near a quantisation step.
        const uint Width = 4;
        const uint Height = 4;
        List<float> source = [];
        CollectionsMarshal.SetCount(source, (int)Width * (int)Height * 4);
        for (int i = 0; i < (int)Width * (int)Height; i++)
        {
            source[(i * 4) + 0] = 0.37f;
            source[(i * 4) + 1] = 2.5f;
            source[(i * 4) + 2] = 11.0f;
            source[(i * 4) + 3] = 1.0f;
        }

        List<byte> encoded = [];
        EncodeBlockCompressedHdr(CollectionsMarshal.AsSpan(source), Width, Height, 255, encoded);
        Assert.Equal(16, encoded.Count);
        Assert.Equal(16ul, BlockCompressedSize(TextureFormat.BC6HRGBUfloat, Width, Height));

        List<float> decoded = CompressionFixtures.DecodeBc6h(encoded, Width, Height);
        float relative = CompressionFixtures.MaxRelativeError(source, decoded, Width, Height);
        Assert.True(relative < 0.002f, "a flat block should land within half precision");
    }

    [Fact]
    public void AGradientReconstructsCloselyAndEdgeBlocksClamp()
    {
        // Thirteen by nine: not a multiple of four, so the right and bottom blocks replicate their
        // edge texels. A smooth radiance ramp across a wide range, offset per channel so the segment
        // through colour space is not axis aligned.
        const uint Width = 13;
        const uint Height = 9;
        List<float> source = [];
        CollectionsMarshal.SetCount(source, (int)Width * (int)Height * 4);
        for (uint y = 0; y < Height; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                float t = (float)(x + y) / (Width + Height - 2);
                int p = (int)(((y * Width) + x) * 4);

                // A realistic sky: no more than about a fifth of a change across any one block.
                source[p + 0] = 0.8f + (1.2f * t);
                source[p + 1] = 1.5f + (1.0f * t * t);
                source[p + 2] = 4.0f - (1.5f * t);
                source[p + 3] = 1.0f;
            }
        }

        List<byte> encoded = [];
        EncodeBlockCompressedHdr(CollectionsMarshal.AsSpan(source), Width, Height, 255, encoded);
        Assert.Equal(BlockCompressedSize(TextureFormat.BC6HRGBUfloat, Width, Height),
            (ulong)encoded.Count);
        Assert.Equal(4 * 3 * 16, encoded.Count);

        List<float> decoded = CompressionFixtures.DecodeBc6h(encoded, Width, Height);
        float relative = CompressionFixtures.MaxRelativeError(source, decoded, Width, Height);
        Assert.True(relative < 0.03f, "one region across a 4x4 ramp");

        // And more effort never makes it worse.
        List<byte> fast = [];
        EncodeBlockCompressedHdr(CollectionsMarshal.AsSpan(source), Width, Height, 0, fast);
        List<float> fastDecoded = CompressionFixtures.DecodeBc6h(fast, Width, Height);
        float fastRelative =
            CompressionFixtures.MaxRelativeError(source, fastDecoded, Width, Height);
        Assert.True(relative <= fastRelative + 1.0e-6f);
    }

    [Fact]
    public void TheUnsignedFormatClampsNegativesNaNAndBeyondHalfValues()
    {
        const uint Width = 4;
        const uint Height = 4;
        List<float> source = [];
        CollectionsMarshal.SetCount(source, (int)Width * (int)Height * 4);
        for (int i = 0; i < source.Count; i++)
        {
            source[i] = 1.0f;
        }

        // A negative becomes nought, a NaN becomes nought and never poisons the block, and past the
        // largest finite half becomes that half.
        source[0] = -5.0f;
        source[4] = float.NaN;
        source[8] = 1.0e9f;

        List<byte> encoded = [];
        EncodeBlockCompressedHdr(CollectionsMarshal.AsSpan(source), Width, Height, 128, encoded);
        List<float> decoded = CompressionFixtures.DecodeBc6h(encoded, Width, Height);

        Assert.True(decoded[0] >= 0.0f);
        Assert.True(decoded[3] >= 0.0f);
        Assert.False(float.IsNaN(decoded[3]), "the NaN did not spread");
        Assert.True(decoded[6] > 60000.0f);
        Assert.True(decoded[6] <= 65504.0f);

        // And no input, or an empty level, is an empty result rather than a crash.
        List<byte> empty = [];
        EncodeBlockCompressedHdr(default, 4, 4, 128, empty);
        Assert.Empty(empty);
        EncodeBlockCompressedHdr(CollectionsMarshal.AsSpan(source), 0, 4, 128, empty);
        Assert.Empty(empty);
    }
}
