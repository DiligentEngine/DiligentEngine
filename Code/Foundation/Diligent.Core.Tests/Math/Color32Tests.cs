using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Packed byte colour and conversions, the sRGB transfer functions and ToLinear.
public class Color32Tests
{
    [Fact]
    public void PackedByteColorAndConversions()
    {
        Assert.Equal(0xFFFFFFFFu, Color32.White.ToRgba8());
        Assert.Equal(0xFF0000FFu, Color32.Red.ToRgba8());
        Assert.Equal(0x00000000u, Color32.Transparent.ToRgba8());
        Assert.Equal(new Color32(0x10, 0x20, 0x30, 0x40), Color32.FromRgba8(0x10203040));

        // Float and byte conversions, with no gamma applied.
        Assert.Equal(Color32.Red, ToColor32(Color.Red));
        Assert.True(NearlyEqual(ToColor(Color32.Blue), Color.Blue));
    }

    /// Every byte value has to survive Color32 to Color to Color32 exactly, or stored pixels
    /// drift each time they are read and written.
    [Fact]
    public void EveryByteValueRoundTripsExactly()
    {
        for (uint v = 0; v <= 255; v++)
        {
            Color32 c = new Color32((byte)v, (byte)(255 - v), (byte)v, 255);
            Assert.Equal(c, ToColor32(ToColor(c)));
        }
    }

    /// ToColor32 rounds rather than truncating. Every value that came from a byte is exactly
    /// representable, so the round-trip test above cannot tell the two apart; a colour that lands
    /// between byte values can.
    [Fact]
    public void ToColor32RoundsRatherThanTruncating()
    {
        // 0.5 * 255 = 127.5, which rounds to 128 and truncates to 127.
        Assert.Equal(128, ToColor32(new Color(0.5f, 0.5f, 0.5f, 0.5f)).R);

        // Just under a byte boundary still rounds up.
        Assert.Equal(255, ToColor32(new Color(0.999f, 0.0f, 0.0f, 1.0f)).R);

        // And just over the previous one does not.
        Assert.Equal(1, ToColor32(new Color(1.4f / 255.0f, 0.0f, 0.0f, 1.0f)).R);
    }

    /// ToColor maps alpha linearly, like every other channel. A colour whose alpha is 255 would
    /// not tell, since any transfer function is the identity there.
    [Fact]
    public void ToColorMapsAlphaLinearly()
    {
        Color c = ToColor(new Color32(10, 20, 30, 128));
        Assert.True(NearlyEqual(c.A, 128.0f / 255.0f, 1.0e-6f));
        Assert.True(NearlyEqual(c.R, 10.0f / 255.0f, 1.0e-6f));
        Assert.True(NearlyEqual(c.G, 20.0f / 255.0f, 1.0e-6f));
        Assert.True(NearlyEqual(c.B, 30.0f / 255.0f, 1.0e-6f));

        // Half alpha is half, not the curve's value for it.
        Assert.True(c.A > 0.49f);
    }

    /// The constructed alpha is opaque, matching Color, and `default` is not, also matching it.
    [Fact]
    public void ConstructedIsOpaqueBlackAndDefaultIsNot()
    {
        Color32 constructed = new Color32();
        Assert.Equal(Color32.Black, constructed);
        Assert.Equal(255, constructed.A);

        Assert.Equal(0, default(Color32).A);
    }

    /// The sRGB EOTF is piecewise: a linear segment below the knee and a power curve above it.
    /// Getting the knee wrong is invisible in the midtones and wrong in the darks, which is where
    /// banding shows.
    [Fact]
    public void SrgbTransferFunctionsAtTheirEndpointsAndKnee()
    {
        Assert.True(NearlyEqual(SrgbToLinear(0.0f), 0.0f));
        Assert.True(NearlyEqual(SrgbToLinear(1.0f), 1.0f, 1.0e-5f));
        Assert.True(NearlyEqual(LinearToSrgb(0.0f), 0.0f));
        Assert.True(NearlyEqual(LinearToSrgb(1.0f), 1.0f, 1.0e-5f));

        // The two segments agree at the knee, so the curve is continuous there.
        const float KneeSrgb = 0.04045f;
        Assert.True(NearlyEqual(SrgbToLinear(KneeSrgb), KneeSrgb / 12.92f, 1.0e-6f));

        // Below the knee it is exactly linear.
        Assert.True(NearlyEqual(SrgbToLinear(0.02f), 0.02f / 12.92f, 1.0e-6f));
        Assert.True(NearlyEqual(LinearToSrgb(0.002f), 0.002f * 12.92f, 1.0e-6f));

        // Above the knee it is not: mid grey darkens noticeably, which is the whole point of
        // decoding before blending.
        Assert.True(SrgbToLinear(0.5f) < 0.25f);
        Assert.True(NearlyEqual(SrgbToLinear(0.5f), 0.21404f, 1.0e-4f));
    }

    /// The two directions are inverses across the whole range, including through the knee where a
    /// mismatched pair would diverge.
    [Fact]
    public void SrgbAndLinearAreInverses()
    {
        float[] samples = { 0.0f, 0.001f, 0.0031308f, 0.01f, 0.04045f, 0.1f, 0.5f, 0.9f, 1.0f };
        foreach (float s in samples)
        {
            Assert.True(NearlyEqual(LinearToSrgb(SrgbToLinear(s)), s, 1.0e-4f));
            Assert.True(NearlyEqual(SrgbToLinear(LinearToSrgb(s)), s, 1.0e-4f));
        }
    }

    /// ToLinear decodes RGB but leaves alpha alone. Alpha is a coverage fraction, not a colour, so
    /// gamma-decoding it would make everything translucent wrong.
    [Fact]
    public void ToLinearLeavesAlphaAlone()
    {
        Color32 half = new Color32(128, 128, 128, 128);
        Color linear = ToLinear(half);

        // Alpha is the plain 0..255 to 0..1 mapping.
        Assert.True(NearlyEqual(linear.A, 128.0f / 255.0f, 1.0e-6f));

        // RGB went through the curve, so it is well below the alpha value.
        Assert.True(linear.R < linear.A);
        Assert.True(NearlyEqual(linear.R, SrgbToLinear(128.0f / 255.0f), 1.0e-6f));

        // The endpoints are unmoved.
        Assert.True(NearlyEqual(ToLinear(Color32.White), Color.White, 1.0e-5f));
        Assert.True(NearlyEqual(ToLinear(Color32.Black), Color.Black, 1.0e-5f));
    }
}
