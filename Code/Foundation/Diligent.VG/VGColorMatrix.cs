namespace Diligent.VG;

using System;
using Diligent.Core;
using static Diligent.Core.Math;

/// A colour filter as one matrix (CSS Filter Effects 1): three rows, one per output channel, each
/// the weights on the input's red, green and blue and an offset, on unpremultiplied colour; alpha
/// passes through. CSS's colour functions are each one (Saturate, Grayscale, Sepia, HueRotate,
/// Invert, Brightness, Contrast), and a chain of them is one matrix (Then), clamped only at its end,
/// where a browser clamps after each step.
///
/// `new VGColorMatrix()` is the identity; `default` is all zeros, which turns every colour black,
/// so a holder that may be defaulted sets Identity.
[NoAlloc]
public struct VGColorMatrix : IEquatable<VGColorMatrix>
{
    /// Each output channel's weights on r, g, b, and its offset.
    public Float4 Red;
    public Float4 Green;
    public Float4 Blue;

    public VGColorMatrix()
    {
        Red = new Float4(1.0f, 0.0f, 0.0f, 0.0f);
        Green = new Float4(0.0f, 1.0f, 0.0f, 0.0f);
        Blue = new Float4(0.0f, 0.0f, 1.0f, 0.0f);
    }

    public static VGColorMatrix Identity => new VGColorMatrix();

    /// Row `row` (0 red, 1 green, 2 blue), column `column` (0..2 the weights, 3 the offset).
    public float this[int row, int column]
    {
        readonly get
        {
            Float4 r = row == 0 ? Red : row == 1 ? Green : Blue;
            return column == 0 ? r.X : column == 1 ? r.Y : column == 2 ? r.Z : r.W;
        }
        set
        {
            ref Float4 r = ref row == 0 ? ref Red : ref row == 1 ? ref Green : ref Blue;
            switch (column)
            {
                case 0: r.X = value; break;
                case 1: r.Y = value; break;
                case 2: r.Z = value; break;
                default: r.W = value; break;
            }
        }
    }

    public readonly bool IsIdentity => Equals(Identity);

    /// `color` through the matrix, clamped, as vg_color.ps does to an unpremultiplied pixel.
    public readonly Color Apply(Color color)
    {
        float Row(Float4 row) =>
            Clamp((row.X * color.R) + (row.Y * color.G) + (row.Z * color.B) + row.W, 0.0f, 1.0f);
        return new Color(Row(Red), Row(Green), Row(Blue), color.A);
    }

    /// This step, then `next`: next's matrix times this one.
    public readonly VGColorMatrix Then(VGColorMatrix next)
    {
        VGColorMatrix output = new VGColorMatrix();
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                output[r, c] = (next[r, 0] * this[0, c]) + (next[r, 1] * this[1, c]) + (next[r, 2] * this[2, c]);
            }

            output[r, 3] = (next[r, 0] * this[0, 3]) + (next[r, 1] * this[1, 3]) + (next[r, 2] * this[2, 3])
                + next[r, 3];
        }

        return output;
    }

    /// The weights `m` (row by row, three each), with `offset` on every channel.
    public static VGColorMatrix FromRows(ReadOnlySpan<float> m, float offset = 0.0f)
    {
        return new VGColorMatrix
        {
            Red = new Float4(m[0], m[1], m[2], offset),
            Green = new Float4(m[3], m[4], m[5], offset),
            Blue = new Float4(m[6], m[7], m[8], offset),
        };
    }

    /// The same slope and offset on every channel (feComponentTransfer's linear function).
    public static VGColorMatrix Linear(float slope, float offset)
        => FromRows([slope, 0.0f, 0.0f, 0.0f, slope, 0.0f, 0.0f, 0.0f, slope], offset);

    /// saturate(): 0 grey, 1 unchanged, above 1 more vivid.
    public static VGColorMatrix Saturate(float s)
        => FromRows([
            0.213f + (0.787f * s), 0.715f - (0.715f * s), 0.072f - (0.072f * s),
            0.213f - (0.213f * s), 0.715f + (0.285f * s), 0.072f - (0.072f * s),
            0.213f - (0.213f * s), 0.715f - (0.715f * s), 0.072f + (0.928f * s),
        ]);

    /// grayscale(): 0 unchanged, 1 grey.
    public static VGColorMatrix Grayscale(float amount)
    {
        float a = 1.0f - Clamp(amount, 0.0f, 1.0f);
        return FromRows([
            0.2126f + (0.7874f * a), 0.7152f - (0.7152f * a), 0.0722f - (0.0722f * a),
            0.2126f - (0.2126f * a), 0.7152f + (0.2848f * a), 0.0722f - (0.0722f * a),
            0.2126f - (0.2126f * a), 0.7152f - (0.7152f * a), 0.0722f + (0.9278f * a),
        ]);
    }

    /// sepia(): 0 unchanged, 1 sepia.
    public static VGColorMatrix Sepia(float amount)
    {
        float a = 1.0f - Clamp(amount, 0.0f, 1.0f);
        return FromRows([
            0.393f + (0.607f * a), 0.769f - (0.769f * a), 0.189f - (0.189f * a),
            0.349f - (0.349f * a), 0.686f + (0.314f * a), 0.168f - (0.168f * a),
            0.272f - (0.272f * a), 0.534f - (0.534f * a), 0.131f + (0.869f * a),
        ]);
    }

    /// hue-rotate(), in degrees.
    public static VGColorMatrix HueRotate(float degrees)
    {
        float radians = degrees * (Pi / 180.0f);
        float c = Cos(radians);
        float s = Sin(radians);
        return FromRows([
            0.213f + (c * 0.787f) - (s * 0.213f), 0.715f - (c * 0.715f) - (s * 0.715f), 0.072f - (c * 0.072f) + (s * 0.928f),
            0.213f - (c * 0.213f) + (s * 0.143f), 0.715f + (c * 0.285f) + (s * 0.140f), 0.072f - (c * 0.072f) - (s * 0.283f),
            0.213f - (c * 0.213f) - (s * 0.787f), 0.715f - (c * 0.715f) + (s * 0.715f), 0.072f + (c * 0.928f) + (s * 0.072f),
        ]);
    }

    /// invert(): 0 unchanged, 1 inverted.
    public static VGColorMatrix Invert(float amount)
    {
        float a = Clamp(amount, 0.0f, 1.0f);
        return Linear(1.0f - (2.0f * a), a);
    }

    /// brightness(): a factor on the colour.
    public static VGColorMatrix Brightness(float amount) => Linear(Max(0.0f, amount), 0.0f);

    /// contrast(): 0 mid grey, 1 unchanged.
    public static VGColorMatrix Contrast(float amount)
    {
        float c = Max(0.0f, amount);
        return Linear(c, 0.5f - (0.5f * c));
    }

    public readonly bool Equals(VGColorMatrix other) => Red == other.Red && Green == other.Green && Blue == other.Blue;

    public override readonly bool Equals(object? obj) => obj is VGColorMatrix other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(Red, Green, Blue);

    public static bool operator ==(VGColorMatrix a, VGColorMatrix b) => a.Equals(b);

    public static bool operator !=(VGColorMatrix a, VGColorMatrix b) => !a.Equals(b);
}
