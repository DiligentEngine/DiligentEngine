using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Pack and unpack and operations, plus the clamping, the Rgb helper and addition.
public class ColorTests
{
    [Fact]
    public void PackUnpackAndOperations()
    {
        Assert.Equal(0xFFFFFFFFu, Color.White.ToRgba8());
        Assert.Equal(0xFF0000FFu, Color.Red.ToRgba8());
        Assert.Equal(0x00000000u, Color.Transparent.ToRgba8());

        Color c = Color.FromRgba8(0xFF0000FF);
        Assert.True(NearlyEqual(c, Color.Red));

        Assert.True(NearlyEqual(
            Lerp(Color.Black, Color.White, 0.5f),
            new Color(0.5f, 0.5f, 0.5f, 1.0f)));
        Assert.True(NearlyEqual(Color.White * 0.25f, new Color(0.25f, 0.25f, 0.25f, 0.25f)));

        // Round-trips through 8-bit packing, within quantization tolerance.
        Color original = new Color(0.2f, 0.4f, 0.6f, 0.8f);
        Assert.True(NearlyEqual(Color.FromRgba8(original.ToRgba8()), original, 1.0f / 255.0f));
    }

    /// The channel order is the thing a packing routine gets wrong silently. Every channel is
    /// given a distinct value so a transposition cannot pass.
    [Fact]
    public void PackingPutsChannelsInRgbaOrder()
    {
        Color c = Color.Rgb(0x11, 0x22, 0x33, 0x44);
        Assert.Equal(0x11223344u, c.ToRgba8());

        Color back = Color.FromRgba8(0x11223344);
        Assert.True(NearlyEqual(back, c, 1.0f / 255.0f));

        // Green alone occupies the second byte.
        Assert.Equal(0x00FF00FFu, Color.Green.ToRgba8());
        Assert.Equal(0x0000FFFFu, Color.Blue.ToRgba8());
        Assert.Equal(0x000000FFu, Color.Black.ToRgba8());
    }

    /// ToRgba8 clamps rather than wrapping. An HDR colour above 1 must saturate, and a negative
    /// one must floor at zero, or the byte cast wraps into a wrong channel.
    [Fact]
    public void PackingClampsOutOfRangeComponents()
    {
        Color overbright = new Color(2.0f, 1.5f, 1.0f, 1.0f);
        Assert.Equal(0xFFFFFFFFu, overbright.ToRgba8());

        Color negative = new Color(-1.0f, -0.5f, 0.0f, 1.0f);
        Assert.Equal(0x000000FFu, negative.ToRgba8());
    }

    [Fact]
    public void RgbHelperAndAddition()
    {
        Assert.True(NearlyEqual(Color.Rgb(255, 0, 0), Color.Red));
        Assert.True(NearlyEqual(Color.Rgb(0, 0, 0, 0), Color.Transparent));

        // The alpha default is opaque.
        Assert.True(NearlyEqual(Color.Rgb(0, 0, 0), Color.Black));

        Assert.True(NearlyEqual(
            new Color(0.25f, 0.0f, 0.0f, 0.0f) + new Color(0.25f, 0.5f, 0.0f, 1.0f),
            new Color(0.5f, 0.5f, 0.0f, 1.0f)));
    }

    [Fact]
    public void LerpEndpoints()
    {
        Assert.True(NearlyEqual(Lerp(Color.Black, Color.White, 0.0f), Color.Black));
        Assert.True(NearlyEqual(Lerp(Color.Black, Color.White, 1.0f), Color.White));

        // Alpha interpolates too, which a three-channel Lerp would miss.
        Assert.True(NearlyEqual(
            Lerp(Color.Transparent, Color.White, 0.5f),
            new Color(0.5f, 0.5f, 0.5f, 0.5f)));
    }

    /// The default alpha is opaque, so a constructed Color is black rather than invisible.
    ///
    /// C# splits what Beef did not: `new Color()` runs the constructor and is opaque black, where
    /// `default(Color)` skips it and is transparent black, as every zeroed struct is. The Beef's
    /// field initialisers applied to both. So both are pinned here.
    [Fact]
    public void ConstructedIsOpaqueBlackAndDefaultIsNot()
    {
        Color constructed = new Color();
        Assert.True(NearlyEqual(constructed, Color.Black));
        Assert.Equal(1.0f, constructed.A);

        Assert.Equal(0.0f, default(Color).A);
    }

    /// An authored colour is sRGB and decodes to linear for the renderer: sRGB mid grey is linear
    /// 0.2140, white and black are fixed points, alpha is coverage and stays.
    [Fact]
    public void AnAuthoredColourDecodesToLinearForTheRenderer()
    {
        Color grey = ToLinear(new Color(0.5f, 0.5f, 0.5f, 0.5f));
        Assert.True(Abs(grey.R - 0.2140f) < 0.0005f);
        Assert.True(Abs(grey.G - 0.2140f) < 0.0005f);
        Assert.True(grey.A == 0.5f, "alpha is coverage, not decoded");
        Assert.True(NearlyEqual(ToLinear(Color.White), Color.White, 1.0e-5f));
        Assert.True(NearlyEqual(ToLinear(Color.Black), Color.Black));

        // ToSrgb inverts it, so a linear value (a glTF factor) can become an authored one.
        Color linear = new Color(0.05f, 0.3f, 0.9f, 1.0f);
        Assert.True(NearlyEqual(ToLinear(ToSrgb(linear)), linear, 1.0e-5f));

        // Over-bright stays over-bright (monotonic past 1).
        Assert.True(ToLinear(new Color(2.0f, 0.0f, 0.0f, 1.0f)).R > 1.0f);
    }

    /// Equality is exact and C# needs all four members to agree, where the Beef derived three of
    /// them from one [Commutable] operator.
    [Fact]
    public void EqualityIsExactAndConsistent()
    {
        Color a = new Color(0.25f, 0.5f, 0.75f, 1.0f);
        Color b = new Color(0.25f, 0.5f, 0.75f, 1.0f);
        Color c = new Color(0.25f, 0.5f, 0.75f, 0.5f);

        Assert.True(a == b);
        Assert.False(a != b);
        Assert.True(a.Equals(b));
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        Assert.False(a == c);
        Assert.True(a != c);
    }
}
