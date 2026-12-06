using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Imaging.Tests;

/// The procedural normal maps.
///
/// The invariant that matters across all of them is that Z stays positive: a normal pointing into
/// the surface is not a shape, it lights as a hole, and it is the kind of mistake that survives a
/// visual check on a flat-lit test scene.
public class NormalMapTests
{
    /// Encoded, an up normal is (128, 128, 255) and B is at least 128 whenever Z is positive.
    private const byte NeutralB = 128;

    [Fact]
    public void FlatIsUniformlyNeutral()
    {
        Image image = NormalMaps.CreateFlat(8, 8);

        for (uint y = 0; y < 8; y++)
        {
            for (uint x = 0; x < 8; x++)
            {
                Color32 pixel = image.GetPixel(x, y);
                Assert.Equal(128, pixel.R);
                Assert.Equal(128, pixel.G);
                Assert.Equal(255, pixel.B); // straight up
                Assert.Equal(255, pixel.A);
            }
        }
    }

    [Fact]
    public void FlatHonoursTheRequestedFormat()
    {
        Image rgb = NormalMaps.CreateFlat(4, 4, PixelFormat.RGB8);
        Assert.Equal(PixelFormat.RGB8, rgb.Format);
        Assert.Equal(new Color32(128, 128, 255, 255), rgb.GetPixel(0, 0));

        Image bgra = NormalMaps.CreateFlat(4, 4, PixelFormat.BGRA8);
        Assert.Equal(PixelFormat.BGRA8, bgra.Format);

        // Same colour, other byte order.
        Assert.Equal(new Color32(128, 128, 255, 255), bgra.GetPixel(0, 0));
    }

    /// EVERY generator keeps Z positive. This is the one property worth checking across all of
    /// them at once, because a single inverted sign anywhere lights as a hole.
    [Fact]
    public void EveryGeneratorKeepsZPositive()
    {
        List<Image> images =
        [
            NormalMaps.CreateFlat(16, 16),
            NormalMaps.CreateWave(16, 16),
            NormalMaps.CreateBrick(32, 32),
            NormalMaps.CreateCircularBump(16, 16),
            NormalMaps.CreateNoise(16, 16),
            NormalMaps.CreateTestPattern(16, 16),
        ];

        for (int index = 0; index < images.Count; index++)
        {
            Image image = images[index];
            for (uint y = 0; y < image.Height; y++)
            {
                for (uint x = 0; x < image.Width; x++)
                {
                    Assert.True(image.GetPixel(x, y).B >= NeutralB, string.Create(
                        CultureInfo.InvariantCulture,
                        $"generator {index} at {x},{y} points into the surface"));
                }
            }
        }
    }

    /// Every generator produces UNIT normals, to within the precision of an eight bit channel. A
    /// normal that is not unit length scales the lighting rather than steering it.
    [Fact]
    public void EveryGeneratorProducesUnitNormals()
    {
        List<Image> images =
        [
            NormalMaps.CreateWave(16, 16),
            NormalMaps.CreateCircularBump(16, 16),
            NormalMaps.CreateNoise(16, 16),
            NormalMaps.CreateTestPattern(16, 16),
        ];

        for (int index = 0; index < images.Count; index++)
        {
            Image image = images[index];
            for (uint y = 0; y < image.Height; y++)
            {
                for (uint x = 0; x < image.Width; x++)
                {
                    Color32 pixel = image.GetPixel(x, y);
                    Float3 normal = new Float3(
                        (pixel.R / 255.0f * 2.0f) - 1.0f,
                        (pixel.G / 255.0f * 2.0f) - 1.0f,
                        (pixel.B / 255.0f * 2.0f) - 1.0f);

                    // One channel step is about 1/128 in normal space, so the tolerance is the
                    // quantisation and nothing more.
                    Assert.True(Abs(Length(normal) - 1.0f) < 0.03f, string.Create(
                        CultureInfo.InvariantCulture,
                        $"generator {index} at {x},{y} has length {Length(normal)}"));
                }
            }
        }
    }

    [Fact]
    public void TheWaveVariesInBothAxes()
    {
        Image image = NormalMaps.CreateWave(32, 32);

        List<byte> reds = [];
        List<byte> greens = [];
        for (uint i = 0; i < 32; i++)
        {
            reds.Add(image.GetPixel(i, 0).R);
            greens.Add(image.GetPixel(0, i).G);
        }

        Assert.True(Varies(reds), "the wave slopes along X");
        Assert.True(Varies(greens), "and along Y");
    }

