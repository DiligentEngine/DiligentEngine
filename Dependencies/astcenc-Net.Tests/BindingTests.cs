using System.Runtime.InteropServices;
using Xunit;

using static AstcEnc.AstcEncNative;

namespace AstcEnc.Tests;

/// Drives the binding against the real astcenc.
///
/// This binding has NO WRAPPER: it declares astcenc.h's own structs, so a field out of place is
/// the whole risk. The config struct is the dangerous one, at twenty seven fields, and the cheap
/// proof is that `astcenc_config_init` WRITES it: the library fills in the block size and the
/// profile that were passed, so reading them back out of the right offsets shows the layout
/// lines up. A shifted struct puts the block size where a tuning float lives and the encode then
/// fails or produces nothing.
///
/// The rest is a whole image through the codec and back, because ASTC's block layout is the
/// codec's business and an image is the only unit it accepts.
public unsafe class BindingTests
{
    /// 4x4 blocks: ASTC's commonest footprint, and one byte a texel at 8bpp.
    private const uint BlockX = 4;
    private const uint BlockY = 4;

    [Fact]
    public void ConfigInitWritesBackWhatItWasGiven()
    {
        AstcConfig config = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_FAST, 0, &config));

        // The library wrote these, which is what proves the offsets.
        Assert.Equal(AstcProfile.Ldr, config.Profile);
        Assert.Equal(BlockX, config.BlockX);
        Assert.Equal(BlockY, config.BlockY);
        Assert.Equal(1u, config.BlockZ);

        // And it filled the tuning fields with something sane rather than leaving them nought,
        // which is the other half of the layout being right.
        Assert.True(config.ChannelWeightR > 0.0f, $"channel weight {config.ChannelWeightR}");
        Assert.True(config.TunePartitionCountLimit > 0, "no partition count limit");
        Assert.True(config.TuneDbLimit > 0.0f, $"db limit {config.TuneDbLimit}");
    }

    /// The sRGB profile is a different set of defaults, so the two must not come back identical:
    /// that would mean the profile argument never reached the library.
    [Fact]
    public void TheProfileReachesTheLibrary()
    {
        AstcConfig ldr = default;
        AstcConfig srgb = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_MEDIUM, 0, &ldr));
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.LdrSrgb, BlockX, BlockY,
            1, ASTCENC_PRE_MEDIUM, 0, &srgb));

        Assert.Equal(AstcProfile.Ldr, ldr.Profile);
        Assert.Equal(AstcProfile.LdrSrgb, srgb.Profile);
    }

    /// Every error the enum names comes back from the call that produces it, which is how a
    /// caller tells a bad block size from a bad profile.
    [Fact]
    public void TheErrorCodesAreTheOnesTheEnumNames()
    {
        AstcConfig config = default;

        // 3x3 is not a legal 2D ASTC footprint.
        Assert.Equal(AstcError.BadBlockSize, astcenc_config_init(AstcProfile.Ldr, 3, 3, 1,
            ASTCENC_PRE_FAST, 0, &config));

        // Above ASTCENC_PRE_EXHAUSTIVE.
        Assert.Equal(AstcError.BadQuality, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY,
            1, 200.0f, 0, &config));

        // A flag the library does not define.
        Assert.Equal(AstcError.BadFlags, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_FAST, 0x8000u, &config));
    }

    /// Read from the library rather than restated: every code has a name, and they differ.
    [Fact]
    public void EveryErrorCodeHasItsOwnName()
    {
        string success = Name(AstcError.Success);
        string badBlock = Name(AstcError.BadBlockSize);
        string notImplemented = Name(AstcError.NotImplemented);

        Assert.NotEmpty(success);
        Assert.NotEmpty(badBlock);
        Assert.NotEqual(success, badBlock);
        Assert.NotEqual(badBlock, notImplemented);
    }

    /// A whole image encoded and decoded. A flat colour is the one case a lossy codec must get
    /// nearly exactly, so it is what the round trip asserts.
    [Fact]
    public void AFlatImageRoundTripsThroughTheCodec()
    {
        const uint Width = 16;
        const uint Height = 16;

        byte[] source = new byte[Width * Height * 4];
        for (int i = 0; i < Width * Height; i++)
        {
            source[(i * 4) + 0] = 180;
            source[(i * 4) + 1] = 60;
            source[(i * 4) + 2] = 220;
            source[(i * 4) + 3] = 255;
        }

        // Sixteen bytes a block, and the block count is the image rounded up.
        uint blocksX = (Width + BlockX - 1) / BlockX;
        uint blocksY = (Height + BlockY - 1) / BlockY;
        byte[] encoded = new byte[blocksX * blocksY * 16];
        byte[] decoded = new byte[source.Length];

        AstcConfig config = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_MEDIUM, 0, &config));

        void* context = null;
        Assert.Equal(AstcError.Success, astcenc_context_alloc(&config, 1, &context, null));
        Assert.True(context != null);
        try
        {
            AstcSwizzle swizzle = AstcSwizzle.Identity;

            fixed (byte* sourceBytes = source)
            fixed (byte* encodedBytes = encoded)
            fixed (byte* decodedBytes = decoded)
            {
                // Data is an ARRAY OF SLICE POINTERS, one a Z layer, so a flat image passes the
                // address of a single pointer. Getting this wrong is an immediate crash, which
                // is why it is worth saying out loud here.
                void* sourceSlice = sourceBytes;
                AstcImage image = new AstcImage
                {
                    DimX = Width,
                    DimY = Height,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &sourceSlice,
                };

                Assert.Equal(AstcError.Success, astcenc_compress_image(context, &image,
                    &swizzle, encodedBytes, (nuint)encoded.Length, 0));

                // Something was actually written: an all zero payload would decode to black and
                // the round trip below would catch it, but this says which half went wrong.
                Assert.Contains(encoded, b => b != 0);

                void* decodedSlice = decodedBytes;
                AstcImage back = new AstcImage
                {
                    DimX = Width,
                    DimY = Height,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &decodedSlice,
                };

                // A decode on a context that has just encoded needs the reset, which is the rule
                // the two reset calls exist for.
                Assert.Equal(AstcError.Success, astcenc_decompress_reset(context));
                Assert.Equal(AstcError.Success, astcenc_decompress_image(context, encodedBytes,
                    (nuint)encoded.Length, &back, &swizzle, 0));
            }
        }
        finally
        {
            astcenc_context_free(context);
        }

        // A flat block is what ASTC is best at: a couple of levels out, not a couple of dozen.
        for (int i = 0; i < Width * Height; i++)
        {
            Assert.InRange(decoded[(i * 4) + 0], 180 - 6, 180 + 6);
            Assert.InRange(decoded[(i * 4) + 1], 60 - 6, 60 + 6);
            Assert.InRange(decoded[(i * 4) + 2], 220 - 6, 220 + 6);
            Assert.InRange(decoded[(i * 4) + 3], 249, 255);
        }
    }

    /// Two images on one context, which is what a cook does, and the reset between them is
    /// required rather than advisory.
    [Fact]
    public void OneContextEncodesTwoImagesWithAResetBetween()
    {
        const uint Side = 8;
        uint blocks = ((Side + BlockX - 1) / BlockX) * ((Side + BlockY - 1) / BlockY);

        AstcConfig config = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_FASTEST, 0, &config));

        void* context = null;
        Assert.Equal(AstcError.Success, astcenc_context_alloc(&config, 1, &context, null));
        try
        {
            byte[] first = Solid(Side, 255, 0, 0);
            byte[] second = Solid(Side, 0, 0, 255);
            byte[] firstOut = new byte[blocks * 16];
            byte[] secondOut = new byte[blocks * 16];

            Encode(context, Side, first, firstOut);
            Assert.Equal(AstcError.Success, astcenc_compress_reset(context));
            Encode(context, Side, second, secondOut);

            // Red and blue do not encode to the same bytes, which is the point of the reset
            // working: a context that kept the first image's state would repeat it.
            Assert.NotEqual(firstOut, secondOut);
        }
        finally
        {
            astcenc_context_free(context);
        }
    }

    /// A decode only context costs far less to allocate and cannot encode. Both halves of that
    /// are the flag reaching the library.
    [Fact]
    public void ADecodeOnlyContextRefusesToEncode()
    {
        const uint Side = 8;
        uint blocks = ((Side + BlockX - 1) / BlockX) * ((Side + BlockY - 1) / BlockY);

        AstcConfig config = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_FASTEST, ASTCENC_FLG_DECOMPRESS_ONLY, &config));
        Assert.Equal(ASTCENC_FLG_DECOMPRESS_ONLY, config.Flags & ASTCENC_FLG_DECOMPRESS_ONLY);

        void* context = null;
        Assert.Equal(AstcError.Success, astcenc_context_alloc(&config, 1, &context, null));
        try
        {
            byte[] source = Solid(Side, 90, 90, 90);
            byte[] output = new byte[blocks * 16];
            AstcSwizzle swizzle = AstcSwizzle.Identity;

            fixed (byte* sourceBytes = source)
            fixed (byte* outputBytes = output)
            {
                void* slice = sourceBytes;
                AstcImage image = new AstcImage
                {
                    DimX = Side,
                    DimY = Side,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &slice,
                };

                Assert.Equal(AstcError.BadContext, astcenc_compress_image(context, &image,
                    &swizzle, outputBytes, (nuint)output.Length, 0));
            }
        }
        finally
        {
            astcenc_context_free(context);
        }
    }

    /// A normal map swizzle is where the enum's non-identity members earn their place, and the
    /// flag the encoder weights for one.
    [Fact]
    public void ANormalMapSwizzleIsAccepted()
    {
        const uint Side = 8;
        uint blocks = ((Side + BlockX - 1) / BlockX) * ((Side + BlockY - 1) / BlockY);

        AstcConfig config = default;
        Assert.Equal(AstcError.Success, astcenc_config_init(AstcProfile.Ldr, BlockX, BlockY, 1,
            ASTCENC_PRE_FASTEST, ASTCENC_FLG_MAP_NORMAL, &config));

        void* context = null;
        Assert.Equal(AstcError.Success, astcenc_context_alloc(&config, 1, &context, null));
        try
        {
            byte[] source = Solid(Side, 128, 128, 255);
            byte[] output = new byte[blocks * 16];

            // Two channel normal: the X in all three colour channels and the Y in alpha, which
            // is what ASTC's normal map mode expects.
            AstcSwizzle swizzle = new AstcSwizzle
            {
                R = AstcSwz.R,
                G = AstcSwz.R,
                B = AstcSwz.R,
                A = AstcSwz.G,
            };

            fixed (byte* sourceBytes = source)
            fixed (byte* outputBytes = output)
            {
                void* slice = sourceBytes;
                AstcImage image = new AstcImage
                {
                    DimX = Side,
                    DimY = Side,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &slice,
                };

                Assert.Equal(AstcError.Success, astcenc_compress_image(context, &image,
                    &swizzle, outputBytes, (nuint)output.Length, 0));
            }

            Assert.Contains(output, b => b != 0);
        }
        finally
        {
            astcenc_context_free(context);
        }
    }

    private static byte[] Solid(uint side, byte r, byte g, byte b)
    {
        byte[] pixels = new byte[side * side * 4];
        for (int i = 0; i < side * side; i++)
        {
            pixels[(i * 4) + 0] = r;
            pixels[(i * 4) + 1] = g;
            pixels[(i * 4) + 2] = b;
            pixels[(i * 4) + 3] = 255;
        }

        return pixels;
    }

    private static void Encode(void* context, uint side, byte[] source, byte[] output)
    {
        AstcSwizzle swizzle = AstcSwizzle.Identity;
        fixed (byte* sourceBytes = source)
        fixed (byte* outputBytes = output)
        {
            void* slice = sourceBytes;
            AstcImage image = new AstcImage
            {
                DimX = side,
                DimY = side,
                DimZ = 1,
                DataType = AstcType.U8,
                Data = &slice,
            };

            Assert.Equal(AstcError.Success, astcenc_compress_image(context, &image, &swizzle,
                outputBytes, (nuint)output.Length, 0));
        }
    }

    private static string Name(AstcError status)
        => Marshal.PtrToStringUTF8((nint)astcenc_get_error_string(status)) ?? string.Empty;
}
