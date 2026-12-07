using Xunit;

namespace Diligent.Animation.Tests;

/// The bridge from the serializable curve name to the maths.
public class EasingTypeTests
{
    [Fact]
    public void LinearAnswersWhatItWasGiven()
    {
        Near(0.0f, Easing.Apply(EasingType.Linear, 0.0f));
        Near(0.25f, Easing.Apply(EasingType.Linear, 0.25f));
        Near(1.0f, Easing.Apply(EasingType.Linear, 1.0f));
    }

    /// EVERY type resolves and pins its endpoints, which is what a curve is for: a shaped
    /// interpolation still has to start where it started and end where it ends.
    [Fact]
    public void EveryTypeResolvesAndPinsItsEndpoints()
    {
        for (int i = 0; i < Easing.Count; i++)
        {
            EasingType type = (EasingType)i;
            Assert.NotNull(Easing.ToFunction(type));
            Near(0.0f, Easing.Apply(type, 0.0f), 0.01f);
            Near(1.0f, Easing.Apply(type, 1.0f), 0.01f);
        }
    }

    /// An ease IN starts slow, so it is below the line halfway; an ease OUT starts fast and is
    /// above it. That is the whole difference between the two families.
    [Fact]
    public void InAndOutLieOnOppositeSidesOfTheLine()
    {
        Assert.True(Easing.Apply(EasingType.EaseInQuadratic, 0.5f) < 0.5f);
        Assert.True(Easing.Apply(EasingType.EaseOutQuadratic, 0.5f) > 0.5f);
        Assert.True(Easing.Apply(EasingType.EaseInCubic, 0.5f) < 0.5f);
        Assert.True(Easing.Apply(EasingType.EaseOutCubic, 0.5f) > 0.5f);

        // An ease in and out meets the line in the middle, by symmetry.
        Near(0.5f, Easing.Apply(EasingType.EaseInOutQuadratic, 0.5f), 0.01f);
    }

    private static void Near(float expected, float actual, float epsilon = 0.001f) =>
        Assert.True(System.Math.Abs(expected - actual) <= epsilon,
            $"expected {expected}, got {actual}");
}