    /// The brick generator is FLAT, and this records that rather than hiding it.
    ///
    /// Every normal it builds is (0, 0, positive), which normalises to straight up whatever the Z
    /// was, so mortar and brick face encode the same. A test asking only that every pixel differ
    /// from neutral misses it under a truncating encoder, which is how it survived. If the
    /// generator is ever made real, this test SHOULD fail, and that is the point of it.
    [Fact]
    public void TheBrickIsCurrentlyFlat()
    {
        Image image = NormalMaps.CreateBrick(64, 64, 4, 4);

        for (uint y = 0; y < 64; y++)
        {
            for (uint x = 0; x < 64; x++)
            {
                Assert.Equal(new Color32(128, 128, 255, 255), image.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void TheCircularBumpVariesAndIsFlatOutside()
    {
        Image image = NormalMaps.CreateCircularBump(32, 32);

        // A corner is outside the bump radius, so it is flat.
        Assert.Equal(new Color32(128, 128, 255, 255), image.GetPixel(0, 0));

        // The exact centre has no slope either.
        Assert.True(image.GetPixel(16, 16).B >= 250, "and flat at the very centre");

        List<byte> ring = [];
        for (uint x = 0; x < 32; x++)
        {
            ring.Add(image.GetPixel(x, 16).R);
        }

        Assert.True(Varies(ring), "but sloped in between");
    }

    /// The noise varies across MOST pixels. A hash that stopped mixing would still be
    /// deterministic and still keep Z up, so those two tests alone would not notice.
    [Fact]
    public void NoiseVariesAcrossMostPixels()
    {
        Image image = NormalMaps.CreateNoise(32, 32, 0.1f, 0.3f, 999);

        int offNeutral = 0;
        for (uint y = 0; y < 32; y++)
        {
            for (uint x = 0; x < 32; x++)
            {
                Color32 pixel = image.GetPixel(x, y);
                if ((pixel.R != 128) || (pixel.G != 128))
                {
                    offNeutral++;
                }
            }
        }

        Assert.True(offNeutral > 512, string.Create(CultureInfo.InvariantCulture,
            $"only {offNeutral} of 1024 pixels carry any slope"));
    }

    /// The same seed gives the same map, which is what makes a procedural placeholder usable as a
    /// reference at all.
    [Fact]
    public void NoiseIsDeterministicForASeed()
    {
        Image first = NormalMaps.CreateNoise(16, 16, 0.1f, 0.2f, 4242);
        Image second = NormalMaps.CreateNoise(16, 16, 0.1f, 0.2f, 4242);

        for (uint y = 0; y < 16; y++)
        {
            for (uint x = 0; x < 16; x++)
            {
                Assert.Equal(first.GetPixel(x, y), second.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void DifferentSeedsGiveDifferentNoise()
    {
        Image first = NormalMaps.CreateNoise(16, 16, 0.1f, 0.2f, 1);
        Image second = NormalMaps.CreateNoise(16, 16, 0.1f, 0.2f, 2);

        int differences = 0;
        for (uint y = 0; y < 16; y++)
        {
            for (uint x = 0; x < 16; x++)
            {
                if (first.GetPixel(x, y) != second.GetPixel(x, y))
                {
                    differences++;
                }
            }
        }

        Assert.True(differences > 16, string.Create(CultureInfo.InvariantCulture,
            $"only {differences} of 256 pixels differ"));
    }

    /// The test pattern is four distinct quadrants, which is what makes it a test pattern rather
    /// than a texture.
    [Fact]
    public void TheTestPatternHasFourDistinctQuadrants()
    {
        Image image = NormalMaps.CreateTestPattern(64, 64);

        Assert.Equal(new Color32(128, 128, 255, 255), image.GetPixel(8, 8)); // top left is flat

        List<byte> topRight = [];
        List<byte> bottomLeft = [];
        for (uint i = 0; i < 32; i++)
        {
            topRight.Add(image.GetPixel(32 + i, 8).R);
            bottomLeft.Add(image.GetPixel(8, 32 + i).G);
        }

        Assert.True(Varies(topRight), "top right bumps along X");
        Assert.True(Varies(bottomLeft), "bottom left bumps along Y");
    }

    [Fact]
    public void ANormalIsBuiltFromNeighbouringHeights()
    {
        // Flat ground has no slope at all.
        Float3 flat = NormalMaps.CalculateNormalFromHeight(1.0f, 1.0f, 1.0f, 1.0f);
        Assert.True(Abs(flat.X) < 0.0001f);
        Assert.True(Abs(flat.Y) < 0.0001f);
        Assert.True(flat.Z > 0.99f);

        // Rising to the right tilts the normal towards negative X.
        Float3 slopeX = NormalMaps.CalculateNormalFromHeight(0.0f, 1.0f, 0.0f, 0.0f);
        Assert.True(slopeX.X < 0.0f, "leaning away from the rise");
        Assert.True(slopeX.Z > 0.0f);
        Assert.True(Abs(Length(slopeX) - 1.0f) < 0.0001f, "and still unit length");

        // Rising downward tilts it towards negative Y.
        Float3 slopeY = NormalMaps.CalculateNormalFromHeight(0.0f, 0.0f, 0.0f, 1.0f);
        Assert.True(slopeY.Y < 0.0f);
        Assert.True(slopeY.Z > 0.0f);

        // A larger scale exaggerates the same slope.
        Float3 steeper = NormalMaps.CalculateNormalFromHeight(0.0f, 1.0f, 0.0f, 0.0f, 4.0f);
        Assert.True(steeper.X < slopeX.X, "a bigger scale is a steeper normal");
    }

    [Fact]
    public void EncodingPutsTheNeutralNormalAtTheMidpoint()
    {
        Assert.Equal(new Color32(128, 128, 255, 255),
            NormalMaps.Encode(new Float3(0, 0, 1)));

        // The extremes land at the ends of the range.
        Assert.Equal(255, NormalMaps.Encode(new Float3(1, 0, 0)).R);
        Assert.Equal(0, NormalMaps.Encode(new Float3(-1, 0, 0)).R);
    }

    /// True when the values are not all the same.
    private static bool Varies(List<byte> values)
    {
        if (values.Count < 2)
        {
            return false;
        }

        for (int i = 1; i < values.Count; i++)
        {
            if (values[i] != values[0])
            {
                return true;
            }
        }

        return false;
    }
}
