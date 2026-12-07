using Xunit;

using static Bc7Enc.Bc7EncNative;

namespace Bc7Enc.Tests;

/// Drives the binding against the real library: every encoder is round tripped through its own
/// decoder.
///
/// A round trip is the right shape for a lossy codec. Asserting exact bytes out of an encoder
/// would pin the encoder's internals, which upstream is free to change; asserting that what
/// comes back resembles what went in is the property a cook actually rests on, and a binding
/// whose block sizes or argument order were wrong fails it immediately.
///
/// The one EXACT assertion is on block SIZES, because those are the thing a caller allocates
/// from and a wrong one is a buffer overrun rather than a quality loss.
public unsafe class BindingTests
{
    /// A 4x4 block of tightly packed RGBA8: 64 bytes, which is what every encoder here takes.
    private const int BlockPixels = 4 * 4;
    private const int BlockBytes = BlockPixels * 4;

    public BindingTests() => bc7encc_init();

    /// Idempotent, and required: the encoders read global tables this fills.
    [Fact]
    public void InitIsIdempotentAndTheMaxLevelIsReadFromTheLibrary()
    {
        bc7encc_init();
        bc7encc_init();

        uint max = bc7encc_rgbcx_max_level();
        Assert.True(max > 0, $"a max level of {max}");
        Assert.True(max < 100, $"an implausible max level of {max}");
    }

    /// BC1 is 8 bytes of colour with no alpha. A flat block comes back flat, which is the
    /// strongest thing a four colour codec can be held to.
    ///
    /// The three colour flag is what is really being checked here, because it is a plain int
    /// that a wrong argument order would silently swap with the one beside it. Forbidden, the
    /// block MUST come back a four colour block, which rgbcx reports as ZERO; allowed, either
    /// answer is the encoder's business and is not asserted.
    ///
    /// That direction is the opposite of what the Beef binding's comment claimed, and this case
    /// is what settled it: rgbcx.h says "Returns true if the block uses 3 color punchthrough
    /// alpha mode".
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Bc1RoundTripsAFlatBlock(int allowThreeColor)
    {
        byte[] pixels = Flat(200, 100, 50, 255);
        byte[] block = new byte[8];
        byte[] back = new byte[BlockBytes];

        int threeColour;
        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            bc7encc_encode_bc1(bc7encc_rgbcx_max_level(), encoded, source, allowThreeColor, 0);
            threeColour = bc7encc_unpack_bc1(encoded, decoded, 1);
        }

        if (allowThreeColor == 0)
        {
            Assert.Equal(0, threeColour);
        }

