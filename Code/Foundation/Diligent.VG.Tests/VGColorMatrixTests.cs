namespace Diligent.VG.Tests;

using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

/// CSS's colour functions as matrices (Filter Effects 1), and their chains.
public class VGColorMatrixTests
{
    private static bool Near(float a, float b, float epsilon = 0.0001f) => Abs(a - b) <= epsilon;

    private static void Same(VGColorMatrix a, VGColorMatrix b)
    {
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Assert.True(Near(a[r, c], b[r, c]), $"row {r} column {c}: {a[r, c]} against {b[r, c]}");
            }
        }
    }

    /// A colour through a matrix, as vg_color.ps applies it before its clamp.
    private static Color Apply(VGColorMatrix m, Color c)
    {
        float Row(int r) => (m[r, 0] * c.R) + (m[r, 1] * c.G) + (m[r, 2] * c.B) + m[r, 3];
        return new Color(Row(0), Row(1), Row(2), c.A);
    }

    [Fact]
    public void EachFunctionAtItsIdentityChangesNothing()
    {
        Same(VGColorMatrix.Saturate(1.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.Grayscale(0.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.Sepia(0.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.HueRotate(0.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.HueRotate(360.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.Invert(0.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.Brightness(1.0f), VGColorMatrix.Identity);
        Same(VGColorMatrix.Contrast(1.0f), VGColorMatrix.Identity);
        Assert.True(new VGColorMatrix().IsIdentity);
        Assert.False(default(VGColorMatrix).IsIdentity); // all zeros: why holders set Identity
    }

    [Fact]
    public void TheFunctionsGiveTheSpecsColours()
    {
        Color red = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        Color grey = Apply(VGColorMatrix.Grayscale(1.0f), red);
        Assert.True(Near(grey.R, 0.2126f) && Near(grey.G, 0.2126f) && Near(grey.B, 0.2126f));
        Color sepia = Apply(VGColorMatrix.Sepia(1.0f), red);
        Assert.True(Near(sepia.R, 0.393f) && Near(sepia.G, 0.349f) && Near(sepia.B, 0.272f));
        Color inverted = Apply(VGColorMatrix.Invert(1.0f), red);
        Assert.True(Near(inverted.R, 0.0f) && Near(inverted.G, 1.0f));
        Color flat = Apply(VGColorMatrix.Contrast(0.0f), red);
        Assert.True(Near(flat.R, 0.5f) && Near(flat.B, 0.5f));

        // Over 100% amounts are clamped, as CSS clamps them.
        Same(VGColorMatrix.Grayscale(3.0f), VGColorMatrix.Grayscale(1.0f));
    }

    /// brightness(0.5) then invert: half, then flipped; the other order is not the same.
    [Fact]
    public void AChainAppliesInOrder()
    {
        Color white = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        VGColorMatrix chain = VGColorMatrix.Brightness(0.5f).Then(VGColorMatrix.Invert(1.0f));
        Assert.True(Near(Apply(chain, white).R, 0.5f));
        VGColorMatrix other = VGColorMatrix.Invert(1.0f).Then(VGColorMatrix.Brightness(0.5f));
        Assert.True(Near(Apply(other, white).R, 0.0f));
    }
}
