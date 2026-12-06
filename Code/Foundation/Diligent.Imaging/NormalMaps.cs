using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Imaging;

/// Procedural normal maps, for placeholders and for making a lighting problem visible while the
/// real art does not exist yet.
///
/// A normal is encoded into RGB as (n * 0.5 + 0.5) * 255, so the neutral up normal (0, 0, 1)
/// becomes (128, 128, 255). Every generator here keeps Z positive: a normal pointing INTO the
/// surface is not a shape, it is a bug that lights as a hole.
public static class NormalMaps
{
    public static Image CreateFlat(uint width = 256, uint height = 256,
        PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        image.FillColor(new Color32(128, 128, 255, 255));
        return image;
    }

    public static Image CreateWave(uint width = 256, uint height = 256, float frequencyX = 8.0f,
        float frequencyY = 6.0f, float amplitude = 0.3f, PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                float fx = x / (float)width;
                float fy = y / (float)height;

                // The height field, and the same field one texel right and one down, so the slope
                // comes from finite differences rather than an analytic derivative that would have
                // to be kept in step with the field.
                float here = (Sin(fx * Pi * frequencyX) * amplitude)
                    + (Sin(fy * Pi * frequencyY) * amplitude * 0.7f);
                float right = (Sin((fx + (1.0f / width)) * Pi * frequencyX) * amplitude)
                    + (Sin(fy * Pi * frequencyY) * amplitude * 0.7f);
                float down = (Sin(fx * Pi * frequencyX) * amplitude)
                    + (Sin((fy + (1.0f / height)) * Pi * frequencyY) * amplitude * 0.7f);

                image.SetPixel(x, y, Encode(Normalized(new Float3(
                    -(right - here) * 20.0f, -(down - here) * 20.0f, 1.0f))));
            }
        }

        return image;
    }

    /// Brickwork.
    ///
    /// NOTE: this produces a FLAT map. Every normal it builds is of the form (0, 0, positive), and
    /// normalising that gives (0, 0, 1) whatever the Z was, so the mortar and the brick faces
    /// encode identically. A test phrased as "every pixel differs from neutral" would not catch it
    /// under a truncating encoder, which is how it survived.
    ///
    /// Kept as is rather than quietly redesigned: making it real means deriving the normal from
    /// the height field by finite differences, the way CreateWave does, and that is a change to
    /// what the engine draws.
    public static Image CreateBrick(uint width = 256, uint height = 256, uint bricksX = 8,
        uint bricksY = 4, float mortarDepth = 0.3f, PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        uint brickWidth = (bricksX > 0) ? (width / bricksX) : width;
        uint brickHeight = (bricksY > 0) ? (height / bricksY) : height;
        if ((brickWidth == 0) || (brickHeight == 0))
        {
            return image;
        }

        uint mortarWidth = ((brickWidth / 16) > 2) ? (brickWidth / 16) : 2;

        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                uint row = y / brickHeight;

                // Alternate rows are offset by half a brick, which is what makes it read as
                // brickwork rather than a grid.
                uint shifted = ((row % 2) == 1) ? ((x + (brickWidth / 2)) % width) : x;

                uint localX = shifted % brickWidth;
                uint localY = y % brickHeight;
                bool inMortar = (localY < mortarWidth) || (localY >= (brickHeight - mortarWidth))
                    || (localX < mortarWidth) || (localX >= (brickWidth - mortarWidth));

                Float3 normal;
                if (inMortar)
                {
                    normal = new Float3(0.0f, 0.0f, 1.0f - (mortarDepth * 2.0f));
                }
                else
                {
                    // A little variation across the face, so a brick is not a flat card.
                    float variation = Sin(localX * 0.2f) * Sin(localY * 0.15f) * 0.1f;
                    normal = new Float3(0.0f, 0.0f, 1.0f + variation);
                }

                image.SetPixel(x, y, Encode(Normalized(normal)));
            }
        }

        return image;
    }

    public static Image CreateCircularBump(uint width = 256, uint height = 256,
        float bumpHeight = 0.5f, float falloff = 2.0f, PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        float centerX = width * 0.5f;
        float centerY = height * 0.5f;
        uint smaller = (width < height) ? width : height;
        float maxRadius = smaller * 0.4f;

        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                float dx = x - centerX;
                float dy = y - centerY;
                float distance = Sqrt((dx * dx) + (dy * dy));

                Float3 normal = new Float3(0.0f, 0.0f, 1.0f);

                // Outside the bump, and exactly at its centre, the surface is flat. The centre
                // needs saying because the slope there divides by the distance.
                if ((distance < maxRadius) && (distance > 0.001f))
                {
                    float normalised = distance / maxRadius;
                    float slope = -falloff * Pow(1.0f - normalised, falloff - 1.0f)
                        * bumpHeight * 3.0f / maxRadius;
                    normal = Normalized(new Float3((dx / distance) * slope,
                        (dy / distance) * slope, 1.0f));
                }

                image.SetPixel(x, y, Encode(normal));
            }
        }

        return image;
    }

    public static Image CreateNoise(uint width = 256, uint height = 256, float scale = 0.1f,
        float amplitude = 0.2f, int seed = 12345, PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);

        float[] heights = new float[(int)width * (int)height];

        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                float noise = 0.0f;
                float frequency = scale;
                float octaveAmplitude = amplitude;

                for (int octave = 0; octave < 4; octave++)
                {
                    float fx = x * frequency;
                    float fy = y * frequency;
                    int ix = (int)fx;
                    int iy = (int)fy;
                    float fracX = fx - ix;
                    float fracY = fy - iy;

                    float a = HashToFloat(seed + ix + (iy * 1000) + (octave * 10000));
                    float b = HashToFloat(seed + (ix + 1) + (iy * 1000) + (octave * 10000));
                    float c = HashToFloat(seed + ix + ((iy + 1) * 1000) + (octave * 10000));
                    float d = HashToFloat(seed + (ix + 1) + ((iy + 1) * 1000) + (octave * 10000));

                    // Smoothstep on the fraction, so the lattice does not show as a grid.
                    float smoothX = fracX * fracX * (3.0f - (2.0f * fracX));
                    float smoothY = fracY * fracY * (3.0f - (2.0f * fracY));

                    noise += Lerp(Lerp(a, b, smoothX), Lerp(c, d, smoothX), smoothY)
                        * octaveAmplitude;
                    frequency *= 2.0f;
                    octaveAmplitude *= 0.5f;
                }

                heights[((int)y * (int)width) + (int)x] = noise;
            }
        }

        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                // Neighbours are edge CLAMPED. Sampling x - 1 at x == 0 would wrap an unsigned
                // index to four billion and read far outside the buffer.
                uint left = (x > 0) ? (x - 1) : 0;
                uint right = ((x + 1) < width) ? (x + 1) : (width - 1);
                uint up = (y > 0) ? (y - 1) : 0;
                uint down = ((y + 1) < height) ? (y + 1) : (height - 1);

                float dx = heights[((int)y * (int)width) + (int)right]
                    - heights[((int)y * (int)width) + (int)left];
                float dy = heights[((int)down * (int)width) + (int)x]
                    - heights[((int)up * (int)width) + (int)x];
                image.SetPixel(x, y, Encode(Normalized(new Float3(-dx * 8.0f, -dy * 8.0f, 1.0f))));
            }
        }

        return image;
    }

    /// Four quadrants: flat, bumps along X, bumps along Y, and a circular feature. Made to be
    /// looked at, so a lighting or tangent problem shows up as an obviously wrong quadrant rather
    /// than a subtly wrong surface.
    public static Image CreateTestPattern(uint width = 256, uint height = 256,
        PixelFormat format = PixelFormat.RGBA8)
    {
        Image image = new Image(width, height, format);
        for (uint y = 0; y < height; y++)
        {
            for (uint x = 0; x < width; x++)
            {
                float fx = x / (float)width;
                float fy = y / (float)height;

                Float3 normal;
                if ((fx < 0.5f) && (fy < 0.5f))
                {
                    normal = new Float3(0.0f, 0.0f, 1.0f);
                }
                else if ((fx >= 0.5f) && (fy < 0.5f))
                {
                    normal = Normalized(new Float3(Sin(fx * Pi * 16.0f) * 0.5f, 0.0f, 1.0f));
                }
                else if ((fx < 0.5f) && (fy >= 0.5f))
                {
                    normal = Normalized(new Float3(0.0f, Sin(fy * Pi * 16.0f) * 0.5f, 1.0f));
                }
                else
                {
                    float dx = fx - 0.75f;
                    float dy = fy - 0.75f;
                    float distance = Sqrt((dx * dx) + (dy * dy));
                    if (distance < 0.2f)
                    {
                        float angle = Atan2(dy, dx);
                        normal = Normalized(new Float3(Cos(angle) * 0.3f, Sin(angle) * 0.3f,
                            1.0f));
                    }
                    else
                    {
                        normal = new Float3(0.0f, 0.0f, 1.0f);
                    }
                }

                image.SetPixel(x, y, Encode(normal));
            }
        }

        return image;
    }

    /// A normal from four neighbouring heights, which is how a heightmap becomes a normal map.
    public static Float3 CalculateNormalFromHeight(float left, float right, float up, float down,
        float scale = 1.0f) =>
        Normalized(new Float3(-(right - left) * scale, -(down - up) * scale, 1.0f));

    /// Encodes a unit normal into RGB, opaque.
    ///
    /// ROUNDED, not truncated. Truncating puts the neutral normal at 127 rather than the 128 the
    /// encoding documents, because (0 * 0.5 + 0.5) * 255 is 127.5. That is half a channel of bias
    /// on every axis, and it also makes any test phrased as "this pixel differs from neutral" pass
    /// for every pixel of every map. Core's Color32 rounds for the same reason.
    public static Color32 Encode(Float3 normal) =>
        new Color32(Channel(normal.X), Channel(normal.Y), Channel(normal.Z), 255);

    private static byte Channel(float component) =>
        (byte)((Clamp((component * 0.5f) + 0.5f, 0.0f, 1.0f) * 255.0f) + 0.5f);

    /// An integer hash to a float in [-1, 1], for value noise.
    ///
    /// The mixing RELIES on overflow, so the block says unchecked at the site rather than relying
    /// on the project's default; the Beef wrote the wrapping operators for the same reason.
    private static float HashToFloat(int value)
    {
        unchecked
        {
            uint hash = (uint)value;
            hash = (hash * 1103515245) + 12345;
            hash = (hash >> 16) ^ hash;
            hash *= 0x85EBCA6B;
            hash = (hash >> 13) ^ hash;
            return (((hash & 0x7FFFFFFF) / (float)0x7FFFFFFF) * 2.0f) - 1.0f;
        }
    }
}