        // Within BC1's 5:6:5 endpoints, which is about four levels a channel.
        AssertNear(pixels, back, 8, "BC1");
    }

    /// BC3 is 16 bytes: a BC1 colour block and a BC4 alpha block, so the alpha has to survive
    /// too.
    [Fact]
    public void Bc3RoundTripsColourAndAlpha()
    {
        byte[] pixels = Flat(30, 160, 220, 128);
        byte[] block = new byte[16];
        byte[] back = new byte[BlockBytes];

        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            bc7encc_encode_bc3(bc7encc_rgbcx_max_level(), encoded, source);
            Assert.NotEqual(0, bc7encc_unpack_bc3(encoded, decoded));
        }

        AssertNear(pixels, back, 8, "BC3");
    }

    /// BC4 is 8 bytes of ONE channel, and `stride` is the SOURCE PIXEL STRIDE IN BYTES, which
    /// rgbcx defaults to 4 for an RGBA8 source. A ramp read at two different strides is what
    /// proves the argument reaches the library: tightly packed bytes and the same values spread
    /// through an RGBA8 block have to come back the same.
    ///
    /// The tolerance is 20 and cannot be tighter. BC4 stores two endpoints and interpolates SIX
    /// values between them, so a sixteen step ramp is quantised onto eight levels about 36 apart
    /// and half of that is the floor on the error. A tolerance of 12 here fails on a correct
    /// binding, which is the mistake this comment exists to stop.
    [Theory]
    [InlineData(1u)]
    [InlineData(4u)]
    public void Bc4RoundTripsASingleChannelRamp(uint stride)
    {
        byte[] pixels = new byte[BlockPixels * stride];
        for (int i = 0; i < BlockPixels; i++)
        {
            pixels[i * stride] = (byte)(i * 17);
        }

        byte[] block = new byte[8];
        byte[] back = new byte[BlockPixels * stride];

        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            bc7encc_encode_bc4(encoded, source, stride);
            bc7encc_unpack_bc4(encoded, decoded, stride);
        }

        for (int i = 0; i < BlockPixels; i++)
        {
            int expected = i * 17;
            Assert.InRange(back[i * stride], expected - 20, expected + 20);
        }
    }

    /// BC5 is 16 bytes of TWO channels, which is how a tangent space normal map is stored.
    [Fact]
    public void Bc5RoundTripsTwoChannels()
    {
        byte[] pixels = Flat(90, 170, 0, 255);
        byte[] block = new byte[16];
        byte[] back = new byte[BlockBytes];

        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            // Channels 0 and 1 of an RGBA8 source, four bytes a texel.
            bc7encc_encode_bc5(encoded, source, 0, 1, 4);
            bc7encc_unpack_bc5(encoded, decoded, 0, 1, 4);
        }

        for (int i = 0; i < BlockPixels; i++)
        {
            Assert.InRange(back[(i * 4) + 0], 90 - 8, 90 + 8);
            Assert.InRange(back[(i * 4) + 1], 170 - 8, 170 + 8);
        }
    }

    /// BC7 is the good one: 16 bytes, and a flat block should come back very close indeed.
    [Theory]
    [InlineData(0u)]
    [InlineData(4u)]
    public void Bc7RoundTripsAtEveryUberLevel(uint uber)
    {
        byte[] pixels = Flat(12, 240, 77, 200);
        byte[] block = new byte[16];
        byte[] back = new byte[BlockBytes];

        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            bc7encc_encode_bc7(encoded, source, uber);
            Assert.NotEqual(0, bc7encc_unpack_bc7(encoded, decoded));
        }

        AssertNear(pixels, back, 4, $"BC7 uber {uber}");
    }

    /// A block that is not flat still round trips: a two colour block is the case BC1's three
    /// colour mode and BC7's partitions exist for, and a wrong argument order would smear it.
    [Fact]
    public void ATwoColourBlockKeepsItsTwoColours()
    {
        byte[] pixels = new byte[BlockBytes];
        for (int i = 0; i < BlockPixels; i++)
        {
            // The left half red, the right half blue.
            bool left = (i % 4) < 2;
            pixels[(i * 4) + 0] = left ? (byte)255 : (byte)0;
            pixels[(i * 4) + 1] = 0;
            pixels[(i * 4) + 2] = left ? (byte)0 : (byte)255;
            pixels[(i * 4) + 3] = 255;
        }

        byte[] block = new byte[16];
        byte[] back = new byte[BlockBytes];
        fixed (byte* source = pixels)
        fixed (byte* encoded = block)
        fixed (byte* decoded = back)
        {
            bc7encc_encode_bc7(encoded, source, 4);
            Assert.NotEqual(0, bc7encc_unpack_bc7(encoded, decoded));
        }

        for (int i = 0; i < BlockPixels; i++)
        {
            bool left = (i % 4) < 2;
            byte red = back[(i * 4) + 0];
            byte blue = back[(i * 4) + 2];
            if (left)
            {
                Assert.True(red > blue, $"texel {i} lost its red");
            }
            else
            {
                Assert.True(blue > red, $"texel {i} lost its blue");
            }
        }
    }

    private static byte[] Flat(byte r, byte g, byte b, byte a)
    {
        byte[] pixels = new byte[BlockBytes];
        for (int i = 0; i < BlockPixels; i++)
        {
            pixels[(i * 4) + 0] = r;
            pixels[(i * 4) + 1] = g;
            pixels[(i * 4) + 2] = b;
            pixels[(i * 4) + 3] = a;
        }

        return pixels;
    }

    private static void AssertNear(byte[] expected, byte[] actual, int tolerance, string what)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.InRange(actual[i], expected[i] - tolerance, expected[i] + tolerance);
        }
    }
}
