using Xunit;

namespace Bcdec.Tests;

/// Drives the binding against a BC6H block built here bit by bit, and checks what comes back is
/// what the D3D11.3 specification says it should be.
///
/// EXACT, not approximate: the block is mode 11 with every interpolation weight at zero, so every
/// texel decodes to the first endpoint and the expected half bit pattern follows straight from the
/// spec's unquantize and finish steps. Comparing half PATTERNS rather than floats leaves no
/// tolerance to hide a wrong shift in.
///
/// That property is the whole reason this library is vendored: the engine's own BC6H encoder is
/// written against the same arithmetic, and this is the independent witness that the arithmetic is
/// right.
public unsafe class BindingTests
{
    /// Three endpoints spread across the range, so a shift error in any channel shows.
    private static readonly int[] Q0 = [512, 256, 128];

    /// Never reached: every weight is zero.
    private static readonly int[] Q1 = [900, 700, 300];

    /// The spec's unquantize for a 10 bit UNSIGNED endpoint: nought stays nought, the top value
    /// saturates, and everything between sits on a 64 unit grid offset by 32.
    private static int Unquantize10(int q)
    {
        if (q <= 0)
        {
            return 0;
        }

        if (q >= 1023)
        {
            return 0xFFFF;
        }

        return (q << 6) + 32;
    }

    /// The spec's finish step: the internal value becomes the half float's bit pattern.
    private static ushort Finish(int v) => (ushort)((v * 31) >> 6);

    /// The block's 128 bits, written least significant bit first, which is BC6H's order.
    private static int WriteBlock(byte* block)
    {
        int position = 0;

        void Write(uint value, int bits)
        {
            for (int i = 0; i < bits; i++)
            {
                if (((value >> i) & 1) != 0)
                {
                    block[(position + i) >> 3] |= (byte)(1 << ((position + i) & 7));
                }
            }

            position += bits;
        }

        // Mode 11: one region, two 10 bit endpoints, no delta coding.
        Write(0x03, 5);
        for (int c = 0; c < 3; c++)
        {
            Write((uint)Q0[c], 10);
        }

        for (int c = 0; c < 3; c++)
        {
            Write((uint)Q1[c], 10);
        }

        // The anchor texel's weight, three bits because its top bit is implied.
        Write(0, 3);
        for (int i = 1; i < 16; i++)
        {
            Write(0, 4);
        }

        return position;
    }

    [Fact]
    public void TheBlockPacksToExactlyOneHundredAndTwentyEightBits()
    {
        byte* block = stackalloc byte[16];
        Assert.Equal(128, WriteBlock(block));
    }

    /// Every texel is the first endpoint, and its half bit pattern is the spec's, pattern for
    /// pattern.
    [Fact]
    public void Bc6hDecodesExactlyAsTheSpecificationDescribes()
    {
        byte* block = stackalloc byte[16];
        _ = WriteBlock(block);

        // Sixteen texels of three halves each, at the pitch the Beef's probe passed.
        ushort* halves = stackalloc ushort[48];
        Bcdec.bcdec_bc6h_half(block, halves, 3 * 4, 0);

        for (int c = 0; c < 3; c++)
        {
            ushort expected = Finish(Unquantize10(Q0[c]));
            for (int texel = 0; texel < 16; texel++)
            {
                Assert.Equal(expected, halves[(texel * 3) + c]);
            }
        }
    }

    /// And the float entry point agrees with the half one, which is what a caller measuring
    /// encoder error actually uses.
    [Fact]
    public void TheFloatEntryPointAgreesWithTheHalfOne()
    {
        byte* block = stackalloc byte[16];
        _ = WriteBlock(block);

        float* floats = stackalloc float[48];
        Bcdec.bcdec_bc6h_float(block, floats, 3 * 4, 0);

        for (int c = 0; c < 3; c++)
        {
            ushort half = Finish(Unquantize10(Q0[c]));

            // Half bits to float, for the normal range these endpoints land in.
            int exponent = ((half >> 10) & 0x1F) - 15;
            float mantissa = 1.0f + ((half & 0x3FF) / 1024.0f);
            float expected = mantissa * float.Pow(2.0f, exponent);
            Assert.True(float.Abs(floats[c] - expected) <= expected * 0.001f,
                $"channel {c} came back as {floats[c]}, expected {expected}");
        }
    }

    /// The integer entry points are reached too, so a missing export is caught here rather than
    /// in the first consumer: a BC1 block of one colour decodes to that colour in every texel.
    ///
    /// 0xFFFF is white in RGB565, and both endpoints being equal makes every weight land on it
    /// whatever the index bits say.
    [Fact]
    public void TheIntegerEntryPointsAreReachable()
    {
        byte* block = stackalloc byte[8];
        block[0] = 0xFF;
        block[1] = 0xFF;
        block[2] = 0xFF;
        block[3] = 0xFF;

        byte* rgba = stackalloc byte[16 * 4];
        Bcdec.bcdec_bc1(block, rgba, 4 * 4);

        for (int texel = 0; texel < 16; texel++)
        {
            Assert.Equal(255, rgba[(texel * 4) + 0]);
            Assert.Equal(255, rgba[(texel * 4) + 1]);
            Assert.Equal(255, rgba[(texel * 4) + 2]);
        }
    }
}
