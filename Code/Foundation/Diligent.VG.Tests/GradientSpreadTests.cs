using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// The spread method's own sweep: what the Beef got from its compiler.
///
/// Its switch over the three methods was exhaustive with no default arm, so a method added without
/// being mapped broke the build. A C# switch expression always needs a final arm, because an enum
/// variable may hold a value no member declares, so that arm throws and this is what fails instead
/// of the compiler.
///
/// The gradient colour cases themselves are in FillTests, where the Beef put them.
public class GradientSpreadTests
{
    [Fact]
    public void EveryDeclaredSpreadMapsItsParameter()
    {
        VGGradientSpread[] declared = Enum.GetValues<VGGradientSpread>();
        Assert.Equal(3, declared.Length);

        foreach (VGGradientSpread spread in declared)
        {
            // Whatever it does with the parameter, every method lands inside the ramp.
            float mapped = ColorUtils.ApplyGradientSpread(2.75f, spread);
            Assert.True(mapped is >= 0.0f and <= 1.0f, spread.ToString());
        }

        Assert.Throws<ArgumentOutOfRangeException>(
            () => ColorUtils.ApplyGradientSpread(0.5f, (VGGradientSpread)99));
    }

    /// Pad clamps, repeat wraps, reflect mirrors. The CPU mirror of the renderer's ramp sampler
    /// address mode: the two must agree, or a gradient looks different depending on which path
    /// drew it.
    [Fact]
    public void EachMethodMapsTheParameterItsOwnWay()
    {
        Assert.Equal(1.0f, ColorUtils.ApplyGradientSpread(1.75f, VGGradientSpread.Pad));
        Assert.Equal(0.0f, ColorUtils.ApplyGradientSpread(-0.5f, VGGradientSpread.Pad));
        Assert.Equal(0.25f, ColorUtils.ApplyGradientSpread(0.25f, VGGradientSpread.Pad));

        Assert.True(NearlyEqual(0.75f,
            ColorUtils.ApplyGradientSpread(1.75f, VGGradientSpread.Repeat), 0.0001f));
        Assert.True(NearlyEqual(0.5f,
            ColorUtils.ApplyGradientSpread(-0.5f, VGGradientSpread.Repeat), 0.0001f));

        // Reflect mirrors on every other period, so 1.75 comes back as 0.25 and 2.25 as 0.25.
        Assert.True(NearlyEqual(0.25f,
            ColorUtils.ApplyGradientSpread(1.75f, VGGradientSpread.Reflect), 0.0001f));
        Assert.True(NearlyEqual(0.25f,
            ColorUtils.ApplyGradientSpread(2.25f, VGGradientSpread.Reflect), 0.0001f));
        Assert.True(NearlyEqual(0.5f,
            ColorUtils.ApplyGradientSpread(-0.5f, VGGradientSpread.Reflect), 0.0001f));
    }
}
