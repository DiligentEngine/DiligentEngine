using static Diligent.Core.Math;

namespace Diligent.Engine.Animation.Tests;

/// The float comparison this suite's cases use, which the Beef declared as a private static in
/// each of its test classes.
internal static class Near
{
    public static bool IsNear(float a, float b) => Abs(a - b) < 1e-4f;

    public static bool IsNear(float a, float b, float tolerance) => Abs(a - b) < tolerance;
}
